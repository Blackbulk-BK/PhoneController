using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace PhoneController.Desktop;

internal sealed record MirrorDevice(string Serial, string Model, string Product, string State)
{
    // ADB uses both host:port serials and DNS-SD aliases such as
    // adb-<serial>-<key>._adb-tls-connect._tcp for wireless devices.
    public string LinkType => Serial.Contains(':') || Serial.StartsWith("adb-", StringComparison.OrdinalIgnoreCase) ? "Wi-Fi" : "USB";
    public override string ToString() => $"{Model} · {LinkType} · {State} · {Serial}";
}

internal sealed record AdbService(string Name, string Endpoint, string Kind)
{
    public override string ToString() => $"{Kind} · {Name} · {Endpoint}";
}

internal sealed record MirrorScanResult(string Message, IReadOnlyList<MirrorDevice> Devices, IReadOnlyList<AdbService> Services);

internal sealed class ScreenMirrorService : IDisposable
{
    private Process? _scrcpy;
    private string? _adbPath;
    private string? _scrcpyPath;

    internal Process? ActiveProcess
    {
        get
        {
            if (_scrcpy is { HasExited: false }) return _scrcpy;
            _scrcpy?.Dispose();
            _scrcpy = null;
            return null;
        }
    }

    internal async Task<MirrorScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        _adbPath = FindTool("adb.exe", new[] { "platform-tools\\adb.exe", "tools\\platform-tools\\adb.exe", "adb.exe" });
        _scrcpyPath = FindTool("scrcpy.exe", new[] { "scrcpy\\scrcpy.exe", "tools\\scrcpy\\scrcpy.exe", "scrcpy.exe" });
        if (_adbPath is null)
            return new MirrorScanResult("Android Platform Tools (adb) were not found. Install them, connect by USB, and refresh.", Array.Empty<MirrorDevice>(), Array.Empty<AdbService>());

