package com.phonecontroller.app

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.ViewModel

/** Keeps the paired WebSocket alive while Android recreates the Activity on rotation. */
class ControllerViewModel : ViewModel() {
    private var currentConnection by mutableStateOf(ConnectionState())
    val connection: ConnectionState get() = currentConnection

    val client = PhoneControllerClient { currentConnection = it }

    override fun onCleared() {
        client.close()
    }
}
