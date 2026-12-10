package com.phonecontroller.app

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.rememberUpdatedState
import kotlin.math.roundToInt

private val Ink = Color(0xFF0B1119)
private val Panel = Color(0xFF151F2C)
private val PanelRaised = Color(0xFF1D2A3A)
private val Outline = Color(0xFF304154)
private val Mint = Color(0xFF91E8C5)
private val PrimaryText = Color(0xFFF1F6F8)
private val MutedText = Color(0xFFA2B2C1)
private val ErrorColor = Color(0xFFFFA99F)

private enum class ControlMode(val title: String) { KEYBOARD("Keyboard"), MOUSE("Mouse"), GAMEPAD("Gamepad") }

@Composable
fun ControllerScreen() {
    val context = LocalContext.current
    var connection by remember { mutableStateOf(ConnectionState()) }
    var discovery by remember { mutableStateOf(DiscoveryState()) }
    var address by remember { mutableStateOf("") }
    var pin by remember { mutableStateOf("") }
    var selectedPc by remember { mutableStateOf<DiscoveredPc?>(null) }
    var mode by remember { mutableStateOf(ControlMode.KEYBOARD) }

    val client = remember { PhoneControllerClient { connection = it } }
    val lanDiscovery = remember { LanDiscovery(context) { discovery = it } }
    DisposableEffect(client, lanDiscovery) {
        onDispose {
            lanDiscovery.close()
            client.disconnect()
        }
    }

    LaunchedEffect(connection.connected) {
        if (connection.connected) lanDiscovery.stop()
    }

    LaunchedEffect(discovery.devices, address, selectedPc) {
        if (address.isBlank() && selectedPc == null && discovery.devices.size == 1) {
            selectedPc = discovery.devices.first()
        }
        if (selectedPc != null && selectedPc !in discovery.devices) selectedPc = null
    }

    Column(
        Modifier
            .fillMaxSize()
            .background(Ink)
            .systemBarsPadding()
            .imePadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 18.dp, vertical = 14.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp)
    ) {
        Header(connection)
        if (!connection.connected) {
            PairingScreen(
                connection = connection,
                discovery = discovery,
                selectedPc = selectedPc,
                address = address,
                pin = pin,
                onAddressChange = { address = it; selectedPc = null },
                onPinChange = { pin = it.filter(Char::isDigit).take(6) },
                onScan = { selectedPc = null; lanDiscovery.scan() },
                onSelectPc = { selectedPc = it; address = "" },
                onConnect = {
                    val chosen = selectedPc
                    val host = address.trim().ifBlank { chosen?.address.orEmpty() }
                    val port = if (address.isBlank()) chosen?.port else null
                    client.connect(host, port, pin)
                },
                onRetry = {
                    if (address.isBlank() && selectedPc == null) lanDiscovery.scan()
                    else client.connect(address.trim().ifBlank { selectedPc?.address.orEmpty() }, if (address.isBlank()) selectedPc?.port else null, pin)
                }
            )
        } else {
            ModeSelector(mode = mode, onSelect = { mode = it })
            when (mode) {
                ControlMode.KEYBOARD -> KeyboardPanel(client)
                ControlMode.MOUSE -> MousePanel(client)
                ControlMode.GAMEPAD -> GamepadPanel(client, connection.gamepadAvailable)
            }
            OutlinedButton(
                onClick = { client.disconnect(); mode = ControlMode.KEYBOARD },
                modifier = Modifier.fillMaxWidth().height(50.dp),
                shape = RoundedCornerShape(16.dp),
                border = androidx.compose.foundation.BorderStroke(1.dp, Outline),
                colors = ButtonDefaults.outlinedButtonColors(contentColor = PrimaryText)
            ) { Text("Disconnect from PC", fontWeight = FontWeight.SemiBold) }
        }
        Footer()
    }
}