        var adbPath = _adbPath;
        var deviceResult = await RunAsync(adbPath, ["devices", "-l"], TimeSpan.FromSeconds(10), cancellationToken);
        var devices = ParseDevices(deviceResult.Output);
        if (deviceResult.ExitCode == 0)
        {
            devices = (await Task.WhenAll(devices.Select(async device =>
            {
                try
                {
                    var model = device.Model;
                    if (model.Equals("Android device", StringComparison.OrdinalIgnoreCase))
                    {
                        var properties = await RunAsync(adbPath, ["-s", device.Serial, "shell", "getprop", "ro.product.model"], TimeSpan.FromSeconds(4), cancellationToken);
                        model = properties.Output.Trim().Replace('_', ' ');
                    }

                    // `adb devices -l` often exposes a hardware code (for example,
                    // 22120RN86G) instead of the retail model name. Prefer Android's
                    // market name while retaining the code for exact identification.
                    var market = await RunAsync(adbPath, ["-s", device.Serial, "shell", "getprop", "ro.product.marketname"], TimeSpan.FromSeconds(4), cancellationToken);
                    var friendlyName = market.Output.Trim().Replace('_', ' ');
                    if (friendlyName.Length > 0 && !friendlyName.Equals(model, StringComparison.OrdinalIgnoreCase))
                        return device with { Model = model.Length > 0 && !model.Equals("Android device", StringComparison.OrdinalIgnoreCase) ? $"{friendlyName} ({model})" : friendlyName };
                    return model.Length > 0 && !model.Equals("Android device", StringComparison.OrdinalIgnoreCase) ? device with { Model = model } : device;
                }
                catch (OperationCanceledException) { throw; }
                catch { return device; }
            }))).ToList();
        }
        var serviceResult = await RunAsync(adbPath, ["mdns", "services"], TimeSpan.FromSeconds(8), cancellationToken);
        var services = ParseServices(serviceResult.Output);
        var message = deviceResult.ExitCode != 0
            ? $"ADB could not scan devices: {ShortError(deviceResult.Error)}"
            : devices.Count == 0 && services.Count == 0
                ? "No Android device found. Connect USB and accept the debugging prompt, or enable Wireless debugging."
                : $"Found {devices.Count} connected device{(devices.Count == 1 ? "" : "s")} and {services.Count} wireless service{(services.Count == 1 ? "" : "s")}.";
        if (_scrcpyPath is null) message += " Install scrcpy to start mirroring.";
        return new MirrorScanResult(message, devices, services);
    }

    internal async Task<string> PairWirelessAsync(string endpoint, string code, CancellationToken cancellationToken = default)
    {
        var adb = _adbPath ?? FindTool("adb.exe", new[] { "platform-tools\\adb.exe", "tools\\platform-tools\\adb.exe", "adb.exe" });
        if (adb is null) throw new InvalidOperationException("Install Android Platform Tools first.");
        ValidateEndpoint(endpoint);
        var normalizedCode = new string(code.Where(char.IsDigit).ToArray());
        if (normalizedCode.Length != 6) throw new ArgumentException("Enter the six-digit Android Wireless debugging code.");
        var result = await RunAsync(adb, ["pair", endpoint.Trim(), normalizedCode], TimeSpan.FromSeconds(30), cancellationToken);
        if (result.ExitCode != 0) throw new InvalidOperationException(ShortError(result.Error.Length > 0 ? result.Error : result.Output));
        return ShortError(result.Output);
    }

    internal async Task<string> ConnectWirelessAsync(string endpoint, CancellationToken cancellationToken = default)
    {
        var adb = _adbPath ?? FindTool("adb.exe", new[] { "platform-tools\\adb.exe", "tools\\platform-tools\\adb.exe", "adb.exe" });
        if (adb is null) throw new InvalidOperationException("Install Android Platform Tools first.");
        ValidateEndpoint(endpoint);
        var result = await RunAsync(adb, ["connect", endpoint.Trim()], TimeSpan.FromSeconds(15), cancellationToken);
        if (result.ExitCode != 0) throw new InvalidOperationException(ShortError(result.Error.Length > 0 ? result.Error : result.Output));
        return ShortError(result.Output);
    }

    internal async Task<Process> StartMirrorAsync(string serial, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serial)) throw new ArgumentException("Select an Android device first.");
        if (_scrcpyPath is null) _scrcpyPath = FindTool("scrcpy.exe", new[] { "scrcpy\\scrcpy.exe", "tools\\scrcpy\\scrcpy.exe", "scrcpy.exe" });
        if (_scrcpyPath is null) throw new InvalidOperationException("scrcpy is not installed. Use the official scrcpy link in the Phone screen tab, then refresh.");
        if (ActiveProcess is { } active) return active;

        var start = new ProcessStartInfo
        {
            FileName = _scrcpyPath,
            WorkingDirectory = Path.GetDirectoryName(_scrcpyPath)!,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.ArgumentList.Add($"--serial={serial}");
        start.ArgumentList.Add("--window-title=Phone Controller Mirror");
        start.ArgumentList.Add("--max-size=1600");
        start.ArgumentList.Add("--max-fps=60");
        start.ArgumentList.Add("--keyboard=sdk");
        start.ArgumentList.Add("--mouse=sdk");
        // Audio capture/playback is enabled by scrcpy by default (Android 11+).
        var adbDirectory = _adbPath is null ? null : Path.GetDirectoryName(_adbPath);
        if (!string.IsNullOrWhiteSpace(adbDirectory))
        {
            var currentPath = start.Environment.TryGetValue("PATH", out var value) ? value : Environment.GetEnvironmentVariable("PATH");
            start.Environment["PATH"] = string.IsNullOrWhiteSpace(currentPath) ? adbDirectory : $"{adbDirectory};{currentPath}";
        }

        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        if (!process.Start()) throw new InvalidOperationException("scrcpy did not start.");
        _scrcpy = process;
        await Task.Delay(250, cancellationToken);
        if (process.HasExited)
        {
            var code = process.ExitCode;
            _scrcpy = null;
            throw new InvalidOperationException($"scrcpy exited with code {code}. Check the Android debugging prompt and device selection.");
        }
        return process;
    }

    internal async Task<IntPtr> WaitForWindowAsync(Process process, CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (process.HasExited) throw new InvalidOperationException("The phone mirror closed before its window appeared.");
            process.Refresh();
            var handle = process.MainWindowHandle;
            if (handle != IntPtr.Zero) return handle;
            handle = FindVisibleWindow(process.Id);
            if (handle != IntPtr.Zero) return handle;
            await Task.Delay(150, cancellationToken);
        }
        throw new TimeoutException("scrcpy started, but its screen window did not appear. Check the ADB connection and try again.");
    }

    internal async Task StopAsync()
    {
        var process = ActiveProcess;
        _scrcpy = null;
        if (process is null) return;
        try
        {
            if (!process.HasExited) process.CloseMainWindow();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        }
        catch (InvalidOperationException) { }
        finally { process.Dispose(); }
    }

    public void Dispose()
    {
        try { if (ActiveProcess is { } process) process.Kill(entireProcessTree: true); } catch { }
        _scrcpy?.Dispose();
        _scrcpy = null;
    }

    private static string? FindTool(string fileName, IReadOnlyList<string> relativeCandidates)
    {
        foreach (var relative in relativeCandidates)
        {
            var candidate = Path.Combine(AppContext.BaseDirectory, relative);
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        var sdkRoots = new[]
        {
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk")
        };
        if (fileName.Equals("adb.exe", StringComparison.OrdinalIgnoreCase))
            foreach (var root in sdkRoots.Where(path => !string.IsNullOrWhiteSpace(path)))
            {
                var candidate = Path.Combine(root!, "platform-tools", fileName);
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(folder.Trim(' ', '"'), fileName);
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        return null;
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string executable, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = info };
        if (!process.Start()) throw new InvalidOperationException("Could not start the Android platform tool.");
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try { await process.WaitForExitAsync(deadline.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException("ADB did not respond in time. Check that Android Platform Tools are installed.");
        }
        return (process.ExitCode, await outputTask, await errorTask);
    }

    private static List<MirrorDevice> ParseDevices(string output)
    {
        var devices = new List<MirrorDevice>();
        foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2) continue;
            var serial = fields[0];
            var state = fields[1];
            var modelField = fields.FirstOrDefault(value => value.StartsWith("model:", StringComparison.Ordinal));
            var model = modelField is null ? "Android device" : modelField.Split(':', 2)[1].Replace('_', ' ');
            var product = fields.FirstOrDefault(value => value.StartsWith("product:", StringComparison.Ordinal))?.Split(':', 2)[1] ?? "";
            devices.Add(new MirrorDevice(serial, model, product, state));
        }
        return devices;
    }

    private static List<AdbService> ParseServices(string output)
    {
        var services = new List<AdbService>();
        foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3) continue;
            var kind = fields.FirstOrDefault(field => field.Contains("_adb-tls-pairing._tcp", StringComparison.OrdinalIgnoreCase) || field.Contains("_adb-tls-connect._tcp", StringComparison.OrdinalIgnoreCase));
            var endpoint = fields.FirstOrDefault(field => field.Count(character => character == ':') == 1 && field.LastIndexOf(':') < field.Length - 1);
            if (kind is null || endpoint is null) continue;
            services.Add(new AdbService(fields[0], endpoint, kind.Contains("pairing", StringComparison.OrdinalIgnoreCase) ? "Pairing" : "Connect"));
        }
        return services;
    }

    private static void ValidateEndpoint(string endpoint)
    {
        var value = endpoint.Trim();
        if (!Uri.TryCreate($"tcp://{value}", UriKind.Absolute, out var parsed) || parsed.Port is < 1 or > 65535 || parsed.UserInfo.Length > 0 || parsed.AbsolutePath != "/")
            throw new ArgumentException("Enter the IP address and port shown in Android Wireless debugging.");
        if (Uri.CheckHostName(parsed.Host) == UriHostNameType.Unknown)
            throw new ArgumentException("That wireless debugging address contains unsupported characters.");
    }

    private static string ShortError(string value)
    {
        var clean = string.IsNullOrWhiteSpace(value) ? "Command completed." : value.Trim().Replace("\r", " ").Replace("\n", " ");
        return clean.Length > 220 ? clean[..220] : clean;
    }

    private static IntPtr FindVisibleWindow(int processId)
    {
        var found = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner == processId && IsWindowVisible(window)) { found = window; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr state);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr state);
}

