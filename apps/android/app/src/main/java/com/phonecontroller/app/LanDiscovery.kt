package com.phonecontroller.app

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.net.wifi.WifiManager
import android.os.Handler
import android.os.Looper
import java.util.ArrayDeque

data class DiscoveredPc(val name: String, val address: String, val port: Int, val tlsFingerprint: String) {
    val id: String get() = "$address:$port"
}

data class DiscoveryState(
    val scanning: Boolean = false,
    val message: String = "Scan for a Phone Controller PC on this Wi-Fi",
    val devices: List<DiscoveredPc> = emptyList()
)

class LanDiscovery(context: Context, private val onUpdate: (DiscoveryState) -> Unit) {
    companion object {
        private const val SERVICE_TYPE = "_phonecontroller._tcp"
        private const val SCAN_DURATION_MS = 8_000L
    }

    private val manager = context.applicationContext.getSystemService(Context.NSD_SERVICE) as NsdManager
    private val multicastLock = (context.applicationContext.getSystemService(Context.WIFI_SERVICE) as WifiManager)
        .createMulticastLock("PhoneController.NSD").apply { setReferenceCounted(false) }
    private val main = Handler(Looper.getMainLooper())
    private val devices = linkedMapOf<String, DiscoveredPc>()
    private val pending = ArrayDeque<NsdServiceInfo>()
    private val scheduled = mutableSetOf<String>()
    private var discoveryListener: NsdManager.DiscoveryListener? = null
    private var isScanning = false
    private var isResolving = false
    private var generation = 0
    private var isClosed = false

    fun scan() {
        if (isClosed) return
        stopDiscovery(update = false)
        generation += 1
        val scanId = generation
        devices.clear()
        pending.clear()
        scheduled.clear()
        isResolving = false
        isScanning = true
        try { if (!multicastLock.isHeld) multicastLock.acquire() } catch (_: SecurityException) { }
        publish("Looking for Phone Controller PCs on this Wi-Fi…")

        val listener = object : NsdManager.DiscoveryListener {
            override fun onDiscoveryStarted(serviceType: String) {
                main.post { if (scanId == generation) publish("Scanning nearby devices…") }
            }

            override fun onServiceFound(serviceInfo: NsdServiceInfo) {
                main.post {
                    if (scanId != generation || !isScanning) return@post
                    val type = serviceInfo.serviceType?.trimEnd('.')
                    if (type.equals(SERVICE_TYPE, ignoreCase = true)) enqueueResolve(serviceInfo, scanId)
                }
            }

            override fun onServiceLost(serviceInfo: NsdServiceInfo) {
                main.post {
                    if (scanId != generation) return@post
                    val name = serviceInfo.serviceName ?: return@post
                    val key = devices.entries.firstOrNull { it.value.name == name }?.key
                    if (key != null) devices.remove(key)
                    publish(if (devices.isEmpty()) "PC is no longer visible" else "Found ${devices.size} PC${if (devices.size == 1) "" else "s"}")
                }
            }

            override fun onDiscoveryStopped(serviceType: String) = Unit

            override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {
                main.post {
                    if (scanId != generation) return@post
                    isScanning = false
                    releaseMulticastLock()
                    discoveryListener = null
                    publish("Scan could not start. Check Wi-Fi, or enter the PC IP manually.")
                }
            }

            override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) {
                main.post {
                    if (scanId == generation) publish("Scan stopped. You can still connect to a found PC.")
                }
            }
        }

        discoveryListener = listener
        try {
            manager.discoverServices("$SERVICE_TYPE.", NsdManager.PROTOCOL_DNS_SD, listener)
            main.postDelayed({
                if (scanId == generation && isScanning) {
                    stopDiscovery(update = false)
                    isScanning = false
                    releaseMulticastLock()
                    val status = if (devices.isEmpty()) "No PC found. Check Wi-Fi or enter its IP manually."
                    else "Found ${devices.size} PC${if (devices.size == 1) "" else "s"} · select one to connect"
                    publish(status)
                }
            }, SCAN_DURATION_MS)
        } catch (ex: SecurityException) {
            isScanning = false
            discoveryListener = null
            releaseMulticastLock()
            publish("Local network scan was blocked. Check Wi-Fi permissions or enter the PC IP.")
        } catch (ex: IllegalArgumentException) {
            isScanning = false
            discoveryListener = null
            releaseMulticastLock()
            publish("Phone network scan could not start. Try again or enter the PC IP.")
        }
    }

    private fun enqueueResolve(service: NsdServiceInfo, scanId: Int) {
        val name = service.serviceName ?: return
        if (!scheduled.add(name)) return
        pending.addLast(service)
        resolveNext(scanId)
    }

    private fun resolveNext(scanId: Int) {
        if (isResolving || pending.isEmpty() || isClosed || scanId != generation) return
        isResolving = true
        val service = pending.removeFirst()
        try {
            manager.resolveService(service, object : NsdManager.ResolveListener {
                override fun onResolveFailed(serviceInfo: NsdServiceInfo, errorCode: Int) {
                    main.post {
                        if (scanId != generation) return@post
                        isResolving = false
                        resolveNext(scanId)
                    }
                }

                override fun onServiceResolved(serviceInfo: NsdServiceInfo) {
                    main.post {
                        if (scanId != generation) return@post
                        val address = serviceInfo.host?.hostAddress?.substringBefore('%')
                        val port = serviceInfo.port
                        if (!address.isNullOrBlank() && port in 1..65535) {
                            val fingerprint = serviceInfo.attributes?.get("fp")?.toString(Charsets.UTF_8)?.uppercase().orEmpty()
                            val pc = DiscoveredPc(
                                serviceInfo.serviceName?.ifBlank { "Phone Controller PC" } ?: "Phone Controller PC",
                                address,
                                port,
                                fingerprint
                            )
                            devices[pc.id] = pc
                            publish("Found ${devices.size} PC${if (devices.size == 1) "" else "s"} · select one to connect")
                        }
                        isResolving = false
                        resolveNext(scanId)
                    }
                }
            })
        } catch (ex: IllegalArgumentException) {
            isResolving = false
            resolveNext(scanId)
        } catch (ex: SecurityException) {
            isResolving = false
            resolveNext(scanId)
        }
    }

    fun stop() {
        if (isClosed) return
        generation += 1
        stopDiscovery(update = false)
        isScanning = false
        pending.clear()
        isResolving = false
        publish(if (devices.isEmpty()) "Scan stopped" else "Select a PC to connect")
    }

    private fun stopDiscovery(update: Boolean) {
        val listener = discoveryListener
        discoveryListener = null
        if (listener != null) {
            try { manager.stopServiceDiscovery(listener) } catch (_: IllegalArgumentException) { }
            catch (_: SecurityException) { }
        }
        releaseMulticastLock()
        if (update) publish(if (devices.isEmpty()) "Scan stopped" else "Select a PC to connect")
    }

    private fun releaseMulticastLock() {
        try { if (multicastLock.isHeld) multicastLock.release() } catch (_: RuntimeException) { }
    }

    private fun publish(message: String) {
        if (Looper.myLooper() == Looper.getMainLooper()) onUpdate(DiscoveryState(isScanning, message, devices.values.toList()))
        else main.post { if (!isClosed) onUpdate(DiscoveryState(isScanning, message, devices.values.toList())) }
    }

    fun close() {
        if (isClosed) return
        generation += 1
        stopDiscovery(update = false)
        isScanning = false
        isClosed = true
        pending.clear()
    }
}
