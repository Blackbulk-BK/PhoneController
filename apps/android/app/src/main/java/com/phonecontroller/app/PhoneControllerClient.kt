package com.phonecontroller.app

import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONObject
import java.util.concurrent.TimeUnit

class PhoneControllerClient(private val onStatus: (String) -> Unit) {
    private val http = OkHttpClient.Builder().pingInterval(20, TimeUnit.SECONDS).build()
    private var socket: WebSocket? = null
    private val heldPadButtons = mutableSetOf<String>()
    private var leftX = 0f
    private var leftY = 0f
    private var rightX = 0f
    private var rightY = 0f

    fun connect(host: String, port: String, code: String) {
        val address = host.trim().removePrefix("http://").removePrefix("https://").trimEnd('/')
        val request = Request.Builder().url("ws://$address:${port.trim()}/ws").build()
        onStatus("Connecting…")
        socket = http.newWebSocket(request, object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                webSocket.send(JSONObject().put("type", "pair").put("code", code).toString())
                onStatus("Waiting for desktop approval…")
            }
            override fun onMessage(webSocket: WebSocket, text: String) {
                val result = JSONObject(text)
                when (result.optString("type")) {
                    "paired" -> onStatus("Connected to ${result.optString("desktop", "desktop")}" + if (result.optBoolean("gamepad")) "" else " · gamepad driver unavailable")
                    "error" -> onStatus(result.optString("message", "Connection denied"))
                }
            }
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                onStatus("Connection failed: ${t.message ?: "check Wi-Fi and address"}")
            }
            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) {
                onStatus("Disconnected")
            }
        })
    }

    fun key(key: String) {
        send(JSONObject().put("type", "key").put("action", "down").put("key", key))
        send(JSONObject().put("type", "key").put("action", "up").put("key", key))
    }
    fun mouseMove(dx: Float, dy: Float) = send(JSONObject().put("type", "mouse").put("action", "move").put("dx", dx).put("dy", dy))
    fun click(button: String) = send(JSONObject().put("type", "mouse").put("action", "click").put("button", button))
    fun padButton(button: String, down: Boolean) {
        val names = org.json.JSONArray()
        if (down) heldPadButtons.add(button) else heldPadButtons.remove(button)
        heldPadButtons.forEach { names.put(it) }
        sendPad(names)
    }
    fun padAxes(stick: String, x: Float, y: Float) {
        if (stick == "left") { leftX = x; leftY = y } else { rightX = x; rightY = y }
        val names = org.json.JSONArray().also { array -> heldPadButtons.forEach { array.put(it) } }
        sendPad(names)
    }
    private fun sendPad(names: org.json.JSONArray) {
        send(JSONObject().put("type", "gamepad").put("leftX", leftX).put("leftY", leftY)
            .put("rightX", rightX).put("rightY", rightY).put("buttons", names))
    }
    private fun send(json: JSONObject) { socket?.send(json.toString()) }
    fun disconnect() { socket?.close(1000, "User disconnected"); socket = null }
}