internal static class MirrorWindowHost
{
    private const int GwlStyle = -16;
    private const long WsChild = 0x40000000L;
    private const long WsTabStop = 0x00010000L;
    private const long WsPopup = unchecked((long)0x80000000);
    private const long WsVisible = 0x10000000L;
    private const long WsCaption = 0x00C00000L;
    private const long WsThickFrame = 0x00040000L;
    private const long WsOverlappedWindow = 0x00CF0000L;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpFrameChanged = 0x0020;
    private const uint SwpShowWindow = 0x0040;

    internal static void Embed(IntPtr window, Control parent)
    {
        if (window == IntPtr.Zero || parent.IsDisposed) return;
        var style = GetStyle(window).ToInt64();
        style = (style & ~(WsPopup | WsCaption | WsThickFrame)) | WsChild | WsTabStop | WsVisible;
        SetStyle(window, new IntPtr(style));
        SetParent(window, parent.Handle);
        Resize(window, parent);
        ShowWindow(window, 5);
        Focus(window);
    }

    internal static void OpenSeparate(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        var style = (GetStyle(window).ToInt64() & ~WsChild) | WsPopup | WsOverlappedWindow | WsVisible;
        SetStyle(window, new IntPtr(style));
        SetParent(window, IntPtr.Zero);
        SetWindowPos(window, IntPtr.Zero, 140, 80, 420, 740, SwpNoZOrder | SwpFrameChanged | SwpShowWindow);
        ShowWindow(window, 5);
        Focus(window);
    }

