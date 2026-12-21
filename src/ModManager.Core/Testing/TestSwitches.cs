#if TEST_BUILD
namespace ModManager.Core.Testing;

/// <summary>Pretend states for the Test lab. Compiled into test builds only.</summary>
public static class TestSwitches
{
    public static bool GameRunning { get; set; }
    public static bool RateLimited { get; set; }
    public static bool NoReleases { get; set; }
}
#endif
