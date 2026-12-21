using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace ModManager.App;

public partial class App : Application
{
    private const string InstanceName = @"Local\Alcar.MindOverMagicModManager";
    private static Mutex? _instance;

    /// <summary>The Test lab's data profile ("test" or "fresh"); always null in releases.</summary>
    public static string? Profile { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);

#if TEST_BUILD
        int at = Array.IndexOf(e.Args, "--profile");
        if (at >= 0 && at + 1 < e.Args.Length && e.Args[at + 1] is "test" or "fresh")
            Profile = e.Args[at + 1];
        Views.SelfTest.Requested = e.Args.Contains("--selftest");
#endif
        // One manager at a time: a second copy brings the first one forward and closes.
        _instance = new Mutex(initiallyOwned: true, InstanceName + Profile, out bool first);
        if (!first)
        {
            ShowOtherInstance();
            Shutdown();
            return;
        }

        if (Environment.ProcessPath is { } exe)
            ModManager.Core.Updates.SelfUpdate.CleanUp(exe);
#if TEST_BUILD
        if (Profile == "fresh")
            ViewModels.TestLab.WipeFresh();
#endif
        new Views.MainWindow().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }

    private static void ShowOtherInstance()
    {
        using var current = Process.GetCurrentProcess();
        foreach (Process p in Process.GetProcessesByName(current.ProcessName))
        {
            using (p)
            {
                if (p.Id == current.Id || p.MainWindowHandle == IntPtr.Zero)
                    continue;
                ShowWindow(p.MainWindowHandle, SwRestore);
                SetForegroundWindow(p.MainWindowHandle);
                return;
            }
        }
    }

    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ModManager.Core.AppLog.Error("Unexpected error.", e.Exception);
        MessageBox.Show(e.Exception.Message, "Mind Over Magic Mod Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
