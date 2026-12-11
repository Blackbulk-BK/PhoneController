package com.phonecontroller.app

import android.util.JsonWriter
import android.os.Handler
import android.os.Looper
import okhttp3.HttpUrl
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import org.json.JSONObject
import java.io.StringWriter
import java.net.SocketTimeoutException
import java.net.UnknownHostException
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.SSLContext
import javax.net.ssl.X509TrustManager
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicLong
import javax.net.ssl.SSLException

private const val DEFAULT_PORT = 8765

internal fun encodeJsonObject(write: JsonWriter.() -> Unit): String {
    val output = StringWriter()
    JsonWriter(output).apply {
        write()
        flush()
    }
    return output.toString()
}

enum class ConnectionPhase { IDLE, CONNECTING, WAITING_FOR_APPROVAL, CONNECTED, ERROR, DISCONNECTED }

data class ConnectionState(
    val phase: ConnectionPhase = ConnectionPhase.IDLE,
    val message: String = "Scan for your PC, then enter its PIN",
    val gamepadAvailable: Boolean = false
) {
    val connected: Boolean get() = phase == ConnectionPhase.CONNECTED
    val busy: Boolean get() = phase == ConnectionPhase.CONNECTING || phase == ConnectionPhase.WAITING_FOR_APPROVAL
}

class PhoneControllerClient(private val onState: (ConnectionState) -> Unit) {
    private val main = Handler(Looper.getMainLooper())
    private val generation = AtomicLong(0)
    private val lock = Any()
    @Volatile private var socket: WebSocket? = null
    @Volatile private var activeHttp: OkHttpClient? = null
    @Volatile private var state = ConnectionState()
    private val heldPadButtons = linkedSetOf<String>()
    private var leftX = 0f
    private var leftY = 0f
    private var rightX = 0f
    private var rightY = 0f
    private var leftTrigger = 0f
    private var rightTrigger = 0f
    private var leftTriggerButtonDown = false
    private var rightTriggerButtonDown = false
    private var pendingMouseX = 0f
    private var pendingMouseY = 0f
    private var mouseFlushScheduled = false
    private var padFlushScheduled = false
    private val mouseFlush = Runnable {
        val (dx, dy) = synchronized(lock) {
            mouseFlushScheduled = false
            val delta = pendingMouseX to pendingMouseY
            pendingMouseX = 0f
            pendingMouseY = 0f
            delta
        }
        if (dx != 0f || dy != 0f) sendJson {
            beginObject()
            name("type").value("mouse")
            name("action").value("move")
            name("dx").value(dx.toDouble())
            name("dy").value(dy.toDouble())
            endObject()
        }
    }
    private val padFlush = Runnable {
        synchronized(lock) {
            padFlushScheduled = false
            sendPadNowLocked()
        }
    }

    fun connect(address: String, discoveredPort: Int?, pin: String, tlsFingerprint: String) {
        val cleanPin = pin.trim()
        if (!cleanPin.matches(Regex("[0-9]{6}"))) {
            publish(ConnectionState(ConnectionPhase.ERROR, "Enter the six-digit PIN shown on the PC"))
            return
        }

        val expectedFingerprint = tlsFingerprint.filter(Char::isLetterOrDigit).uppercase()
        if (!expectedFingerprint.matches(Regex("[A-F0-9]{64}"))) {
            publish(ConnectionState(ConnectionPhase.ERROR, "Scan to get this PC's TLS pin, or copy its SHA-256 pin from the desktop when entering an IP manually."))
            return
        }

        val request = try {
            Request.Builder().url(buildSocketUrl(address, discoveredPort)).build()
        } catch (ex: IllegalArgumentException) {
            publish(ConnectionState(ConnectionPhase.ERROR, ex.message ?: "Enter a valid PC IP address"))
            return
        }

        val attempt = generation.incrementAndGet()
        synchronized(lock) {
            socket?.cancel()
            socket = null
            shutdownHttpClient(activeHttp)
            activeHttp = null
            heldPadButtons.clear()
            resetPad()
        }
        publishFor(attempt, ConnectionState(ConnectionPhase.CONNECTING, "Connecting to the PC…"))

        try {
            val pinned = pinnedClient(expectedFingerprint)
            synchronized(lock) { if (generation.get() == attempt) activeHttp = pinned }
            val created = pinned.newWebSocket(request, listener(attempt, cleanPin))
            synchronized(lock) {
                if (generation.get() == attempt) socket = created else created.cancel()
            }
        } catch (ex: Exception) {
            publishFor(attempt, ConnectionState(ConnectionPhase.ERROR, "Could not start the connection. Check the PC address and try again."))
        }
    }