@Composable
private fun Header(connection: ConnectionState) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        Box(
            Modifier.size(46.dp).clip(RoundedCornerShape(15.dp)).background(Mint),
            contentAlignment = Alignment.Center
        ) {
            Text("PC", color = Ink, fontWeight = FontWeight.Black, fontSize = 14.sp)
        }
        Column(Modifier.weight(1f).padding(start = 12.dp)) {
            Text("Phone Controller", color = PrimaryText, fontSize = 21.sp, fontWeight = FontWeight.Bold)
            Text("LOCAL PC CONTROL", color = MutedText, fontSize = 9.sp, letterSpacing = 1.4.sp, fontWeight = FontWeight.SemiBold)
        }
        StatusPill(connection)
    }
}

@Composable
private fun StatusPill(connection: ConnectionState) {
    val color = when {
        connection.connected -> Mint
        connection.phase == ConnectionPhase.ERROR -> ErrorColor
        else -> MutedText
    }
    Surface(color = PanelRaised, shape = CircleShape, border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
        Row(Modifier.padding(horizontal = 10.dp, vertical = 7.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(7.dp).clip(CircleShape).background(color))
            Text(
                when {
                    connection.connected -> "ONLINE"
                    connection.busy -> "LINKING"
                    else -> "READY"
                },
                Modifier.padding(start = 6.dp),
                color = color,
                fontSize = 9.sp,
                fontWeight = FontWeight.Bold,
                letterSpacing = .5.sp
            )
        }
    }
}

@Composable
private fun PairingScreen(
    connection: ConnectionState,
    discovery: DiscoveryState,
    selectedPc: DiscoveredPc?,
    address: String,
    pin: String,
    onAddressChange: (String) -> Unit,
    onPinChange: (String) -> Unit,
    onScan: () -> Unit,
    onSelectPc: (DiscoveredPc) -> Unit,
    onConnect: () -> Unit,
    onRetry: () -> Unit
) {
    Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
        Column {
            Text("Connect to your PC", color = PrimaryText, fontSize = 24.sp, fontWeight = FontWeight.Bold)
            Text("Both devices should be on the same private Wi-Fi.", color = MutedText, fontSize = 13.sp, modifier = Modifier.padding(top = 4.dp))
        }

        Surface(color = Panel, shape = RoundedCornerShape(22.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
            Column(Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text("FIND YOUR COMPUTER", color = Mint, fontSize = 9.sp, fontWeight = FontWeight.Bold, letterSpacing = 1.2.sp)
                        Text(discovery.message, color = MutedText, fontSize = 12.sp, modifier = Modifier.padding(top = 4.dp))
                    }
                    Button(
                        onClick = onScan,
                        enabled = !discovery.scanning,
                        shape = RoundedCornerShape(13.dp),
                        colors = ButtonDefaults.buttonColors(containerColor = PanelRaised, contentColor = PrimaryText, disabledContainerColor = PanelRaised),
                        contentPadding = PaddingValues(horizontal = 13.dp, vertical = 9.dp)
                    ) {
                        if (discovery.scanning) CircularProgressIndicator(Modifier.size(15.dp), color = Mint, strokeWidth = 2.dp)
                        else Text("Scan", fontWeight = FontWeight.SemiBold)
                    }
                }

                if (discovery.devices.isNotEmpty()) {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        discovery.devices.forEach { pc ->
                            PcRow(pc, selected = selectedPc?.id == pc.id, onClick = { onSelectPc(pc) })
                        }
                    }
                }

                OutlinedTextField(
                    value = address,
                    onValueChange = onAddressChange,
                    modifier = Modifier.fillMaxWidth(),
                    singleLine = true,
                    label = { Text("PC IP address (optional)") },
                    placeholder = { Text("192.168.1.20") },
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Ascii),
                    shape = RoundedCornerShape(14.dp),
                    colors = inputColors()
                )

                OutlinedTextField(
                    value = pin,
                    onValueChange = onPinChange,
                    modifier = Modifier.fillMaxWidth(),
                    singleLine = true,
                    label = { Text("Six-digit PIN") },
                    placeholder = { Text("Enter the PIN shown on the PC") },
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword),
                    shape = RoundedCornerShape(14.dp),
                    colors = inputColors(),
                    textStyle = MaterialTheme.typography.titleLarge.copy(letterSpacing = 4.sp)
                )

                if (connection.message.isNotBlank() && connection.phase !in setOf(ConnectionPhase.IDLE, ConnectionPhase.DISCONNECTED)) {
                    Text(
                        connection.message,
                        color = if (connection.phase == ConnectionPhase.ERROR) ErrorColor else Mint,
                        fontSize = 12.sp
                    )
                }

                val canConnect = pin.length == 6 && (address.isNotBlank() || selectedPc != null) && !connection.busy
                Button(
                    onClick = onConnect,
                    enabled = canConnect,
                    modifier = Modifier.fillMaxWidth().height(52.dp),
                    shape = RoundedCornerShape(15.dp),
                    colors = ButtonDefaults.buttonColors(containerColor = Mint, contentColor = Ink, disabledContainerColor = PanelRaised, disabledContentColor = MutedText)
                ) {
                    Text(if (connection.busy) "Waiting for PC…" else "Connect to PC", fontWeight = FontWeight.Bold)
                }

                if (connection.phase == ConnectionPhase.ERROR || connection.phase == ConnectionPhase.DISCONNECTED) {
                    TextButton(onClick = onRetry, modifier = Modifier.align(Alignment.CenterHorizontally)) {
                        Text("Scan or try again", color = Mint, fontWeight = FontWeight.SemiBold)
                    }
                }
            }
        }

        Surface(color = Panel, shape = RoundedCornerShape(18.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
            Column(Modifier.padding(15.dp)) {
                Text("PRIVATE CONNECTION", color = Mint, fontSize = 9.sp, fontWeight = FontWeight.Bold, letterSpacing = 1.1.sp)
                Text("The PC asks you to approve the connection. Keep the host app open while using the controls.", color = MutedText, fontSize = 12.sp, lineHeight = 18.sp, modifier = Modifier.padding(top = 6.dp))
            }
        }
    }
}

