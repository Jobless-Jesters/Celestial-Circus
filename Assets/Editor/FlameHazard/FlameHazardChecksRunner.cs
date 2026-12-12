using System;
using UnityEditor;
using UnityEditor.SceneManagement;

// Starts the FlameHazard Play Mode checks (see Assets/Tests/FlameHazard/FlameHazardPlayModeCheck.cs).
//
// In the editor:  Tools > Flame Hazard > Run Play Mode Checks   (results appear in the Console)
// Batch mode (Unity must not already have the project open):
//   Unity -batchmode -projectPath <project> -executeMethod FlameHazardChecksRunner.RunBatch
//         -flameHazardChecks -flameHazardResults <results.md> -logFile <log.txt>
[InitializeOnLoad]
public static class FlameHazardChecksRunner
{
    public const string ScenePath = "Assets/Scenes/Test Scenes/FlameHazardTest.unity";
    private const double BatchTimeoutSeconds = 240;
    private static double batchStartTime;

    static FlameHazardChecksRunner()
    {
        // Survives the domain reload on entering Play Mode: quits a hung batch run instead of waiting forever.
        if (Array.IndexOf(Environment.GetCommandLineArgs(), FlameHazardPlayModeCheck.BatchFlag) < 0) return;
        batchStartTime = EditorApplication.timeSinceStartup;
        EditorApplication.update += BatchWatchdog;
    }

    [MenuItem("Tools/Flame Hazard/Run Play Mode Checks")]
    public static void RunFromMenu()
    {
        if (EditorApplication.isPlaying) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath);
        SessionState.SetBool(FlameHazardPlayModeCheck.SessionKey, true);
        EditorApplication.isPlaying = true;
    }

    public static void RunBatch()
    {
        EditorSceneManager.OpenScene(ScenePath);
        EditorApplication.isPlaying = true;
    }

    private static void BatchWatchdog()
    {
        if (EditorApplication.timeSinceStartup - batchStartTime > BatchTimeoutSeconds)
        {
            UnityEngine.Debug.LogError("[FlameHazardCheck] Timed out");
            EditorApplication.Exit(2);
        }
    }
}
