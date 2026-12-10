using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

var port = 8765;
var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
var codeTime = DateTimeOffset.UtcNow;
var gate = new SemaphoreSlim(1, 1);
var app = WebApplication.CreateBuilder(args).Build();
app.UseWebSockets();

var webRoot = Environment.GetEnvironmentVariable("PHONECONTROLLER_WEBROOT")
              ?? Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..", "web", "dist"));
if (Directory.Exists(webRoot)) {
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(webRoot) });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(webRoot) });
}

app.MapGet("/health", () => Results.Json(new { app = "PhoneController", protocolVersion = 1 }));
app.Map("/ws", async context => {
    if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
    if (!await gate.WaitAsync(0)) { context.Response.StatusCode = 409; return; }
    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var paired = false;
    try {
        var first = await ReceiveJson(socket, context.RequestAborted);
        if (first is null || first.RootElement.GetProperty("type").GetString() != "pair") {
            await Send(socket, new { type = "error", message = "Pairing message required" }, context.RequestAborted); return;
        }
        var submitted = first.RootElement.GetProperty("code").GetString() ?? "";
        if (DateTimeOffset.UtcNow - codeTime > TimeSpan.FromMinutes(5) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(submitted), Encoding.UTF8.GetBytes(code))) {
            await Send(socket, new { type = "error", message = "Pairing code invalid or expired" }, context.RequestAborted); return;
        }
        var peer = context.Connection.RemoteIpAddress?.ToString() ?? "unknown device";
        Console.Write($"Approve {peer} to control this computer? [y/N] ");
        var approval = await Task.Run(Console.ReadLine, context.RequestAborted);
        if (!string.Equals(approval?.Trim(), "y", StringComparison.OrdinalIgnoreCase)) {
            await Send(socket, new { type = "error", message = "Connection declined on desktop" }, context.RequestAborted); return;
        }
        paired = true;
        await Send(socket, new { type = "paired", desktop = GetLocalIp(), gamepad = InputRouter.GamepadAvailable }, context.RequestAborted);
        Console.WriteLine($"Connected: {peer}. Close the app to stop.");
        while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested) {
            var message = await ReceiveJson(socket, context.RequestAborted);
            if (message is null) break;
            InputRouter.Dispatch(message.RootElement);
        }
    } catch (OperationCanceledException) { }
      catch (WebSocketException ex) { Console.WriteLine($"Phone disconnected: {ex.Message}"); }
      catch (Exception ex) { Console.WriteLine($"Control message error: {ex.Message}"); }
    finally {
        try { if (paired) InputRouter.ReleaseAll(); }
        catch (Exception ex) { Console.WriteLine($"Input cleanup error: {ex.Message}"); }
        finally { gate.Release(); }
        if (paired) Console.WriteLine("Disconnected. Restart the host to pair again.");
    }
});

app.Urls.Add($"http://0.0.0.0:{port}");
Console.WriteLine("PhoneController desktop host");
Console.WriteLine($"Address: http://{GetLocalIp()}:{port}");
Console.WriteLine($"Pairing code: {code} (expires in 5 minutes)");
Console.WriteLine("Use a private Wi-Fi network. Press Ctrl+C to quit.");
await app.RunAsync();

static string GetLocalIp() {
    foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
        if (nic.OperationalStatus != OperationalStatus.Up) continue;
        foreach (var address in nic.GetIPProperties().UnicastAddresses) {
            if (address.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address.Address)) return address.Address.ToString();
        }
    }
    return "127.0.0.1";
}

static async Task<JsonDocument?> ReceiveJson(WebSocket socket, CancellationToken cancellationToken) {
    var buffer = new byte[4096];
    using var stream = new MemoryStream();
    WebSocketReceiveResult result;
    do {
        result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
        if (result.MessageType == WebSocketMessageType.Close) return null;
        if (result.MessageType != WebSocketMessageType.Text || stream.Length + result.Count > 65536) return null;
        stream.Write(buffer, 0, result.Count);
    } while (!result.EndOfMessage);
    return JsonDocument.Parse(stream.ToArray());
}

static Task Send(WebSocket socket, object value, CancellationToken cancellationToken) {
    var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value));
    return socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken);
}
