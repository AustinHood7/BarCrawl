/// <summary>
/// Is a test driving the game? Then nothing starts on its own: no house, no solo session, and the test calls StartHost itself.
/// Editor tests enter Play mode through <see cref="Enter"/>; the check builds are told by their arguments.
/// </summary>
public static class PlayTest
{
#if UNITY_EDITOR
    const string Key = "BarCrawl.PlayTest";
    public static bool Running => UnityEditor.SessionState.GetBool(Key, false);

    public static void Enter()
    {
        UnityEditor.SessionState.SetBool(Key, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    // Back to normal as soon as the test leaves Play mode, however it ends.
    [UnityEditor.InitializeOnLoadMethod]
    static void Watch() => UnityEditor.EditorApplication.playModeStateChanged += s =>
    {
        if (s == UnityEditor.PlayModeStateChange.EnteredEditMode) UnityEditor.SessionState.SetBool(Key, false);
    };
#elif BARCRAWL_SPAWN_CHECK
    // -wakeHost / -wakeGuest play the real start (WakeCheck).
    public static readonly bool Running = !System.Environment.CommandLine.Contains("-wake");
#else
    public static bool Running => false;
#endif
}