    internal static void Focus(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        var currentThread = GetCurrentThreadId();
        var targetThread = GetWindowThreadProcessId(window, out _);
        var attached = targetThread != 0 && targetThread != currentThread && AttachThreadInput(currentThread, targetThread, true);
        try
        {
            var root = GetAncestor(window, 2);
            if (root != IntPtr.Zero) SetForegroundWindow(root);
            SetFocus(window);
        }
        finally
        {
            if (attached) AttachThreadInput(currentThread, targetThread, false);
        }
    }

    internal static void Resize(IntPtr window, Control parent)
    {
        if (window == IntPtr.Zero || parent.IsDisposed) return;
        SetWindowPos(window, IntPtr.Zero, 0, 0, Math.Max(1, parent.ClientSize.Width), Math.Max(1, parent.ClientSize.Height), SwpNoZOrder | SwpFrameChanged | SwpShowWindow);
    }

    internal static void SetFullscreen(IntPtr window, bool fullscreen)
    {
        if (window == IntPtr.Zero) return;
        ShowWindow(window, fullscreen ? 3 : 9);
    }

    private static IntPtr GetStyle(IntPtr window) => IntPtr.Size == 8 ? GetWindowLongPtr64(window, GwlStyle) : new IntPtr(GetWindowLong32(window, GwlStyle));
    private static void SetStyle(IntPtr window, IntPtr style) { if (IntPtr.Size == 8) SetWindowLongPtr64(window, GwlStyle, style); else SetWindowLong32(window, GwlStyle, style.ToInt32()); }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr64(IntPtr window, int index);
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr64(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong32(IntPtr window, int index);
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong32(IntPtr window, int index, int value);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool attachInput);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