    private fun listener(attempt: Long, pin: String) = object : WebSocketListener() {
        override fun onOpen(webSocket: WebSocket, response: Response) {
            if (generation.get() != attempt) {
                webSocket.cancel()
                return
            }
            val pairRequest = encodeJsonObject {
                beginObject()
                name("type").value("pair")
                name("code").value(pin)
                name("deviceName").value(android.os.Build.MODEL ?: "Android phone")
                name("deviceModel").value("${android.os.Build.MANUFACTURER} ${android.os.Build.MODEL}".trim())
                endObject()
            }
            if (!webSocket.send(pairRequest)) {
                publishFor(attempt, ConnectionState(ConnectionPhase.ERROR, "Could not send the PIN. Tap connect to try again."))
                webSocket.cancel()
                return
            }
            publishFor(attempt, ConnectionState(ConnectionPhase.WAITING_FOR_APPROVAL, "PIN sent. Approve this phone on the PC."))
            main.postDelayed({
                if (generation.get() == attempt && state.phase == ConnectionPhase.WAITING_FOR_APPROVAL) {
                    socket?.cancel()
                    publishFor(attempt, ConnectionState(ConnectionPhase.ERROR, "No desktop approval yet. Check the PC and try again."))
                }
            }, 50_000)
        }

        override fun onMessage(webSocket: WebSocket, text: String) {
            if (generation.get() != attempt) return
            try {
                val message = JSONObject(text)
                when (message.optString("type")) {
                    "paired" -> publishFor(
                        attempt,
                        ConnectionState(
                            ConnectionPhase.CONNECTED,
                            "Connected to ${message.optString("desktop", "your PC")}",
                            message.optBoolean("gamepad")
                        )
                    )
                    "error" -> {
                        val reason = message.optString("message", "The PC declined the connection")
                        publishFor(attempt, ConnectionState(ConnectionPhase.ERROR, reason))
                        webSocket.close(1008, "Pairing rejected")
                    }
                }
            } catch (ex: Exception) {
                publishFor(attempt, ConnectionState(ConnectionPhase.ERROR, "The PC sent an unreadable reply. Reopen both apps and retry."))
                webSocket.cancel()
            }
        }

        override fun onClosed(webSocket: WebSocket, code: Int, reason: String) {
            if (generation.get() != attempt) return
            if (state.phase != ConnectionPhase.ERROR) publishFor(attempt, ConnectionState(ConnectionPhase.DISCONNECTED, "Disconnected from the PC"))
        }

        override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
            if (generation.get() != attempt) return
            val message = when (t) {
                is UnknownHostException -> "PC address not found. Scan again or check the IP."
                is SocketTimeoutException -> "The PC did not answer. Check Wi-Fi and try again."
                is SSLException -> "TLS verification failed. Rescan and compare the desktop verification code before reconnecting."
                else -> "Could not connect. Keep both devices on the same Wi-Fi and check the PC app."
            }
            publishFor(attempt, ConnectionState(ConnectionPhase.ERROR, message))
        }
    }

    private fun buildSocketUrl(address: String, discoveredPort: Int?): HttpUrl {
        val value = address.trim()
        require(value.isNotEmpty()) { "Choose a discovered PC or enter its IP address" }
        require(!value.contains('@')) { "Enter only the PC address, without a username or password" }

        val normalized = when {
            value.startsWith("wss://", ignoreCase = true) -> "https://${value.substringAfter("://")}"
            value.startsWith("ws://", ignoreCase = true) -> "https://${value.substringAfter("://")}"
            value.startsWith("https://", ignoreCase = true) -> value
            value.startsWith("http://", ignoreCase = true) -> "https://${value.substringAfter("://")}"
            else -> "https://$value"
        }
        val parsed = normalized.toHttpUrlOrNull()
            ?: throw IllegalArgumentException("Enter a valid PC IP address, such as 192.168.1.20")

        val hasExplicitPort = addressHasPort(value)
        val port = discoveredPort ?: if (hasExplicitPort) parsed.port else DEFAULT_PORT
        require(port in 1..65535) { "The discovered PC address is invalid. Scan again." }

        return parsed.newBuilder()
            .username("")
            .password("")
            .port(port)
            .encodedPath("/ws")
            .query(null)
            .fragment(null)
            .build()
    }

    private fun pinnedClient(expectedFingerprint: String): OkHttpClient {
        fun fingerprint(certificate: X509Certificate): String = MessageDigest.getInstance("SHA-256")
            .digest(certificate.encoded).joinToString("") { "%02X".format(it) }
        val trustManager = object : X509TrustManager {
            override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = Unit
            override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
                val certificate = chain?.firstOrNull() ?: throw CertificateException("The desktop sent no certificate")
                if (fingerprint(certificate) != expectedFingerprint) throw CertificateException("The desktop TLS fingerprint does not match discovery")
            }
            override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
        }
        val sslContext = SSLContext.getInstance("TLS")
        sslContext.init(null, arrayOf(trustManager), SecureRandom())
        return OkHttpClient.Builder()
            .sslSocketFactory(sslContext.socketFactory, trustManager)
            .hostnameVerifier { _, session ->
                val certificate = session.peerCertificates.firstOrNull() as? X509Certificate
                certificate != null && fingerprint(certificate) == expectedFingerprint
            }
            .connectTimeout(8, TimeUnit.SECONDS)
            .readTimeout(0, TimeUnit.MILLISECONDS)
            .pingInterval(20, TimeUnit.SECONDS)
            .build()
    }

    private fun addressHasPort(address: String): Boolean {
        val authority = address.substringAfter("://", address).substringBefore('/').substringBefore('?').substringBefore('#')
        return if (authority.startsWith("[")) {
            authority.substringAfter(']', "").startsWith(":")
        } else {
            authority.count { it == ':' } == 1 && authority.substringAfterLast(':').toIntOrNull() != null
        }
    }

    private fun publishFor(attempt: Long, next: ConnectionState) {
        main.post {
            if (generation.get() != attempt) return@post
            state = next
            onState(next)
        }
    }

    private fun publish(next: ConnectionState) {
        val current = generation.get()
        main.post {
            if (generation.get() != current) return@post
            state = next
            onState(next)
        }
    }

    private fun sendJson(write: JsonWriter.() -> Unit) = send(encodeJsonObject(write))

    private fun send(message: String) {
        if (!state.connected) return
        val active = socket ?: return
        val accepted = try { active.send(message) } catch (_: Exception) { false }
        if (!accepted) {
            active.cancel()
            synchronized(lock) { if (socket === active) socket = null }
            publishFor(generation.get(), ConnectionState(ConnectionPhase.ERROR, "The connection stopped accepting input. Reconnect to continue."))
        }
    }

    fun typeText(value: String) {
        if (value.isEmpty()) return
        sendJson {
            beginObject()
            name("type").value("text")
            name("value").value(value.take(64))
            endObject()
        }
    }

    fun pressKey(key: String, modifiers: Set<String> = emptySet()) {
        modifiers.forEach { sendKey(it, "down") }
        sendKey(key, "down")
        sendKey(key, "up")
        modifiers.toList().asReversed().forEach { sendKey(it, "up") }
    }

    fun keyDown(key: String) = sendKey(key, "down")
    fun keyUp(key: String) = sendKey(key, "up")

    private fun sendKey(key: String, action: String) =
        sendJson {
            beginObject()
            name("type").value("key")
            name("action").value(action)
            name("key").value(key)
            endObject()
        }

    fun mouseMove(dx: Float, dy: Float) {
        if (!dx.isFinite() || !dy.isFinite() || (kotlin.math.abs(dx) < 0.08f && kotlin.math.abs(dy) < 0.08f)) return
        synchronized(lock) {
            pendingMouseX = (pendingMouseX + dx).coerceIn(-900f, 900f)
            pendingMouseY = (pendingMouseY + dy).coerceIn(-900f, 900f)
            if (!mouseFlushScheduled) {
                mouseFlushScheduled = true
                main.postDelayed(mouseFlush, 16)
            }
        }
    }

    fun click(button: String) = sendJson {
        beginObject()
        name("type").value("mouse")
        name("action").value("click")
        name("button").value(button)
        endObject()
    }

    fun mouseButton(button: String, down: Boolean) = sendJson {
        beginObject()
        name("type").value("mouse")
        name("action").value("button")
        name("button").value(button)
        name("down").value(down)
        endObject()
    }

    fun scroll(dx: Int, dy: Int) = sendJson {
        beginObject()
        name("type").value("mouse")
        name("action").value("scroll")
        name("dx").value(dx)
        name("dy").value(dy)
        endObject()
    }

    fun padButton(button: String, down: Boolean) {
        synchronized(lock) {
            if (down) heldPadButtons.add(button) else heldPadButtons.remove(button)
            schedulePadLocked()
        }
    }

    fun padAxes(stick: String, x: Float, y: Float) {
        synchronized(lock) {
            if (stick == "left") {
                leftX = x.coerceIn(-1f, 1f)
                leftY = y.coerceIn(-1f, 1f)
            } else {
                rightX = x.coerceIn(-1f, 1f)
                rightY = y.coerceIn(-1f, 1f)
            }
            schedulePadLocked()
        }
    }

    fun padTriggers(left: Float, right: Float) {
        synchronized(lock) {
            leftTrigger = left.coerceIn(0f, 1f)
            rightTrigger = right.coerceIn(0f, 1f)
            schedulePadLocked()
        }
    }

    fun padTriggerButton(left: Boolean, down: Boolean) {
        synchronized(lock) {
            if (left) leftTriggerButtonDown = down else rightTriggerButtonDown = down
            schedulePadLocked()
        }
    }

    private fun schedulePadLocked() {
        if (padFlushScheduled) return
        padFlushScheduled = true
        main.postDelayed(padFlush, 16)
    }

    fun resetGamepad() {
        synchronized(lock) {
            heldPadButtons.clear()
            resetPad()
            if (padFlushScheduled) main.removeCallbacks(padFlush)
            padFlushScheduled = false
            sendPadNowLocked()
        }
    }

    private fun sendPadNowLocked() {
        sendJson {
            beginObject()
            name("type").value("gamepad")
            name("leftX").value(leftX.toDouble())
            name("leftY").value(leftY.toDouble())
            name("rightX").value(rightX.toDouble())
            name("rightY").value(rightY.toDouble())
            name("leftTrigger").value(if (leftTriggerButtonDown) 1.0 else leftTrigger.toDouble())
            name("rightTrigger").value(if (rightTriggerButtonDown) 1.0 else rightTrigger.toDouble())
            name("buttons").beginArray()
            heldPadButtons.forEach { value(it) }
            endArray()
            endObject()
        }
    }

    private fun resetPad() {
        leftX = 0f
        leftY = 0f
        rightX = 0f
        rightY = 0f
        leftTrigger = 0f
        rightTrigger = 0f
        leftTriggerButtonDown = false
        rightTriggerButtonDown = false
    }

    fun disconnect() {
        generation.incrementAndGet()
        synchronized(lock) {
            main.removeCallbacks(mouseFlush)
            main.removeCallbacks(padFlush)
            mouseFlushScheduled = false
            padFlushScheduled = false
            pendingMouseX = 0f
            pendingMouseY = 0f
            socket?.cancel()
            socket = null
            shutdownHttpClient(activeHttp)
            activeHttp = null
            heldPadButtons.clear()
            resetPad()
        }
        publish(ConnectionState(ConnectionPhase.DISCONNECTED, "Disconnected from the PC"))
    }

    fun close() {
        disconnect()
    }

    private fun shutdownHttpClient(client: OkHttpClient?) {
        client ?: return
        client.dispatcher.executorService.shutdown()
        client.connectionPool.evictAll()
    }
}
