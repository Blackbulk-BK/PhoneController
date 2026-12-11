package com.phonecontroller.app

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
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
import androidx.compose.ui.unit.Density
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.ui.graphics.toArgb
import androidx.core.view.WindowCompat
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.runtime.CompositionLocalProvider
import org.json.JSONObject
import kotlin.math.roundToInt
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.core.content.ContextCompat

private data class UiPalette(val background: Color, val panel: Color, val raised: Color, val outline: Color, val accent: Color, val text: Color, val muted: Color, val error: Color)
private val DarkPalette = UiPalette(Color(0xFF0B1119), Color(0xFF151F2C), Color(0xFF1D2A3A), Color(0xFF304154), Color(0xFF91E8C5), Color(0xFFF1F6F8), Color(0xFFA2B2C1), Color(0xFFFFA99F))
private val LightPalette = UiPalette(Color(0xFFF3F6F8), Color(0xFFFFFFFF), Color(0xFFE8EEF2), Color(0xFFC6D0D8), Color(0xFF176B52), Color(0xFF18252E), Color(0xFF526674), Color(0xFFB42318))
private val LocalUiPalette = compositionLocalOf { DarkPalette }
private val Ink: Color @Composable get() = LocalUiPalette.current.background
private val Panel: Color @Composable get() = LocalUiPalette.current.panel
private val PanelRaised: Color @Composable get() = LocalUiPalette.current.raised
private val Outline: Color @Composable get() = LocalUiPalette.current.outline
private val Mint: Color @Composable get() = LocalUiPalette.current.accent
private val PrimaryText: Color @Composable get() = LocalUiPalette.current.text
private val MutedText: Color @Composable get() = LocalUiPalette.current.muted
private val ErrorColor: Color @Composable get() = LocalUiPalette.current.error

private data class PadLayoutEditor(
    val positions: Map<String, Offset>,
    val editing: Boolean,
    val scale: Float,
    val move: (String, Float, Float) -> Unit,
    val save: () -> Unit
)

private val LocalPadLayoutEditor = compositionLocalOf {
    PadLayoutEditor(emptyMap(), false, 1f, { _, _, _ -> }, {})
}
private val PadMappingChoices = listOf("A", "B", "X", "Y", "LB", "RB", "Back", "Start", "LeftStick", "RightStick", "Up", "Down", "Left", "Right")
private val PadDefaultPositions = mapOf(
    "LT" to Offset(.18f, .08f), "RT" to Offset(.82f, .08f),
    "LB" to Offset(.18f, .18f), "RB" to Offset(.82f, .18f),
    "Back" to Offset(.44f, .20f), "Start" to Offset(.56f, .20f), "Guide" to Offset(.50f, .38f),
    "Up" to Offset(.20f, .32f), "Left" to Offset(.105f, .47f), "Right" to Offset(.295f, .47f), "Down" to Offset(.20f, .62f),
    "Y" to Offset(.80f, .32f), "X" to Offset(.705f, .47f), "B" to Offset(.895f, .47f), "A" to Offset(.80f, .62f)
)

private enum class ControlMode(val title: String) { KEYBOARD("Keyboard"), MOUSE("Mouse"), GAMEPAD("Gamepad") }

@Composable
fun ControllerScreen(client: PhoneControllerClient, connection: ConnectionState) {
    val context = LocalContext.current
    val preferences = remember { context.getSharedPreferences("phone-controller", android.content.Context.MODE_PRIVATE) }
    var themeChoice by remember { mutableStateOf(preferences.getString("theme", "system") ?: "system") }
    var accentChoice by remember { mutableStateOf(preferences.getString("accent", "mint") ?: "mint") }
    var fontChoice by remember { mutableStateOf(preferences.getString("font", "sans") ?: "sans") }
    var fontScale by remember { mutableFloatStateOf(preferences.getFloat("font-scale", 1f).coerceIn(.85f, 1.2f)) }
    var showAppearance by remember { mutableStateOf(false) }
    val dark = when (themeChoice) { "dark" -> true; "light" -> false; else -> isSystemInDarkTheme() }
    val palette = remember(dark, accentChoice) { resolvePalette(dark, accentChoice) }
    val typeface = when (fontChoice) { "serif" -> androidx.compose.ui.text.font.FontFamily.Serif; "mono" -> androidx.compose.ui.text.font.FontFamily.Monospace; else -> androidx.compose.ui.text.font.FontFamily.SansSerif }
    val density = LocalDensity.current
    val scheme = if (dark) darkColorScheme(
        primary = palette.accent, onPrimary = palette.background, secondary = palette.accent, onSecondary = palette.background,
        background = palette.background, onBackground = palette.text, surface = palette.panel, onSurface = palette.text,
        error = palette.error
    ) else lightColorScheme(
        primary = palette.accent, onPrimary = Color.White, secondary = palette.accent, onSecondary = Color.White,
        background = palette.background, onBackground = palette.text, surface = palette.panel, onSurface = palette.text,
        error = palette.error
    )
    val activity = context as? android.app.Activity
    SideEffect {
        activity?.window?.statusBarColor = palette.background.toArgb()
        activity?.window?.navigationBarColor = palette.background.toArgb()
        activity?.window?.let {
            val controller = WindowCompat.getInsetsController(it, it.decorView)
            controller.isAppearanceLightStatusBars = !dark
            controller.isAppearanceLightNavigationBars = !dark
        }
    }
    CompositionLocalProvider(LocalDensity provides Density(density.density, density.fontScale * fontScale)) {
      MaterialTheme(colorScheme = scheme) {
        CompositionLocalProvider(LocalUiPalette provides palette, androidx.compose.material3.LocalTextStyle provides MaterialTheme.typography.bodyLarge.copy(fontFamily = typeface)) {
            ControllerScreenBody(client, connection) { showAppearance = true }
            if (showAppearance) {
                AppearanceSettingsDialog(
                    themeChoice, accentChoice, fontChoice, fontScale,
                    onTheme = { themeChoice = it; preferences.edit().putString("theme", it).apply() },
                    onAccent = { accentChoice = it; preferences.edit().putString("accent", it).apply() },
                    onFont = { fontChoice = it; preferences.edit().putString("font", it).apply() },
                    onFontScale = { fontScale = it; preferences.edit().putFloat("font-scale", it).apply() },
                    onReset = { themeChoice = "system"; accentChoice = "mint"; fontChoice = "sans"; fontScale = 1f; preferences.edit().remove("theme").remove("accent").remove("font").remove("font-scale").apply() },
                    onClose = { showAppearance = false }
                )
            }
        }
      }
    }
}