@Composable
private fun PcRow(pc: DiscoveredPc, selected: Boolean, onClick: () -> Unit) {
    val edge = if (selected) Mint else Outline
    Row(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(if (selected) Color(0xFF1B342F) else PanelRaised)
            .border(1.dp, edge, RoundedCornerShape(14.dp)).clickable(onClick = onClick).padding(horizontal = 12.dp, vertical = 11.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Box(Modifier.size(31.dp).clip(RoundedCornerShape(10.dp)).background(if (selected) Mint else Color(0xFF293B4E)), contentAlignment = Alignment.Center) {
            Text("PC", color = if (selected) Ink else PrimaryText, fontSize = 9.sp, fontWeight = FontWeight.Bold)
        }
        Column(Modifier.weight(1f).padding(start = 10.dp)) {
            Text(pc.name, color = PrimaryText, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
            Text(pc.address, color = MutedText, fontSize = 11.sp)
        }
        Text(if (selected) "SELECTED" else "CHOOSE", color = if (selected) Mint else MutedText, fontSize = 8.sp, fontWeight = FontWeight.Bold)
    }
}

@Composable
private fun ModeSelector(mode: ControlMode, onSelect: (ControlMode) -> Unit) {
    Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(Panel).padding(4.dp), horizontalArrangement = Arrangement.spacedBy(4.dp)) {
        ControlMode.entries.forEach { item ->
            val selected = item == mode
            Box(
                Modifier.weight(1f).clip(RoundedCornerShape(12.dp)).background(if (selected) PanelRaised else Color.Transparent)
                    .clickable { onSelect(item) }.padding(vertical = 12.dp),
                contentAlignment = Alignment.Center
            ) {
                Text(item.title, color = if (selected) Mint else MutedText, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
            }
        }
    }
}

private data class KeySpec(val label: String, val code: String = label, val weight: Float = 1f, val modifierKey: Boolean = false)

@Composable
private fun KeyboardPanel(client: PhoneControllerClient) {
    var heldModifiers by remember { mutableStateOf(setOf<String>()) }
    val currentModifiers by rememberUpdatedState(heldModifiers)
    DisposableEffect(client) {
        onDispose { currentModifiers.forEach(client::keyUp) }
    }

    val rows = listOf(
        listOf("1","2","3","4","5","6","7","8","9","0").map { KeySpec(it) },
        "qwertyuiop".map { KeySpec(it.toString()) },
        "asdfghjkl".map { KeySpec(it.toString()) },
        listOf(KeySpec("⇧", "Shift", 1.35f, true)) + "zxcvbnm".map { KeySpec(it.toString()) } + KeySpec("⌫", "Backspace", 1.4f),
        listOf(KeySpec("Tab", "Tab", 1.1f), KeySpec("Ctrl", "Ctrl", 1.15f, true), KeySpec("Alt", "Alt", 1.05f, true), KeySpec("Space", "Space", 3.5f), KeySpec("Enter", "Enter", 1.5f)),
        listOf(KeySpec("Esc", "Escape", 1.1f), KeySpec("←", "ArrowLeft"), KeySpec("↓", "ArrowDown"), KeySpec("↑", "ArrowUp"), KeySpec("→", "ArrowRight"))
    )

    Surface(color = Panel, shape = RoundedCornerShape(20.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
        Column(Modifier.fillMaxWidth().padding(11.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text("KEYBOARD", color = Mint, fontSize = 9.sp, fontWeight = FontWeight.Bold, letterSpacing = 1.2.sp, modifier = Modifier.padding(start = 3.dp, bottom = 2.dp))
            rows.forEach { row ->
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                    row.forEach { key ->
                        val active = key.modifierKey && key.code in heldModifiers
                        KeyCap(
                            label = key.label,
                            modifier = Modifier.weight(key.weight).height(if (key.weight > 2f) 47.dp else 45.dp),
                            selected = active,
                            compact = key.weight < 1.4f,
                            onClick = {
                                if (key.modifierKey) {
                                    if (key.code in heldModifiers) {
                                        client.keyUp(key.code)
                                        heldModifiers = heldModifiers - key.code
                                    } else {
                                        client.keyDown(key.code)
                                        heldModifiers = heldModifiers + key.code
                                    }
                                } else client.pressKey(key.code)
                            }
                        )
                    }
                }
            }
            var showMore by remember { mutableStateOf(false) }
            TextButton(onClick = { showMore = !showMore }, modifier = Modifier.align(Alignment.End)) {
                Text(if (showMore) "Fewer keys" else "More keys · F1–F12", color = Mint, fontSize = 11.sp)
            }
            if (showMore) {
                Column(verticalArrangement = Arrangement.spacedBy(5.dp)) {
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                        listOf("CapsLock", "Home", "End", "PageUp", "PageDown", "Insert", "Delete").forEach { code ->
                            KeyCap(code.removeSuffix("Lock").replace("Page", "Pg"), Modifier.weight(1f).height(42.dp), compact = true) { client.pressKey(code) }
                        }
                    }
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                        (1..12).forEach { number ->
                            KeyCap("F$number", Modifier.weight(1f).height(40.dp), compact = true) { client.pressKey("F$number") }
                        }
                    }
                }
            }
            Text("Tap a modifier to hold it for shortcuts. Tap again to release.", color = MutedText, fontSize = 10.sp, modifier = Modifier.padding(horizontal = 3.dp, vertical = 2.dp))
        }
    }
}

@Composable
private fun KeyCap(label: String, modifier: Modifier = Modifier, selected: Boolean = false, compact: Boolean = false, onClick: () -> Unit) {
    Box(
        modifier.clip(RoundedCornerShape(10.dp))
            .background(if (selected) Color(0xFF25483C) else PanelRaised)
            .border(1.dp, if (selected) Mint else Outline, RoundedCornerShape(10.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 2.dp),
        contentAlignment = Alignment.Center
    ) {
        Text(label, color = if (selected) Mint else PrimaryText, fontSize = if (compact) 9.sp else 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
    }
}

@Composable
private fun MousePanel(client: PhoneControllerClient) {
    var holdingLeft by remember { mutableStateOf(false) }
    val latestHolding by rememberUpdatedState(holdingLeft)
    DisposableEffect(client) {
        onDispose { if (latestHolding) client.mouseButton("left", false) }
    }

    Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Surface(color = Panel, shape = RoundedCornerShape(20.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
            Column(Modifier.fillMaxWidth().padding(12.dp)) {
                Text("TOUCHPAD", color = Mint, fontSize = 9.sp, fontWeight = FontWeight.Bold, letterSpacing = 1.2.sp, modifier = Modifier.padding(start = 4.dp, bottom = 9.dp))
                Box(
                    Modifier.fillMaxWidth().height(250.dp).clip(RoundedCornerShape(17.dp))
                        .background(PanelRaised).border(1.dp, Outline, RoundedCornerShape(17.dp))
                        .pointerInput(client) {
                            detectDragGestures { change, amount ->
                                change.consume()
                                client.mouseMove(amount.x, amount.y)
                            }
                        }
                        .pointerInput(client) {
                            detectTapGestures(
                                onTap = { client.click("left") },
                                onDoubleTap = { client.click("left") },
                                onLongPress = { client.click("right") }
                            )
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text("MOVE POINTER", color = PrimaryText, fontSize = 13.sp, fontWeight = FontWeight.Bold, letterSpacing = 1.sp)
                        Text("Tap for left · hold for right click", color = MutedText, fontSize = 11.sp, modifier = Modifier.padding(top = 6.dp))
                    }
                }
            }
        }

        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            MouseAction("Left click", Modifier.weight(1f)) { client.click("left") }
            MouseAction("Right click", Modifier.weight(1f)) { client.click("right") }
            MouseAction("Middle", Modifier.weight(1f)) { client.click("middle") }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            MouseAction(if (holdingLeft) "Release drag" else "Hold left to drag", Modifier.weight(1.5f), selected = holdingLeft) {
                holdingLeft = !holdingLeft
                client.mouseButton("left", holdingLeft)
            }
            MouseAction("Scroll ↑", Modifier.weight(1f)) { client.scroll(0, 120) }
            MouseAction("Scroll ↓", Modifier.weight(1f)) { client.scroll(0, -120) }
        }
        Text("A long press sends a right click. Release drag before changing modes.", color = MutedText, fontSize = 10.sp, modifier = Modifier.padding(horizontal = 3.dp))
    }
}

@Composable
private fun MouseAction(text: String, modifier: Modifier = Modifier, selected: Boolean = false, onClick: () -> Unit) {
    Box(
        modifier.height(48.dp).clip(RoundedCornerShape(13.dp))
            .background(if (selected) Color(0xFF25483C) else Panel)
            .border(1.dp, if (selected) Mint else Outline, RoundedCornerShape(13.dp))
            .clickable(onClick = onClick),
        contentAlignment = Alignment.Center
    ) { Text(text, color = if (selected) Mint else PrimaryText, fontSize = 11.sp, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center) }
}

@Composable
private fun GamepadPanel(client: PhoneControllerClient, gamepadAvailable: Boolean) {
    Column(verticalArrangement = Arrangement.spacedBy(13.dp)) {
        Surface(color = Panel, shape = RoundedCornerShape(20.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
            Column(Modifier.fillMaxWidth().padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Text("ANALOG STICKS", color = Mint, fontSize = 9.sp, fontWeight = FontWeight.Bold, letterSpacing = 1.2.sp)
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
                    StickControl("LEFT STICK", "left", client)
                    StickControl("RIGHT STICK", "right", client)
                }
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    GamepadButton("L3", Modifier.weight(1f), "LeftStick", client)
                    GamepadButton("R3", Modifier.weight(1f), "RightStick", client)
                    GamepadButton("VIEW", Modifier.weight(1.2f), "Back", client)
                    GamepadButton("MENU", Modifier.weight(1.2f), "Start", client)
                }
            }
        }

        Surface(color = Panel, shape = RoundedCornerShape(20.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
            Row(Modifier.fillMaxWidth().padding(14.dp), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                Column(horizontalAlignment = Alignment.CenterHorizontally) {
                    Text("D-PAD", color = MutedText, fontSize = 8.sp, fontWeight = FontWeight.Bold, letterSpacing = .8.sp)
                    Spacer(Modifier.height(6.dp))
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column {
                            Spacer(Modifier.size(43.dp))
                            GamepadButton("◀", Modifier.size(43.dp), "Left", client)
                        }
                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                            GamepadButton("▲", Modifier.size(43.dp), "Up", client)
                            GamepadButton("▼", Modifier.size(43.dp), "Down", client)
                        }
                        Column {
                            Spacer(Modifier.size(43.dp))
                            GamepadButton("▶", Modifier.size(43.dp), "Right", client)
                        }
                    }
                }

                Column(horizontalAlignment = Alignment.CenterHorizontally) {
                    Text("FACE BUTTONS", color = MutedText, fontSize = 8.sp, fontWeight = FontWeight.Bold, letterSpacing = .8.sp)
                    Spacer(Modifier.height(6.dp))
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column {
                            Spacer(Modifier.size(48.dp))
                            GamepadButton("X", Modifier.size(48.dp), "X", client)
                        }
                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                            GamepadButton("Y", Modifier.size(48.dp), "Y", client)
                            GamepadButton("A", Modifier.size(48.dp), "A", client)
                        }
                        Column {
                            Spacer(Modifier.size(48.dp))
                            GamepadButton("B", Modifier.size(48.dp), "B", client)
                        }
                    }
                }
            }
        }

        Surface(color = Panel, shape = RoundedCornerShape(20.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
            Column(Modifier.fillMaxWidth().padding(horizontal = 15.dp, vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                TriggerSlider("LEFT TRIGGER · LT", client, left = true)
                TriggerSlider("RIGHT TRIGGER · RT", client, left = false)
            }
        }

        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            GamepadButton("LB", Modifier.weight(1f).height(46.dp), "LB", client)
            GamepadButton("RB", Modifier.weight(1f).height(46.dp), "RB", client)
            GamepadButton("GUIDE", Modifier.weight(1.3f).height(46.dp), "Guide", client)
        }

        Surface(color = Panel, shape = RoundedCornerShape(16.dp), border = androidx.compose.foundation.BorderStroke(1.dp, if (gamepadAvailable) Outline else Color(0xFF6B5637))) {
            Text(
                if (gamepadAvailable) "Virtual gamepad connected to Windows."
                else "Install ViGEmBus on Windows to enable gamepad output. Keyboard and mouse work without it.",
                color = if (gamepadAvailable) Mint else Color(0xFFFFD89D),
                fontSize = 11.sp,
                lineHeight = 17.sp,
                modifier = Modifier.padding(13.dp)
            )
        }
    }
}

