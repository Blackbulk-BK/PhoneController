package com.phonecontroller.app

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.ui.graphics.Color
import androidx.lifecycle.ViewModelProvider

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.statusBarColor = android.graphics.Color.rgb(11, 17, 25)
        window.navigationBarColor = android.graphics.Color.rgb(11, 17, 25)
        val scheme = darkColorScheme(
            primary = Color(0xFF91E8C5),
            onPrimary = Color(0xFF0B1119),
            secondary = Color(0xFF91E8C5),
            onSecondary = Color(0xFF0B1119),
            background = Color(0xFF0B1119),
            onBackground = Color(0xFFF1F6F8),
            surface = Color(0xFF151F2C),
            onSurface = Color(0xFFF1F6F8),
            error = Color(0xFFFFA99F)
        )
        val controller = ViewModelProvider(this)[ControllerViewModel::class.java]
        setContent { MaterialTheme(colorScheme = scheme) { ControllerScreen(controller.client, controller.connection) } }
    }
}
