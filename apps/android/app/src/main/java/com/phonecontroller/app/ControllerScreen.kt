package com.phonecontroller.app

import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.unit.dp

private val Ink = Color(0xFF10141B)
private val Panel = Color(0xFF202A39)
private val Mint = Color(0xFF8FE3C2)

@Composable
fun ControllerScreen() {
    var host by remember { mutableStateOf("") }
    var port by remember { mutableStateOf("8765") }
    var code by remember { mutableStateOf("") }
    var status by remember { mutableStateOf("Enter the desktop address and pairing code") }
    var connected by remember { mutableStateOf(false) }
    var mode by remember { mutableStateOf("Keyboard") }
    val client = remember { PhoneControllerClient { status = it; connected = it.startsWith("Connected to") } }
    DisposableEffect(Unit) { onDispose { client.disconnect() } }

    Column(Modifier.fillMaxSize().background(Ink).verticalScroll(rememberScrollState()).padding(18.dp)) {
        Text("PhoneController", style = MaterialTheme.typography.headlineMedium, color = Color.White)
        Text(status, color = if (connected) Mint else Color.LightGray, modifier = Modifier.padding(vertical = 10.dp))
        if (!connected) {
            OutlinedTextField(host, { host = it }, label = { Text("Desktop IP address") }, singleLine = true, modifier = Modifier.fillMaxWidth())
            OutlinedTextField(port, { port = it }, label = { Text("Port") }, singleLine = true, modifier = Modifier.fillMaxWidth())
            OutlinedTextField(code, { code = it.filter(Char::isDigit).take(6) }, label = { Text("Six-digit pairing code") }, singleLine = true, modifier = Modifier.fillMaxWidth())
            Button(onClick = { client.connect(host, port, code) }, enabled = host.isNotBlank() && code.length == 6, modifier = Modifier.fillMaxWidth().padding(top = 10.dp)) { Text("Connect") }
        } else {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                listOf("Keyboard", "Mouse", "Gamepad").forEach { item ->
                    Button(onClick = { mode = item }, colors = ButtonDefaults.buttonColors(containerColor = if (mode == item) Mint else Panel), modifier = Modifier.weight(1f)) { Text(item, color = Color.White) }
                }
            }
            Spacer(Modifier.height(14.dp))
            when (mode) {
                "Keyboard" -> KeyboardPanel(client)
                "Mouse" -> MousePanel(client)
                else -> GamepadPanel(client)
            }
            OutlinedButton(onClick = { client.disconnect(); connected = false }, modifier = Modifier.align(Alignment.CenterHorizontally).padding(top = 16.dp)) { Text("Disconnect") }
        }
        Text("Use only on a trusted Wi-Fi network.", color = Color.Gray, style = MaterialTheme.typography.labelSmall, modifier = Modifier.align(Alignment.CenterHorizontally).padding(top = 20.dp))
    }
}

@Composable
private fun KeyboardPanel(client: PhoneControllerClient) {
    val rows = listOf("1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm")
    Column(verticalArrangement = Arrangement.spacedBy(7.dp)) {
        rows.forEach { row ->
            Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                row.forEach { key -> Button(onClick = { client.key(key.toString()) }, modifier = Modifier.weight(1f).height(52.dp), contentPadding = PaddingValues(0.dp)) { Text(key.toString().uppercase()) } }
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
            listOf("Ctrl", "Alt", "Space", "Backspace", "Enter").forEach { key -> Button(onClick = { client.key(key) }, modifier = Modifier.weight(1f).height(48.dp), contentPadding = PaddingValues(2.dp)) { Text(if (key == "Space") "␣" else key, style = MaterialTheme.typography.labelSmall) } }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
            listOf("ArrowLeft", "ArrowDown", "ArrowUp", "ArrowRight").forEach { key -> Button(onClick = { client.key(key) }, modifier = Modifier.weight(1f).height(48.dp)) { Text(key.removePrefix("Arrow")) } }
        }
    }
}

@Composable
private fun MousePanel(client: PhoneControllerClient) {
    Column {
        Box(Modifier.fillMaxWidth().height(360.dp).background(Panel, RoundedCornerShape(20.dp)).pointerInput(Unit) {
            detectDragGestures { change, amount -> change.consume(); client.mouseMove(amount.x, amount.y) }
        }.pointerInput(Unit) {
            detectTapGestures(onTap = { client.click("left") }, onDoubleTap = { client.click("right") })
        }, contentAlignment = Alignment.Center) { Text("Slide to move · tap to click", color = Color.LightGray) }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Button(onClick = { client.click("left") }, modifier = Modifier.weight(1f)) { Text("Left click") }
            Button(onClick = { client.click("right") }, modifier = Modifier.weight(1f)) { Text("Right click") }
        }
    }
}

@Composable
private fun GamepadPanel(client: PhoneControllerClient) {
    Text("Sticks and buttons", color = Color.LightGray, modifier = Modifier.padding(bottom = 10.dp))
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
        StickControl("left", client)
        StickControl("right", client)
    }
    Column(Modifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
        listOf("Y", "X", "B", "A", "LB", "RB", "Back", "Start").chunked(2).forEach { row ->
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                row.forEach { button -> Button(onClick = { client.padButton(button, true); client.padButton(button, false) }, modifier = Modifier.size(82.dp)) { Text(button) } }
            }
        }
    }
    Text("Gamepad output requires the ViGEmBus driver on Windows. Keyboard and mouse work without it.", color = Color.Gray, style = MaterialTheme.typography.bodySmall, modifier = Modifier.padding(top = 12.dp))
}

@Composable
private fun StickControl(side: String, client: PhoneControllerClient) {
    var x by remember(side) { mutableStateOf(0f) }
    var y by remember(side) { mutableStateOf(0f) }
    Box(Modifier.padding(8.dp).size(132.dp).background(Panel, RoundedCornerShape(100.dp)).pointerInput(side) {
        detectDragGestures(onDragEnd = { x = 0f; y = 0f; client.padAxes(side, 0f, 0f) }) { change, amount ->
            change.consume()
            x = (x + amount.x / 70f).coerceIn(-1f, 1f)
            y = (y - amount.y / 70f).coerceIn(-1f, 1f)
            client.padAxes(side, x, y)
        }
    }, contentAlignment = Alignment.Center) { Text(if (side == "left") "L" else "R", color = Color.LightGray) }
}
