package com.phonecontroller.app

import android.os.Handler
import android.os.Looper
import okhttp3.HttpUrl
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import org.json.JSONArray
import org.json.JSONObject
import java.net.SocketTimeoutException
import java.net.UnknownHostException
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicLong

private const val DEFAULT_PORT = 8765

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
    private val http = OkHttpClient.Builder()
        .connectTimeout(8, TimeUnit.SECONDS)
        .readTimeout(0, TimeUnit.MILLISECONDS)
        .pingInterval(20, TimeUnit.SECONDS)
        .build()

    @Volatile private var socket: WebSocket? = null
    @Volatile private var state = ConnectionState()
    private val heldPadButtons = linkedSetOf<String>()
    private var leftX = 0f
    private var leftY = 0f
    private var rightX = 0f
    private var rightY = 0f
    private var leftTrigger = 0f
    private var rightTrigger = 0f

    fun connect(address: String, discoveredPort: Int?, pin: String) {
        val cleanPin = pin.trim()
        if (!cleanPin.matches(Regex("[0-9]{6}"))) {
            publish(ConnectionState(ConnectionPhase.ERROR, "Enter the six-digit PIN shown on the PC"))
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
            heldPadButtons.clear()
            resetPad()
        }
        publishFor(attempt, ConnectionState(ConnectionPhase.CONNECTING, "Connecting to the PC…"))

        try {
            val created = http.newWebSocket(request, listener(attempt, cleanPin))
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
            if (!webSocket.send(JSONObject().put("type", "pair").put("code", pin).toString())) {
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
            value.startsWith("ws://", ignoreCase = true) -> "http://${value.substringAfter("://")}"
            value.startsWith("https://", ignoreCase = true) || value.startsWith("http://", ignoreCase = true) -> value
            else -> "http://$value"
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

    private fun send(message: JSONObject) {
        if (state.connected) socket?.send(message.toString())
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
        send(JSONObject().put("type", "key").put("action", action).put("key", key))

    fun mouseMove(dx: Float, dy: Float) {
        if (kotlin.math.abs(dx) < 0.08f && kotlin.math.abs(dy) < 0.08f) return
        send(JSONObject().put("type", "mouse").put("action", "move").put("dx", dx).put("dy", dy))
    }

    fun click(button: String) =
        send(JSONObject().put("type", "mouse").put("action", "click").put("button", button))

    fun mouseButton(button: String, down: Boolean) =
        send(JSONObject().put("type", "mouse").put("action", "button").put("button", button).put("down", down))

    fun scroll(dx: Int, dy: Int) =
        send(JSONObject().put("type", "mouse").put("action", "scroll").put("dx", dx).put("dy", dy))

    fun padButton(button: String, down: Boolean) {
        synchronized(lock) {
            if (down) heldPadButtons.add(button) else heldPadButtons.remove(button)
            sendPadLocked()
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
            sendPadLocked()
        }
    }

    fun padTriggers(left: Float, right: Float) {
        synchronized(lock) {
            leftTrigger = left.coerceIn(0f, 1f)
            rightTrigger = right.coerceIn(0f, 1f)
            sendPadLocked()
        }
    }

    private fun sendPadLocked() {
        val buttons = JSONArray()
        heldPadButtons.forEach(buttons::put)
        send(
            JSONObject()
                .put("type", "gamepad")
                .put("leftX", leftX)
                .put("leftY", leftY)
                .put("rightX", rightX)
                .put("rightY", rightY)
                .put("leftTrigger", leftTrigger)
                .put("rightTrigger", rightTrigger)
                .put("buttons", buttons)
        )
    }

    private fun resetPad() {
        leftX = 0f
        leftY = 0f
        rightX = 0f
        rightY = 0f
        leftTrigger = 0f
        rightTrigger = 0f
    }

    fun disconnect() {
        generation.incrementAndGet()
        synchronized(lock) {
            socket?.close(1000, "User disconnected")
            socket = null
            heldPadButtons.clear()
            resetPad()
        }
        publish(ConnectionState(ConnectionPhase.DISCONNECTED, "Disconnected from the PC"))
    }
}
