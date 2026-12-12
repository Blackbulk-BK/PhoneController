using Makaretu.Dns;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.FileProviders;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace PhoneController.Desktop;

internal sealed record HostSnapshot(
    bool IsRunning,
    string PairingCode,
    bool IsConnected,
    string? ConnectedDevice,
    bool DiscoveryAvailable,
    string DiscoveryMessage,
    IReadOnlyList<string> LocalAddresses,
    string GamepadMessage,
    string ActivityMessage,
    string TlsFingerprint);

internal sealed record PairingRequest(string RemoteAddress, string DeviceName, string DeviceModel);

internal sealed class ControllerHost : IAsyncDisposable
{
    internal const int Port = 8765;
    internal const string ServiceType = "_phonecontroller._tcp";

    private readonly SemaphoreSlim _sessionGate = new(1, 1);
    private readonly object _stateLock = new();
    private readonly X509Certificate2 _tlsCertificate = CreateTlsCertificate();
    private readonly Dictionary<string, (DateTimeOffset Started, int Count, DateTimeOffset? BlockedUntil)> _pinAttempts = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _tlsFingerprint;
    private WebApplication? _app;
    private ServiceDiscovery? _serviceDiscovery;
    private ServiceProfile? _serviceProfile;
    private WebSocket? _activeSocket;
    private string _pairingCode = NewPairingCode();
    private DateTimeOffset _pairingExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
    private string? _connectedDevice;
    private bool _isRunning;
    private bool _isConnected;
    private bool _discoveryAvailable;
    private string _discoveryMessage = "Searching for local network";
    private string _activityMessage = "Waiting for a phone to connect";

    internal Func<PairingRequest, Task<bool>>? ApprovalRequested { get; set; }
    internal event Action<HostSnapshot>? StateChanged;

    internal ControllerHost() => _tlsFingerprint = Convert.ToHexString(SHA256.HashData(_tlsCertificate.RawData));

    internal HostSnapshot Snapshot => CreateSnapshot();

    internal void RefreshPairingCode()
    {
        Volatile.Write(ref _pairingCode, NewPairingCode());
        lock (_stateLock)
        {
            _pairingExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
            _pinAttempts.Clear();
        }
        SetActivity("A new pairing PIN is ready");
        NotifyChanged();
    }

    internal Task DisconnectConnectedDeviceAsync()
    {
        WebSocket? socket;
        lock (_stateLock)
        {
            socket = _activeSocket;
            if (socket is null) return Task.CompletedTask;
            _activityMessage = "Disconnecting the approved phone";
        }
        try { socket.Abort(); } catch { }
        NotifyChanged();
        return Task.CompletedTask;
    }