private fun resolvePalette(dark: Boolean, accent: String): UiPalette {
    val selected = when (accent) {
        "blue" -> if (dark) Color(0xFF8FC6FF) else Color(0xFF1B5E9B)
        "coral" -> if (dark) Color(0xFFFF9A8F) else Color(0xFFAA3B32)
        "violet" -> if (dark) Color(0xFFC5A6FF) else Color(0xFF61449B)
        else -> if (dark) DarkPalette.accent else LightPalette.accent
    }
    val base = if (dark) DarkPalette else LightPalette
    return base.copy(accent = selected)
}

@Composable
private fun AppearanceSettingsDialog(theme: String, accent: String, font: String, fontScale: Float, onTheme: (String) -> Unit, onAccent: (String) -> Unit, onFont: (String) -> Unit, onFontScale: (Float) -> Unit, onReset: () -> Unit, onClose: () -> Unit) {
    AlertDialog(
        onDismissRequest = onClose,
        title = { Text("Customization", fontWeight = FontWeight.Bold) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Text("THEME", color = Mint, fontSize = 10.sp, fontWeight = FontWeight.Bold)
                listOf("system" to "System default", "light" to "Light", "dark" to "Dark").forEach { (value, label) ->
                    Row(Modifier.fillMaxWidth().clickable { onTheme(value) }.padding(vertical = 3.dp), verticalAlignment = Alignment.CenterVertically) {
                        RadioButton(selected = theme == value, onClick = { onTheme(value) }, colors = RadioButtonDefaults.colors(selectedColor = Mint))
                        Text(label, color = PrimaryText)
                    }
                }
                Text("ACCENT COLOR", color = Mint, fontSize = 10.sp, fontWeight = FontWeight.Bold, modifier = Modifier.padding(top = 8.dp))
                listOf("mint" to "Mint", "blue" to "Blue", "coral" to "Coral", "violet" to "Violet").forEach { (value, label) ->
                    Row(Modifier.fillMaxWidth().clickable { onAccent(value) }.padding(vertical = 3.dp), verticalAlignment = Alignment.CenterVertically) {
                        RadioButton(selected = accent == value, onClick = { onAccent(value) }, colors = RadioButtonDefaults.colors(selectedColor = Mint))
                        Text(label, color = PrimaryText)
                    }
                }
                Text("FONT FAMILY", color = Mint, fontSize = 10.sp, fontWeight = FontWeight.Bold, modifier = Modifier.padding(top = 8.dp))
                listOf("sans" to "Sans", "serif" to "Serif", "mono" to "Monospace").forEach { (value, label) ->
                    Row(Modifier.fillMaxWidth().clickable { onFont(value) }.padding(vertical = 2.dp), verticalAlignment = Alignment.CenterVertically) {
                        RadioButton(selected = font == value, onClick = { onFont(value) }, colors = RadioButtonDefaults.colors(selectedColor = Mint))
                        Text(label, color = PrimaryText)
                    }
                }
                Text("TEXT SIZE · ${(fontScale * 100).toInt()}%", color = Mint, fontSize = 10.sp, fontWeight = FontWeight.Bold, modifier = Modifier.padding(top = 8.dp))
                Slider(value = fontScale, onValueChange = onFontScale, valueRange = .85f..1.2f, colors = SliderDefaults.colors(thumbColor = Mint, activeTrackColor = Mint))
            }
        },
        confirmButton = { TextButton(onClick = onClose) { Text("Done", color = Mint) } },
        dismissButton = { TextButton(onClick = onReset) { Text("Reset defaults", color = MutedText) } },
        containerColor = Panel,
        titleContentColor = PrimaryText,
        textContentColor = PrimaryText
    )
}

