using Makaretu.Dns;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.FileProviders;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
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
    string ActivityMessage);

internal sealed class ControllerHost : IAsyncDisposable
{
    internal const int Port = 8765;
    internal const string ServiceType = "_phonecontroller._tcp";

    private readonly SemaphoreSlim _sessionGate = new(1, 1);
    private readonly object _stateLock = new();
    private WebApplication? _app;
    private ServiceDiscovery? _serviceDiscovery;
    private ServiceProfile? _serviceProfile;
    private string _pairingCode = NewPairingCode();
    private string? _connectedDevice;
    private bool _isRunning;
    private bool _isConnected;
    private bool _discoveryAvailable;
    private string _discoveryMessage = "Searching for local network";
    private string _activityMessage = "Waiting for a phone to connect";

    internal Func<string, Task<bool>>? ApprovalRequested { get; set; }
    internal event Action<HostSnapshot>? StateChanged;

    internal HostSnapshot Snapshot => CreateSnapshot();

    internal void RefreshPairingCode()
    {
        Volatile.Write(ref _pairingCode, NewPairingCode());
        SetActivity("A new pairing PIN is ready");
        NotifyChanged();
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
        builder.WebHost.UseUrls($"http://0.0.0.0:{Port}");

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

            var submitted = first.RootElement.TryGetProperty("code", out var codeElement)
                ? codeElement.GetString() ?? string.Empty
                : string.Empty;
            var expectedBytes = Encoding.UTF8.GetBytes(Volatile.Read(ref _pairingCode));
            var suppliedBytes = Encoding.UTF8.GetBytes(submitted);
            if (suppliedBytes.Length != expectedBytes.Length || !CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes))
            {
                SetActivity("A phone entered an incorrect PIN");
                NotifyChanged();
                await RejectAsync(socket, "That PIN is incorrect. Check the desktop and try again.", context.RequestAborted);
                return;
            }

            var peer = context.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "Nearby device";
            SetActivity($"Pairing request from {peer}");
            NotifyChanged();

            var approval = ApprovalRequested;
            var approved = approval is not null && await approval(peer).WaitAsync(TimeSpan.FromSeconds(45), context.RequestAborted);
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
                _connectedDevice = peer;
                _activityMessage = $"Connected to {peer}";
            }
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
                catch (Exception)
                {
                    await SendAsync(socket, new { type = "error", message = "That control message could not be used" }, context.RequestAborted);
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
                _activityMessage);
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
    }
}