@Composable
private fun StickControl(label: String, side: String, client: PhoneControllerClient) {
    var axis by remember(side) { mutableStateOf(Offset.Zero) }
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Box(
            Modifier.size(132.dp).clip(CircleShape).background(PanelRaised)
                .border(1.dp, Outline, CircleShape)
                .pointerInput(side) {
                    fun moveTo(point: Offset) {
                        val radius = minOf(size.width, size.height) * .34f
                        var x = (point.x - size.width / 2) / radius
                        var y = (size.height / 2 - point.y) / radius
                        val length = kotlin.math.sqrt(x * x + y * y)
                        if (length > 1f) { x /= length; y /= length }
                        axis = Offset(x, y)
                        client.padAxes(side, x, y)
                    }
                    detectDragGestures(
                        onDragStart = ::moveTo,
                        onDragEnd = { axis = Offset.Zero; client.padAxes(side, 0f, 0f) },
                        onDragCancel = { axis = Offset.Zero; client.padAxes(side, 0f, 0f) }
                    ) { change, _ -> change.consume(); moveTo(change.position) }
                },
            contentAlignment = Alignment.Center
        ) {
            Canvas(Modifier.fillMaxSize()) {
                val center = Offset(size.width / 2, size.height / 2)
                drawCircle(Color(0xFF253548), size.minDimension * .40f, center)
                drawCircle(Outline, size.minDimension * .40f, center, style = androidx.compose.ui.graphics.drawscope.Stroke(2.dp.toPx()))
                val knob = Offset(center.x + axis.x * size.width * .28f, center.y - axis.y * size.height * .28f)
                drawCircle(Mint, size.minDimension * .18f, knob)
                drawCircle(Color(0xFF385044), size.minDimension * .12f, knob)
            }
        }
        Text(label, color = MutedText, fontSize = 9.sp, fontWeight = FontWeight.Bold, letterSpacing = .8.sp, modifier = Modifier.padding(top = 6.dp))
    }
}

