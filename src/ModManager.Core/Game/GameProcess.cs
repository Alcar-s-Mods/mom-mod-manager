using System.Diagnostics;

namespace ModManager.Core.Game;

public static class GameProcess
{
    /// <summary>True while the game is running; files must not be changed then.</summary>
    public static bool IsRunning()
    {
#if TEST_BUILD
        if (Testing.TestSwitches.GameRunning)
            return true;
#endif
        Process[] found = Process.GetProcessesByName(GameInstall.ProcessName);
        foreach (Process p in found)
            p.Dispose();
        return found.Length > 0;
    }

    /// <summary>Starts the game through Steam.</summary>
    public static void LaunchThroughSteam() =>
        Process.Start(new ProcessStartInfo($"steam://rungameid/{GameInstall.SteamAppId}") { UseShellExecute = true });
}