@Composable
private fun ControllerScreenBody(client: PhoneControllerClient, connection: ConnectionState, onSettingsClick: () -> Unit) {
    val context = LocalContext.current
    var discovery by remember { mutableStateOf(DiscoveryState()) }
    var address by remember { mutableStateOf("") }
    var tlsFingerprint by remember { mutableStateOf("") }
    var fingerprintVerified by remember { mutableStateOf(false) }
    var pin by remember { mutableStateOf("") }
    var selectedPc by remember { mutableStateOf<DiscoveredPc?>(null) }
    var mode by remember { mutableStateOf(ControlMode.KEYBOARD) }

    val lanDiscovery = remember { LanDiscovery(context) { discovery = it } }
    val scanPermission = if (android.os.Build.VERSION.SDK_INT >= 33) android.Manifest.permission.NEARBY_WIFI_DEVICES else android.Manifest.permission.ACCESS_FINE_LOCATION
    val permissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) lanDiscovery.scan()
        else discovery = discovery.copy(message = "Nearby-device permission is needed to scan. You can still enter the PC address and TLS pin manually.")
    }
    fun startDiscoveryScan() {
        if (android.os.Build.VERSION.SDK_INT < 23 || ContextCompat.checkSelfPermission(context, scanPermission) == android.content.pm.PackageManager.PERMISSION_GRANTED) {
            lanDiscovery.scan()
        } else permissionLauncher.launch(scanPermission)
    }
    LaunchedEffect(Unit) { startDiscoveryScan() }
    var lastAutomaticAttempt by remember { mutableStateOf("") }
    fun connectToPc() {
        val target = address.trim().ifBlank { selectedPc?.address.orEmpty() }
        val targetPort = if (address.isBlank()) selectedPc?.port else null
        lastAutomaticAttempt = "$target|${selectedPc?.port}|$pin|$tlsFingerprint"
        client.connect(target, targetPort, pin, tlsFingerprint)
    }
    LaunchedEffect(pin, address, selectedPc, tlsFingerprint, fingerprintVerified) {
        val validTlsPin = tlsFingerprint.filter(Char::isLetterOrDigit).length == 64
        val target = address.trim().ifBlank { selectedPc?.address.orEmpty() }
        val attemptKey = "$target|${selectedPc?.port}|$pin|$tlsFingerprint"
        if (pin.length == 6 && validTlsPin && fingerprintVerified && target.isNotBlank() && !connection.busy && attemptKey != lastAutomaticAttempt) connectToPc()
    }
    DisposableEffect(client, lanDiscovery) {
        onDispose {
            lanDiscovery.close()
        }
    }

    LaunchedEffect(connection.connected) {
        if (connection.connected) lanDiscovery.stop()
    }

    LaunchedEffect(discovery.devices, address, selectedPc) {
        if (address.isBlank() && selectedPc == null && discovery.devices.size == 1) {
            selectedPc = discovery.devices.first()
            tlsFingerprint = selectedPc?.tlsFingerprint.orEmpty()
        }
        if (selectedPc != null && selectedPc !in discovery.devices) { selectedPc = null; tlsFingerprint = ""; fingerprintVerified = false }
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
        Header(connection, onSettingsClick)
        if (!connection.connected) {
            PairingScreen(
                connection = connection,
                discovery = discovery,
                selectedPc = selectedPc,
                address = address,
                tlsFingerprint = tlsFingerprint,
                fingerprintVerified = fingerprintVerified,
                pin = pin,
                onAddressChange = { address = it; selectedPc = null; tlsFingerprint = ""; fingerprintVerified = false },
                onFingerprintChange = { tlsFingerprint = it; fingerprintVerified = false },
                onFingerprintVerified = { fingerprintVerified = it },
                onPinChange = { pin = it.filter(Char::isDigit).take(6) },
                onScan = { selectedPc = null; tlsFingerprint = ""; fingerprintVerified = false; startDiscoveryScan() },
                onSelectPc = { selectedPc = it; address = ""; tlsFingerprint = it.tlsFingerprint; fingerprintVerified = false },
                onConnect = { connectToPc() },
                onRetry = {
                    if (address.isBlank() && selectedPc == null) startDiscoveryScan()
                    else { lastAutomaticAttempt = ""; connectToPc() }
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
private fun Header(connection: ConnectionState, onSettingsClick: () -> Unit) {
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
        TextButton(onClick = onSettingsClick, contentPadding = PaddingValues(horizontal = 5.dp)) {
            Text("⚙", color = Mint, fontSize = 18.sp)
        }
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
    tlsFingerprint: String,
    fingerprintVerified: Boolean,
    pin: String,
    onAddressChange: (String) -> Unit,
    onFingerprintChange: (String) -> Unit,
    onFingerprintVerified: (Boolean) -> Unit,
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
                    value = tlsFingerprint,
                    onValueChange = onFingerprintChange,
                    modifier = Modifier.fillMaxWidth(),
                    singleLine = true,
                    label = { Text("PC TLS SHA-256 pin") },
                    placeholder = { Text("Auto-filled by scan; paste from desktop for manual IP") },
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Ascii),
                    shape = RoundedCornerShape(14.dp),
                    colors = inputColors(),
                    textStyle = MaterialTheme.typography.bodySmall
                )

                val verificationCode = tlsFingerprint.filter(Char::isLetterOrDigit).uppercase().take(8)
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Checkbox(
                        checked = fingerprintVerified,
                        onCheckedChange = onFingerprintVerified,
                        enabled = verificationCode.length == 8,
                        colors = CheckboxDefaults.colors(checkedColor = Mint, checkmarkColor = Ink, uncheckedColor = Outline)
                    )
                    Text(
                        if (verificationCode.length == 8) "I checked $verificationCode against the desktop" else "Scan for a verified desktop TLS pin",
                        color = MutedText,
                        fontSize = 11.sp,
                        lineHeight = 16.sp
                    )
                }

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

                val validFingerprint = tlsFingerprint.filter(Char::isLetterOrDigit).length == 64
                val canConnect = pin.length == 6 && validFingerprint && fingerprintVerified && (address.isNotBlank() || selectedPc != null) && !connection.busy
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
                    TextButton(onClick = onRetry, enabled = fingerprintVerified, modifier = Modifier.align(Alignment.CenterHorizontally)) {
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
            Text(if (pc.tlsFingerprint.length == 64) if (selected) "TLS PINNED" else "TLS" else "NO TLS PIN", color = if (selected && pc.tlsFingerprint.length == 64) Mint else MutedText, fontSize = 8.sp, fontWeight = FontWeight.Bold)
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

private data class KeySpec(
    val label: String,
    val code: String = label,
    val weight: Float = 1f,
    val modifierKey: Boolean = false,
    val character: String? = null,
    val shiftedCharacter: String? = null,
    val togglesSymbols: Boolean = false
)

@Composable
private fun KeyboardPanel(client: PhoneControllerClient) {
    var heldModifiers by remember { mutableStateOf(setOf<String>()) }
    var showSymbols by remember { mutableStateOf(false) }
    val currentModifiers by rememberUpdatedState(heldModifiers)
    DisposableEffect(client) {
        onDispose { currentModifiers.forEach(client::keyUp) }
    }

    val digitShift = listOf("!", "@", "#", "$", "%", "^", "&", "*", "(", ")")
    val numberRow = (0..9).map { index ->
        val digit = ((index + 1) % 10).toString()
        KeySpec(digit, code = digit, character = digit, shiftedCharacter = digitShift[index])
    }
    val rows = if (!showSymbols) listOf(
        numberRow,
        "qwertyuiop".map { char -> KeySpec(char.toString(), code = char.uppercase(), character = char.toString(), shiftedCharacter = char.uppercase()) },
        "asdfghjkl".map { char -> KeySpec(char.toString(), code = char.uppercase(), character = char.toString(), shiftedCharacter = char.uppercase()) },
        listOf(KeySpec("⇧", "Shift", 1.35f, true)) + "zxcvbnm".map { char -> KeySpec(char.toString(), code = char.uppercase(), character = char.toString(), shiftedCharacter = char.uppercase()) } + KeySpec("⌫", "Backspace", 1.4f),
        listOf(KeySpec("?123", "Symbols", 1.25f, togglesSymbols = true), KeySpec("Ctrl", "Ctrl", 1.05f, true), KeySpec("Alt", "Alt", .9f, true), KeySpec("Space", "Space", 2.7f, character = " "), KeySpec(".", ".", .75f, character = ".", shiftedCharacter = ">"), KeySpec("Enter", "Enter", 1.2f)),
        listOf(KeySpec("Tab", "Tab", 1.1f), KeySpec("Esc", "Escape", .9f), KeySpec("←", "ArrowLeft"), KeySpec("↓", "ArrowDown"), KeySpec("↑", "ArrowUp"), KeySpec("→", "ArrowRight"))
    ) else listOf(
        numberRow,
        listOf("~", "!", "@", "#", "$", "%", "^", "&", "*", "(", ")").map { KeySpec(it, it, .9f, character = it) },
        listOf("`", "-", "_", "=", "+", "[", "]", "{", "}", "\\", "|").map { KeySpec(it, it, .9f, character = it) },
        listOf(";", ":", "'", "\"", ",", "<", ".", ">", "/", "?").map { KeySpec(it, it, character = it) },
        listOf(KeySpec("ABC", "Symbols", 1.2f, togglesSymbols = true), KeySpec("Ctrl", "Ctrl", 1f, true), KeySpec("Alt", "Alt", .9f, true), KeySpec("Space", "Space", 2.8f, character = " "), KeySpec("⌫", "Backspace", 1f), KeySpec("Enter", "Enter", 1.2f)),
        listOf(KeySpec("Tab", "Tab", 1.1f), KeySpec("Esc", "Escape", .9f), KeySpec("←", "ArrowLeft"), KeySpec("↓", "ArrowDown"), KeySpec("↑", "ArrowUp"), KeySpec("→", "ArrowRight"))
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
                            secondary = key.shiftedCharacter,
                            onClick = {
                                if (key.togglesSymbols) {
                                    showSymbols = !showSymbols
                                } else if (key.modifierKey) {
                                    if (key.code in heldModifiers) {
                                        client.keyUp(key.code)
                                        heldModifiers = heldModifiers - key.code
                                    } else {
                                        client.keyDown(key.code)
                                        heldModifiers = heldModifiers + key.code
                                    }
                                } else if (key.character != null) {
                                    val usesShortcutModifier = heldModifiers.any { it == "Ctrl" || it == "Alt" }
                                    if (usesShortcutModifier) client.pressKey(key.code)
                                    else {
                                        val output = if ("Shift" in heldModifiers) key.shiftedCharacter ?: key.character.uppercase() else key.character
                                        client.typeText(output)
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
private fun KeyCap(label: String, modifier: Modifier = Modifier, selected: Boolean = false, compact: Boolean = false, secondary: String? = null, onClick: () -> Unit) {
    Box(
        modifier.clip(RoundedCornerShape(10.dp))
            .background(if (selected) Color(0xFF25483C) else PanelRaised)
            .border(1.dp, if (selected) Mint else Outline, RoundedCornerShape(10.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 2.dp),
        contentAlignment = Alignment.Center
    ) {
        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
            if (secondary != null) Text(secondary, color = if (selected) Mint else MutedText, fontSize = 7.sp, lineHeight = 8.sp, maxLines = 1)
            Text(label, color = if (selected) Mint else PrimaryText, fontSize = if (compact) 10.sp else 13.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
        }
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
                            awaitEachGesture {
                                val down = awaitFirstDown(requireUnconsumed = false)
                                var previous = down.position
                                var accumulatedX = 0f
                                var accumulatedY = 0f
                                var dragging = false
                                var gestureOwnsLeftButton = false
                                var multiTouch = false
                                var multiTouchMoved = false
                                var multiTouchMode = 0 // 0 = tap candidate, 1 = scroll, 2 = pinch zoom
                                var previousCentroid: Offset? = null
                                var previousSpan: Float? = null
                                var multiTouchDistance = Offset.Zero
                                var accumulatedPinch = 0f
                                var wheelRemainderX = 0f
                                var wheelRemainderY = 0f
                                var zoomWheelRemainder = 0f
                                try {
                                    while (true) {
                                        val event = awaitPointerEvent()
                                        val pressed = event.changes.filter { it.pressed }
                                        if (pressed.size >= 2 || multiTouch) {
                                            if (!multiTouch) {
                                                multiTouch = true
                                                if (gestureOwnsLeftButton) {
                                                    client.mouseButton("left", false)
                                                    gestureOwnsLeftButton = false
                                                }
                                            }
                                            if (pressed.size >= 2) {
                                                val firstFinger = pressed[0].position
                                                val secondFinger = pressed[1].position
                                                val centroid = Offset(
                                                    (firstFinger.x + secondFinger.x) / 2f,
                                                    (firstFinger.y + secondFinger.y) / 2f
                                                )
                                                val fingerDx = secondFinger.x - firstFinger.x
                                                val fingerDy = secondFinger.y - firstFinger.y
                                                val span = kotlin.math.sqrt(fingerDx * fingerDx + fingerDy * fingerDy)
                                                previousCentroid?.let { last ->
                                                    val dx = centroid.x - last.x
                                                    val dy = centroid.y - last.y
                                                    multiTouchDistance += Offset(dx, dy)
                                                    val spanDelta = span - (previousSpan ?: span)
                                                    accumulatedPinch += spanDelta
                                                    val slop = viewConfiguration.touchSlop
                                                    if (multiTouchMode == 0) {
                                                        if (kotlin.math.abs(accumulatedPinch) > slop) multiTouchMode = 2
                                                        else if (multiTouchDistance.x * multiTouchDistance.x + multiTouchDistance.y * multiTouchDistance.y > slop * slop) multiTouchMode = 1
                                                    }
                                                    multiTouchMoved = multiTouchMode != 0
                                                    if (multiTouchMode == 1) {
                                                        // Two-finger drag behaves like laptop touchpad scrolling.
                                                        wheelRemainderX -= dx * .8f
                                                        wheelRemainderY -= dy * .8f
                                                        val wheelX = (wheelRemainderX / 120f).toInt() * 120
                                                        val wheelY = (wheelRemainderY / 120f).toInt() * 120
                                                        if (wheelX != 0 || wheelY != 0) {
                                                            client.scroll(wheelX, wheelY)
                                                            wheelRemainderX -= wheelX
                                                            wheelRemainderY -= wheelY
                                                        }
                                                    } else if (multiTouchMode == 2) {
                                                        // Pinch maps to the familiar Ctrl+wheel zoom shortcut.
                                                        zoomWheelRemainder += spanDelta * 2f
                                                        val zoomWheel = (zoomWheelRemainder / 120f).toInt() * 120
                                                        if (zoomWheel != 0) {
                                                            client.keyDown("Ctrl")
                                                            client.scroll(0, zoomWheel)
                                                            client.keyUp("Ctrl")
                                                            zoomWheelRemainder -= zoomWheel
                                                        }
                                                    }
                                                }
                                                previousCentroid = centroid
                                                previousSpan = span
                                            } else {
                                                // Ignore the remaining finger after a two-finger gesture.
                                                previousCentroid = null
                                                previousSpan = null
                                            }
                                            event.changes.forEach { if (it.pressed) it.consume() }
                                            if (pressed.isEmpty()) {
                                                if (!multiTouchMoved) client.click("right")
                                                break
                                            }
                                            continue
                                        }

                                        val change = event.changes.firstOrNull { it.id == down.id } ?: break
                                        val dx = change.position.x - previous.x
                                        val dy = change.position.y - previous.y
                                        accumulatedX += dx
                                        accumulatedY += dy
                                        val slop = viewConfiguration.touchSlop
                                        if (!dragging && accumulatedX * accumulatedX + accumulatedY * accumulatedY > slop * slop) {
                                            dragging = true
                                            val firstX = accumulatedX
                                            val firstY = accumulatedY
                                            accumulatedX = 0f
                                            accumulatedY = 0f
                                            val heldMs = change.uptimeMillis - down.uptimeMillis
                                            if (heldMs >= viewConfiguration.longPressTimeoutMillis && !latestHolding) {
                                                client.mouseButton("left", true)
                                                gestureOwnsLeftButton = true
                                            }
                                            client.mouseMove(firstX, firstY)
                                        } else if (dragging) {
                                            val heldMs = change.uptimeMillis - down.uptimeMillis
                                            if (!gestureOwnsLeftButton && heldMs >= viewConfiguration.longPressTimeoutMillis && !latestHolding) {
                                                client.mouseButton("left", true)
                                                gestureOwnsLeftButton = true
                                            }
                                            if (dx != 0f || dy != 0f) client.mouseMove(dx, dy)
                                        }
                                        if (dragging) change.consume()
                                        previous = change.position
                                        if (!change.pressed) {
                                            if (!dragging) {
                                                val heldMs = change.uptimeMillis - down.uptimeMillis
                                                client.click(if (heldMs >= viewConfiguration.longPressTimeoutMillis) "right" else "left")
                                            }
                                            break
                                        }
                                    }
                                } finally {
                                    if (gestureOwnsLeftButton) client.mouseButton("left", false)
                                }
                            }
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text("LAPTOP TOUCHPAD", color = PrimaryText, fontSize = 13.sp, fontWeight = FontWeight.Bold, letterSpacing = 1.sp)
                        Text("1 finger move/tap · 2 fingers scroll · pinch to zoom · 2-finger tap right-click", color = MutedText, fontSize = 11.sp, textAlign = TextAlign.Center, modifier = Modifier.padding(top = 6.dp))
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
        Text("Hold then move to drag. Two-finger scroll, pinch-to-zoom, and two-finger right-click work on the pad.", color = MutedText, fontSize = 10.sp, lineHeight = 15.sp, modifier = Modifier.padding(horizontal = 3.dp))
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
    DisposableEffect(client) { onDispose { client.resetGamepad() } }
    val context = LocalContext.current
    val preferences = remember { context.getSharedPreferences("phone-controller", android.content.Context.MODE_PRIVATE) }
    val restoredPositions = remember {
        runCatching {
            val saved = JSONObject(preferences.getString("pad-layout", "{}") ?: "{}")
            buildMap {
                saved.keys().forEach { name ->
                    val item = saved.optJSONObject(name) ?: return@forEach
                    val x = item.optDouble("x", Double.NaN).toFloat()
                    val y = item.optDouble("y", Double.NaN).toFloat()
                    if (x.isFinite() && y.isFinite() && x in .04f.. .96f && y in .12f.. .88f) put(name, Offset(x, y))
                }
            }
        }.getOrDefault(emptyMap())
    }
    var positions by remember { mutableStateOf(PadDefaultPositions + restoredPositions) }
    val supportedMappings = remember { PadMappingChoices.toSet() }
    var mappings by remember {
        mutableStateOf(runCatching {
            val saved = JSONObject(preferences.getString("pad-mappings", "{}") ?: "{}")
            buildMap { saved.keys().forEach { name -> val target = saved.optString(name); if (name in setOf("A", "B", "X", "Y") && target in supportedMappings) put(name, target) } }
        }.getOrDefault(emptyMap()))
    }
    var editing by remember { mutableStateOf(false) }
    var scale by remember { mutableFloatStateOf(preferences.getFloat("pad-scale", 1f).coerceIn(.75f, 1.25f)) }
    val savePositions = {
        val data = encodeJsonObject {
            beginObject()
            positions.forEach { (name, point) ->
                name(name)
                beginObject()
                name("x").value(point.x.toDouble())
                name("y").value(point.y.toDouble())
                endObject()
            }
            endObject()
        }
        preferences.edit().putString("pad-layout", data).apply()
    }
    val saveMappings = {
        val data = encodeJsonObject {
            beginObject()
            mappings.forEach { (name, target) -> name(name).value(target) }
            endObject()
        }
        preferences.edit().putString("pad-mappings", data).apply()
    }
    val editor = PadLayoutEditor(
        positions = positions,
        editing = editing,
        scale = scale,
        move = { name, x, y ->
            val nextX = x.coerceIn(.04f, .96f)
            val nextY = y.coerceIn(.12f, .88f)
            val collidesWithButton = positions.any { (other, point) ->
                other != name && kotlin.math.sqrt(((nextX - point.x) * 1.55f).let { it * it } + (nextY - point.y) * (nextY - point.y)) < .18f
            }
            val collidesWithStick = listOf(Offset(.38f, .82f), Offset(.62f, .82f)).any { point ->
                kotlin.math.sqrt(((nextX - point.x) * 1.55f).let { it * it } + (nextY - point.y) * (nextY - point.y)) < .21f
            }
            if (!collidesWithButton && !collidesWithStick) positions = positions + (name to Offset(nextX, nextY))
        },
        save = savePositions
    )
    Column(verticalArrangement = Arrangement.spacedBy(13.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Button(onClick = { editing = !editing; if (!editing) savePositions() }, colors = ButtonDefaults.buttonColors(containerColor = if (editing) Mint else PanelRaised, contentColor = if (editing) Ink else PrimaryText)) {
                Text(if (editing) "Done editing" else "Edit layout", fontWeight = FontWeight.SemiBold)
            }
            TextButton(onClick = {
                positions = PadDefaultPositions; mappings = emptyMap(); scale = 1f
                preferences.edit().remove("pad-layout").remove("pad-mappings").putFloat("pad-scale", 1f).apply()
            }) { Text("Reset", color = MutedText) }
        }
        if (editing) {
            Surface(color = Panel, shape = RoundedCornerShape(14.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
                Column(Modifier.fillMaxWidth().padding(horizontal = 13.dp, vertical = 8.dp)) {
                    Text("Drag red controls to move them. Button size", color = MutedText, fontSize = 11.sp)
                    Slider(value = scale, onValueChange = { scale = it; preferences.edit().putFloat("pad-scale", it).apply() }, valueRange = .75f..1.25f, colors = SliderDefaults.colors(thumbColor = Mint, activeTrackColor = Mint))
                    Text("FACE BUTTON MAPPINGS", color = Mint, fontSize = 9.sp, fontWeight = FontWeight.Bold)
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(2.dp)) {
                        listOf("A", "B", "X", "Y").forEach { name ->
                            MappingSelector(name, mappings[name] ?: name, Modifier.weight(1f)) { target ->
                                mappings = mappings + (name to target)
                                saveMappings()
                            }
                        }
                    }
                }
            }
        }
        CompositionLocalProvider(LocalPadLayoutEditor provides editor) {
            BoxWithConstraints(
                Modifier.fillMaxWidth().aspectRatio(1.55f).clip(RoundedCornerShape(27.dp))
                    .background(Color(0xFF18141B)).border(1.dp, Color(0xFF48333A), RoundedCornerShape(27.dp))
            ) {
                val width = maxWidth
                val height = maxHeight
                PadTriggerButtonAt(width, height, .18f, .08f, "LT", client, left = true, layoutKey = "LT")
                PadTriggerButtonAt(width, height, .82f, .08f, "RT", client, left = false, layoutKey = "RT")
                PadButtonAt(width, height, .18f, .18f, 42.dp, "LB", "LB", client, pill = true)
                PadButtonAt(width, height, .82f, .18f, 42.dp, "RB", "RB", client, pill = true)
                PadButtonAt(width, height, .44f, .20f, 36.dp, "VIEW", "Back", client, pill = true)
                PadButtonAt(width, height, .56f, .20f, 36.dp, "MENU", "Start", client, pill = true)
                PadButtonAt(width, height, .50f, .38f, 33.dp, "PC", "Guide", client, pill = true)

                PadButtonAt(width, height, .20f, .32f, 37.dp, "▲", "Up", client)
                PadButtonAt(width, height, .105f, .47f, 37.dp, "◀", "Left", client)
                PadButtonAt(width, height, .295f, .47f, 37.dp, "▶", "Right", client)
                PadButtonAt(width, height, .20f, .62f, 37.dp, "▼", "Down", client)

                PadButtonAt(width, height, .80f, .32f, 41.dp, "Y", mappings["Y"] ?: "Y", client, layoutKey = "Y")
                PadButtonAt(width, height, .705f, .47f, 41.dp, "X", mappings["X"] ?: "X", client, layoutKey = "X")
                PadButtonAt(width, height, .895f, .47f, 41.dp, "B", mappings["B"] ?: "B", client, layoutKey = "B")
                PadButtonAt(width, height, .80f, .62f, 41.dp, "A", mappings["A"] ?: "A", client, layoutKey = "A")

                StickControl("L3", "left", client, Modifier.offset(width * .38f - 27.dp, height * .84f - 27.dp), 54.dp)
                StickControl("R3", "right", client, Modifier.offset(width * .62f - 27.dp, height * .84f - 27.dp), 54.dp)
                Text("D-PAD", Modifier.offset(width * .13f, height * .76f), color = Color(0xFFB6A7AD), fontSize = 7.sp, fontWeight = FontWeight.Bold, letterSpacing = .6.sp)
                Text("ABXY", Modifier.offset(width * .77f, height * .76f), color = Color(0xFFB6A7AD), fontSize = 7.sp, fontWeight = FontWeight.Bold, letterSpacing = .6.sp)
            }
        }

        Surface(color = Panel, shape = RoundedCornerShape(20.dp), border = androidx.compose.foundation.BorderStroke(1.dp, Outline)) {
            Column(Modifier.fillMaxWidth().padding(horizontal = 15.dp, vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    TriggerSlider("LT · LEFT TRIGGER", client, left = true, modifier = Modifier.weight(1f))
                    TriggerSlider("RT · RIGHT TRIGGER", client, left = false, modifier = Modifier.weight(1f))
                }
            }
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
private fun MappingSelector(label: String, value: String, modifier: Modifier = Modifier, onSelect: (String) -> Unit) {
    var expanded by remember(label) { mutableStateOf(false) }
    Column(modifier, horizontalAlignment = Alignment.CenterHorizontally) {
        Text(label, color = MutedText, fontSize = 8.sp, fontWeight = FontWeight.Bold)
        Box {
            TextButton(onClick = { expanded = true }, contentPadding = PaddingValues(horizontal = 4.dp, vertical = 0.dp)) {
                Text(value, color = PrimaryText, fontSize = 9.sp, maxLines = 1)
            }
            DropdownMenu(expanded = expanded, onDismissRequest = { expanded = false }) {
                PadMappingChoices.forEach { choice ->
                    DropdownMenuItem(text = { Text(choice) }, onClick = { onSelect(choice); expanded = false }, contentPadding = PaddingValues(horizontal = 12.dp, vertical = 2.dp))
                }
            }
        }
    }
}

@Composable
private fun PadTriggerButtonAt(width: androidx.compose.ui.unit.Dp, height: androidx.compose.ui.unit.Dp, x: Float, y: Float, label: String, client: PhoneControllerClient, left: Boolean, layoutKey: String) {
    val density = LocalDensity.current
    val editor = LocalPadLayoutEditor.current
    val position = editor.positions[layoutKey] ?: Offset(x, y)
    val buttonWidth = 70.dp
    val buttonHeight = 28.dp
    val widthPx = with(density) { width.toPx() }
    val heightPx = with(density) { height.toPx() }
    val buttonWidthPx = with(density) { buttonWidth.toPx() }
    val buttonHeightPx = with(density) { buttonHeight.toPx() }
    var pressed by remember(left) { mutableStateOf(false) }
    val shape = RoundedCornerShape(10.dp)

    Box(
        Modifier.offset(width * position.x - buttonWidth / 2, height * position.y - buttonHeight / 2)
            .size(width = buttonWidth, height = buttonHeight).clip(shape)
            .background(if (pressed) Color(0xFFFF746B) else Color(0xFF8F292E))
            .border(if (editor.editing) 2.dp else 1.dp, if (editor.editing) Color(0xFFFFD89D) else Color(0xFFE95A50), shape)
            .pointerInput(left, layoutKey, editor.editing, widthPx, heightPx) {
                if (editor.editing) {
                    var dragX = position.x
                    var dragY = position.y
                    val minX = buttonWidthPx / (2f * widthPx)
                    val maxX = 1f - minX
                    val minY = buttonHeightPx / (2f * heightPx)
                    val maxY = 1f - minY
                    detectDragGestures(onDragEnd = editor.save, onDragCancel = editor.save) { change, drag ->
                        change.consume()
                        dragX = (dragX + drag.x / widthPx).coerceIn(minX, maxX)
                        dragY = (dragY + drag.y / heightPx).coerceIn(minY, maxY)
                        editor.move(layoutKey, dragX, dragY)
                    }
                } else {
                    detectTapGestures(onPress = {
                        pressed = true
                        try {
                            client.padTriggerButton(left, true)
                            tryAwaitRelease()
                        } finally {
                            client.padTriggerButton(left, false)
                            pressed = false
                        }
                    })
                }
            },
        contentAlignment = Alignment.Center
    ) {
        Text(label, color = Color.White, fontSize = 10.sp, fontWeight = FontWeight.Black, letterSpacing = .5.sp)
    }
}

@Composable
private fun PadButtonAt(width: androidx.compose.ui.unit.Dp, height: androidx.compose.ui.unit.Dp, x: Float, y: Float, size: androidx.compose.ui.unit.Dp, label: String, button: String, client: PhoneControllerClient, pill: Boolean = false, layoutKey: String = button) {
    val haptics = LocalHapticFeedback.current
    val density = LocalDensity.current
    val editor = LocalPadLayoutEditor.current
    val position = editor.positions[layoutKey] ?: Offset(x, y)
    val actualSize = size * editor.scale
    val widthPx = with(density) { width.toPx() }
    val heightPx = with(density) { height.toPx() }
    val actualSizePx = with(density) { actualSize.toPx() }
    var pressed by remember(button) { mutableStateOf(false) }
    val shape = if (pill) RoundedCornerShape(14.dp) else CircleShape
    Box(
        Modifier.offset(width * position.x - actualSize / 2, height * position.y - actualSize / 2).size(actualSize).clip(shape)
            .background(if (pressed) Color(0xFFFF746B) else Color(0xFFB72F32))
            .border(if (editor.editing) 2.dp else 1.5.dp, if (editor.editing) Color(0xFFFFD89D) else if (pressed) Color(0xFFFFC1B9) else Color(0xFFE95A50), shape)
        .pointerInput(button, layoutKey, editor.editing, widthPx, heightPx) {
                if (editor.editing) {
                    var dragX = position.x
                    var dragY = position.y
                    val minX = actualSizePx / (2f * widthPx)
                    val maxX = 1f - minX
                    val minY = actualSizePx / (2f * heightPx)
                    val maxY = 1f - minY
                    detectDragGestures(
                        onDragEnd = editor.save,
                        onDragCancel = editor.save
                    ) { change, drag ->
                        change.consume()
                        dragX = (dragX + drag.x / widthPx).coerceIn(minX, maxX)
                        dragY = (dragY + drag.y / heightPx).coerceIn(minY, maxY)
                        editor.move(layoutKey, dragX, dragY)
                    }
                } else {
                    detectTapGestures(onPress = {
                        pressed = true
                        haptics.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                        client.padButton(button, true)
                        try { tryAwaitRelease() } finally {
                            pressed = false
                            client.padButton(button, false)
                        }
                    })
                }
            },
        contentAlignment = Alignment.Center
    ) {
        Text(label, color = Color.White, fontSize = if (label.length > 3) 7.sp else 12.sp, fontWeight = FontWeight.Black, letterSpacing = .3.sp)
    }
}

@Composable
private fun StickControl(label: String, side: String, client: PhoneControllerClient, modifier: Modifier = Modifier, diameter: androidx.compose.ui.unit.Dp = 132.dp) {
    var axis by remember(side) { mutableStateOf(Offset.Zero) }
    Column(modifier, horizontalAlignment = Alignment.CenterHorizontally) {
        Box(
            Modifier.size(diameter).clip(CircleShape).background(Color(0xFF29242B))
                .border(1.dp, Color(0xFF514149), CircleShape)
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
                drawCircle(Color(0xFF3A3239), size.minDimension * .40f, center)
                drawCircle(Color(0xFF6B5055), size.minDimension * .40f, center, style = androidx.compose.ui.graphics.drawscope.Stroke(2.dp.toPx()))
                val knob = Offset(center.x + axis.x * size.width * .28f, center.y - axis.y * size.height * .28f)
                drawCircle(Color(0xFFBD3435), size.minDimension * .34f, knob)
                drawCircle(Color(0xFFF16C62), size.minDimension * .25f, knob)
                drawCircle(Color(0xFF8B2429), size.minDimension * .18f, knob)
            }
        }
        Text(label, color = Color(0xFFB6A7AD), fontSize = 7.sp, fontWeight = FontWeight.Bold, letterSpacing = .5.sp, modifier = Modifier.padding(top = 2.dp))
    }
}

@Composable
private fun TriggerSlider(label: String, client: PhoneControllerClient, left: Boolean, modifier: Modifier = Modifier) {
    var value by remember { mutableFloatStateOf(0f) }
    Column(modifier) {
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