@Composable
private fun GamepadButton(label: String, modifier: Modifier, button: String, client: PhoneControllerClient) {
    val haptics = LocalHapticFeedback.current
    Box(
        modifier.clip(RoundedCornerShape(13.dp)).background(PanelRaised).border(1.dp, Outline, RoundedCornerShape(13.dp))
            .pointerInput(button) {
                detectTapGestures(onPress = {
                    haptics.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                    client.padButton(button, true)
                    try { tryAwaitRelease() } finally { client.padButton(button, false) }
                })
            },
        contentAlignment = Alignment.Center
    ) {
        Text(label, color = PrimaryText, fontSize = if (label.length > 3) 9.sp else 12.sp, fontWeight = FontWeight.Bold, letterSpacing = .5.sp)
    }
}

@Composable
private fun TriggerSlider(label: String, client: PhoneControllerClient, left: Boolean) {
    var value by remember { mutableFloatStateOf(0f) }
    Column {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text(label, color = MutedText, fontSize = 9.sp, fontWeight = FontWeight.Bold, letterSpacing = .8.sp)
            Text("${(value * 100).roundToInt()}%", color = PrimaryText, fontSize = 10.sp, fontWeight = FontWeight.SemiBold)
        }
        Slider(
            value = value,
            onValueChange = {
                value = it
                client.padTriggers(if (left) it else 0f, if (left) 0f else it)
            },
            colors = SliderDefaults.colors(thumbColor = Mint, activeTrackColor = Mint, inactiveTrackColor = PanelRaised),
            modifier = Modifier.height(32.dp)
        )
    }
}

@Composable
private fun Footer() {
    Text(
        "Same private Wi-Fi · Desktop approval required",
        Modifier.fillMaxWidth().padding(vertical = 5.dp),
        color = MutedText,
        fontSize = 10.sp,
        textAlign = TextAlign.Center
    )
}

@Composable
private fun inputColors() = OutlinedTextFieldDefaults.colors(
    focusedTextColor = PrimaryText,
    unfocusedTextColor = PrimaryText,
    focusedContainerColor = PanelRaised,
    unfocusedContainerColor = PanelRaised,
    focusedBorderColor = Mint,
    unfocusedBorderColor = Outline,
    focusedLabelColor = Mint,
    unfocusedLabelColor = MutedText,
    cursorColor = Mint
)