    internal async Task StartAsync()
    {
        if (_app is not null) return;

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Logging.AddProvider(new HostFileLoggerProvider());
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Any, Port, listen => listen.UseHttps(_tlsCertificate)));

        var app = builder.Build();
        app.UseWebSockets();

        var webRoot = ResolveWebRoot();
        if (webRoot is not null)
        {
            var provider = new PhysicalFileProvider(webRoot);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = provider });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = provider });
        }

        app.MapGet("/health", () => Results.Json(new { app = "PhoneController", protocolVersion = 2 }));
        app.Map("/ws", HandleSocketAsync);

        try
        {
            await app.StartAsync();
            InputRouter.InitializeGamepad();
            _app = app;
            lock (_stateLock)
            {
                _isRunning = true;
                _activityMessage = webRoot is null
                    ? "Host ready. The web interface was not built."
                    : "Host ready. Open Phone Controller on your phone to scan.";
            }
            StartServiceAdvertisement();
            NotifyChanged();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    private async Task HandleSocketAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!await _sessionGate.WaitAsync(0, context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            return;
        }

        var paired = false;
        try
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            using var first = await ReceiveJsonAsync(socket, context.RequestAborted);
            if (first is null || !first.RootElement.TryGetProperty("type", out var firstType) || firstType.GetString() != "pair")
            {
                await RejectAsync(socket, "Send a pairing request to continue", context.RequestAborted);
                return;
            }

            var peer = context.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "Nearby device";
            if (IsPinAddressBlocked(peer))
            {
                await RejectAsync(socket, "Too many incorrect PIN attempts. Wait five minutes before trying again.", context.RequestAborted);
                return;
            }

            var submitted = first.RootElement.TryGetProperty("code", out var codeElement)
                ? codeElement.GetString() ?? string.Empty
                : string.Empty;
            var expectedBytes = Encoding.UTF8.GetBytes(Volatile.Read(ref _pairingCode));
            var suppliedBytes = Encoding.UTF8.GetBytes(submitted);
            if (IsPairingCodeExpired())
            {
                SetActivity("The pairing PIN expired. Generate a fresh PIN to continue.");
                NotifyChanged();
                await RejectAsync(socket, "That PIN expired. Ask the desktop for a fresh PIN.", context.RequestAborted);
                return;
            }
            if (suppliedBytes.Length != expectedBytes.Length || !CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes))
            {
                RegisterBadPin(peer);
                SetActivity("A phone entered an incorrect PIN");
                NotifyChanged();
                await RejectAsync(socket, "That PIN is incorrect. Check the desktop and try again.", context.RequestAborted);
                return;
            }

            var deviceName = CleanDeviceLabel(first.RootElement, "deviceName", "Android phone");
            var deviceModel = CleanDeviceLabel(first.RootElement, "deviceModel", "Android device");
            SetActivity($"Pairing request from {deviceName} ({peer})");
            NotifyChanged();

            var approval = ApprovalRequested;
            var pairingRequest = new PairingRequest(peer, deviceName, deviceModel);
            var approved = approval is not null && await approval(pairingRequest).WaitAsync(TimeSpan.FromSeconds(45), context.RequestAborted);
            if (!approved)
            {
                SetActivity("Pairing request declined. You can try again.");
                NotifyChanged();
                await RejectAsync(socket, "Connection was declined on the desktop", context.RequestAborted);
                return;
            }

            paired = true;
            lock (_stateLock)
            {
                _isConnected = true;
                _connectedDevice = $"{deviceName} ({deviceModel})";
                _activeSocket = socket;
                _activityMessage = $"Connected to {deviceName}";
            }
            RefreshPairingCode();
            SetActivity($"Connected to {deviceName}");
            NotifyChanged();

            await SendAsync(socket, new
            {
                type = "paired",
                desktop = GetPrimaryAddress(),
                gamepad = InputRouter.GamepadAvailable,
                protocolVersion = 2
            }, context.RequestAborted);

            while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
            {
                using var document = await ReceiveJsonAsync(socket, context.RequestAborted);
                if (document is null) break;

                try
                {
                    InputRouter.Dispatch(document.RootElement);
                }
                catch (Exception ex)
                {
                    CrashLog.Write(ex);
                    // Runtime input faults must not masquerade as pairing failures.
                    // Older Android clients close the session on a generic "error".
                    await SendAsync(socket, new { type = "inputError", message = "An input could not be sent; pairing remains active." }, context.RequestAborted);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException)
        {
            SetActivity("The phone disconnected. Ready to pair again.");
        }
        catch (JsonException)
        {
            SetActivity("A malformed message was ignored. Ready to pair again.");
        }
        catch (Exception ex)
        {
            SetActivity($"Connection ended safely: {ex.Message}");
        }
        finally
        {
            if (paired)
            {
                try { InputRouter.ReleaseAll(); } catch { }
                lock (_stateLock)
                {
                    _isConnected = false;
                    _connectedDevice = null;
                    _activeSocket = null;
                    _activityMessage = "Phone disconnected. Ready to pair again.";
                }
                NotifyChanged();
            }
            _sessionGate.Release();
        }
    }

    private static async Task<JsonDocument?> ReceiveJsonAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var stream = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            if (result.MessageType != WebSocketMessageType.Text || stream.Length + result.Count > 64 * 1024)
                throw new JsonException("Unsupported or oversized message");
            stream.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        return JsonDocument.Parse(stream.ToArray());
    }

    private static async Task SendAsync(WebSocket socket, object value, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value));
        await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken);
    }

    private static async Task RejectAsync(WebSocket socket, string message, CancellationToken cancellationToken)
    {
        try
        {
            await SendAsync(socket, new { type = "error", message }, cancellationToken);
            if (socket.State == WebSocketState.Open)
                await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "Pairing was not accepted", cancellationToken);
        }
        catch (Exception) { }
    }

    private void StartServiceAdvertisement()
    {
        try
        {
            var discovery = new ServiceDiscovery();
            var profile = new ServiceProfile($"Phone Controller {Environment.MachineName}", ServiceType, Port);
            profile.AddProperty("fp", _tlsFingerprint);
            discovery.Advertise(profile);
            _serviceDiscovery = discovery;
            _serviceProfile = profile;
            lock (_stateLock)
            {
                _discoveryAvailable = true;
                _discoveryMessage = "Visible to phones on this local network";
            }
            _ = Task.Run(() =>
            {
                try { discovery.Announce(profile); }
                catch (Exception) { }
            });
        }
        catch (Exception)
        {
            lock (_stateLock)
            {
                _discoveryAvailable = false;
                _discoveryMessage = "Automatic scan is unavailable. Enter this PC's Wi-Fi IP in the phone app.";
            }
        }
    }

    private static string? ResolveWebRoot()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "wwwroot"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "web", "dist")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "web", "dist")),
            Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..", "web", "dist"))
        };
        return candidates.FirstOrDefault(path => File.Exists(Path.Combine(path, "index.html")));
    }

    private static string NewPairingCode() => RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

    private static X509Certificate2 CreateTlsCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Phone Controller", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        var usages = new OidCollection { new("1.3.6.1.5.5.7.3.1") };
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(usages, critical: false));
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(2));
        var pfx = generated.Export(X509ContentType.Pfx);
        try
        {
            // Re-import as an independent ephemeral key so disposing the temporary RSA
            // instance cannot invalidate the private key Kestrel uses for TLS handshakes.
            // Windows Schannel cannot serve TLS with ephemeral private keys. UserKeySet
            // creates a short-lived profile key container that X509Certificate2 removes
            // when the certificate is disposed at application shutdown.
            return new X509Certificate2(pfx, (string?)null, X509KeyStorageFlags.UserKeySet);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }
    }

    private static string CleanDeviceLabel(JsonElement root, string property, string fallback)
    {
        if (!root.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String) return fallback;
        var label = string.Concat((value.GetString() ?? string.Empty).Where(character => !char.IsControl(character))).Trim();
        return label.Length == 0 ? fallback : label[..Math.Min(label.Length, 72)];
    }

    private bool IsPinAddressBlocked(string address)
    {
        lock (_stateLock)
        {
            if (!_pinAttempts.TryGetValue(address, out var attempt)) return false;
            if (attempt.BlockedUntil is { } blocked && blocked > DateTimeOffset.UtcNow) return true;
            if (attempt.BlockedUntil is not null) _pinAttempts.Remove(address);
            return false;
        }
    }

    private bool IsPairingCodeExpired()
    {
        lock (_stateLock) return DateTimeOffset.UtcNow >= _pairingExpiresAt;
    }

    private void RegisterBadPin(string address)
    {
        lock (_stateLock)
        {
            var now = DateTimeOffset.UtcNow;
            if (!_pinAttempts.TryGetValue(address, out var attempt) || now - attempt.Started > TimeSpan.FromMinutes(5))
                attempt = (now, 0, null);
            var count = attempt.Count + 1;
            _pinAttempts[address] = (attempt.Started, count, count >= 5 ? now.AddMinutes(5) : null);
        }
    }

    private static IReadOnlyList<string> GetLocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
                .Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address.Address))
                .Select(address => address.Address.ToString())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch { return Array.Empty<string>(); }
    }

    private static string GetPrimaryAddress() => GetLocalAddresses().FirstOrDefault() ?? "PC";

    private void SetActivity(string message)
    {
        lock (_stateLock) _activityMessage = message;
    }

    private HostSnapshot CreateSnapshot()
    {
        lock (_stateLock)
        {
            return new HostSnapshot(
                _isRunning,
                Volatile.Read(ref _pairingCode),
                _isConnected,
                _connectedDevice,
                _discoveryAvailable,
                _discoveryMessage,
                GetLocalAddresses(),
                InputRouter.GamepadStatus,
                _activityMessage,
                _tlsFingerprint);
        }
    }

    private void NotifyChanged() => StateChanged?.Invoke(CreateSnapshot());

    public async ValueTask DisposeAsync()
    {
        lock (_stateLock)
        {
            _isRunning = false;
            _isConnected = false;
            _connectedDevice = null;
            _activeSocket = null;
        }

        try { InputRouter.ReleaseAll(); } catch { }
        if (_serviceDiscovery is not null)
        {
            try { if (_serviceProfile is not null) _serviceDiscovery.Unadvertise(_serviceProfile); } catch { }
            _serviceDiscovery.Dispose();
            _serviceDiscovery = null;
        }
        if (_app is not null)
        {
            using var shutdownTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await _app.StopAsync(shutdownTimeout.Token); } catch { }
            await _app.DisposeAsync();
            _app = null;
        }
        _tlsCertificate.Dispose();
    }
}

internal sealed class HostFileLoggerProvider : ILoggerProvider
{
    private static readonly object Sync = new();
    private static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneController", "logs", "host.log");

    public ILogger CreateLogger(string categoryName) => new HostFileLogger(categoryName);
    public void Dispose() { }

    private sealed class HostFileLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                var message = $"{DateTimeOffset.Now:O} [{logLevel}] {category}: {formatter(state, exception)}{Environment.NewLine}{exception}{Environment.NewLine}";
                lock (Sync) File.AppendAllText(LogPath, message);
            }
            catch { }
        }
    }
}
