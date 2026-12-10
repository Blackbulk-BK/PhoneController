using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PhoneController.Desktop;

internal static class Program
{
    private const string MutexName = @"Local\PhoneController.Desktop";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string windowName);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            BringExistingWindowForward();
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, args) =>
        {
            CrashLog.Write(args.Exception);
            MessageBox.Show("Phone Controller hit an unexpected error. Details were saved in the local app log.",
                "Phone Controller", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) CrashLog.Write(ex);
        };
        Application.Run(new MainForm());
    }

    private static void BringExistingWindowForward()
    {
        var window = FindWindow(null, "Phone Controller");
        if (window == IntPtr.Zero) return;
        ShowWindow(window, 9); // SW_RESTORE
        SetForegroundWindow(window);
    }
}

internal static class CrashLog
{
    internal static void Write(Exception exception)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneController", "logs");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "app.log");
            File.AppendAllText(path, $"{DateTimeOffset.Now:O}{Environment.NewLine}{exception}{Environment.NewLine}{new string('-', 60)}{Environment.NewLine}");
        }
        catch { }
    }
}
