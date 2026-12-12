#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

// Automated Play Mode checks for FlameHazard, run inside Assets/Scenes/Test Scenes/FlameHazardTest.unity.
// Editor-only: excluded from builds. Run from Tools > Flame Hazard > Run Play Mode Checks, by ticking
// "Run On Play" below, or in batch mode (see FlameHazardChecksRunner). Results go to the Console.
// When the checks are off it only registers a checkpoint at the player's start, for playing the scene by hand.
public class FlameHazardPlayModeCheck : MonoBehaviour
{
    public const string BatchFlag = "-flameHazardChecks";
    public const string ResultsFlag = "-flameHazardResults";
    public const string CaptureFpsFlag = "-flameHazardCaptureFps";
    public const string SessionKey = "FlameHazardChecks.RunOnce";

    [Tooltip("Run the automated checks when Play is pressed. Leave off to play the scene by hand.")]
    public bool runOnPlay = false;

    [Header("Flames used by the checks")]
    public FlameHazard cycleFlame;
    public FlameHazard enterFlame;
    public FlameHazard overlapFlameA;
    public FlameHazard overlapFlameB;
    public FlameHazard silentFlame;
    public FlameHazard[] offsetFlames;
    public Hazard existingHazard;

    private const float Tolerance = 0.08f;

    private readonly List<string> lines = new List<string>();
    private readonly List<string> problems = new List<string>();
    private int passed, failed, deathLogs;

    private GameObject player;
    private Rigidbody2D rb;
    private Collider2D playerCollider;
    private Vector3 checkpoint;

    private IEnumerator Start()
    {
        bool batch = Array.IndexOf(Environment.GetCommandLineArgs(), BatchFlag) >= 0;
        bool menu = UnityEditor.SessionState.GetBool(SessionKey, false);
        UnityEditor.SessionState.EraseBool(SessionKey);
        bool runChecks = runOnPlay || batch || menu;

        float waitStart = Time.realtimeSinceStartup;
        while ((GameController.Instance == null || GameObject.Find("Player") == null) && Time.realtimeSinceStartup - waitStart < 10f)
            yield return null;

        player = GameObject.Find("Player");
        if (player == null || GameController.Instance == null)
        {
            if (!runChecks) yield break;
            Fail("setup", "Player or GameController missing from the test scene");
            Finish(batch);
            yield break;
        }

        // Respawn only runs once a checkpoint exists. Register one at the player's start so the scene
        // can be played by hand too (a flame death would otherwise leave the player dead with no respawn).
        checkpoint = player.transform.position;
        GameController.Instance.setLastCheckpoint(9999, checkpoint);
        if (!runChecks) yield break;

        Application.logMessageReceived += OnLog;

        // Optional: lock game time to a fixed frame rate, to check timing at a realistic frame rate.
        int fpsIdx = Array.IndexOf(Environment.GetCommandLineArgs(), CaptureFpsFlag);
        if (fpsIdx >= 0 && fpsIdx + 1 < Environment.GetCommandLineArgs().Length && int.TryParse(Environment.GetCommandLineArgs()[fpsIdx + 1], out int fps))
        {
            Time.captureFramerate = fps;
            lines.Add($"Game time locked to {fps} fps (Time.captureFramerate)");
        }

        rb = player.GetComponent<Rigidbody2D>();
        playerCollider = player.GetComponent<Collider2D>();
        Time.timeScale = 1f;
        yield return new WaitForSecondsRealtime(1f); // let the scene settle

        yield return Run("Placeholder art is assigned on the prefab instances", CheckArtAssigned());
        yield return Run("Full cycle: Inactive 1.5 / Warning 0.5 / Active 1.5 / Extinguishing 0.25", CheckCycle());
        yield return Run("Standing in the flame: safe while Inactive and Warning, killed the moment it ignites (sleeping body)", CheckStandingInsideAtIgnition());
        yield return Run("Respawn at checkpoint after a flame death", CheckRespawnedAtCheckpoint());
        yield return Run("Safe during Extinguishing", CheckExtinguishingIsSafe());
        yield return Run("Entering an Active flame kills", CheckEnterWhileActive());
        yield return Run("Two overlapping flames cause exactly one death", CheckNoDuplicateDeath());
        yield return Run("Phase offsets run flames out of sync", CheckPhaseOffsets());
        yield return Run("Pause freezes the flame and resume continues it", CheckPause());
        yield return Run("Replacing sprites at runtime (incl. missing ignition frames fallback)", CheckSpriteReplacement());
        yield return Run("Missing audio: AudioSource with no clips, and no AudioSource", CheckMissingAudio());
        yield return Run("Existing Hazard still kills in the same scene", CheckExistingHazard());

        Finish(batch);
    }

    // ---------- checks ----------

    private IEnumerator CheckArtAssigned()
    {
        foreach (FlameHazard f in AllFlames())
        {
            int frames = f.activeFrames == null ? 0 : f.activeFrames.Length;
            int missing = 0;
            if (f.activeFrames != null) foreach (Sprite s in f.activeFrames) if (s == null) missing++;
            Expect(frames > 0 && missing == 0, $"{f.name} has {frames} active frames, {missing} missing");
            Expect(f.killCollider != null && f.killCollider.isTrigger, f.name + " has a trigger kill collider");
        }
        yield break;
    }

    private IEnumerator CheckCycle()
    {
        FlameHazard f = cycleFlame;
        SpriteRenderer sr = f.GetComponent<SpriteRenderer>();
        yield return WaitForEntry(f, FlameHazard.FlameState.Inactive, 10f);

        var order = new[] { FlameHazard.FlameState.Inactive, FlameHazard.FlameState.Warning, FlameHazard.FlameState.Active, FlameHazard.FlameState.Extinguishing, FlameHazard.FlameState.Inactive };
        var expected = new[] { f.inactiveDuration, f.warningDuration, f.activeDuration, f.extinguishDuration };
        float start = Time.time;
        bool sawHiddenWhileInactive = true, sawVisibleWhileActive = true;
        for (int i = 1; i < order.Length; i++)
        {
            while (f.State == order[i - 1])
            {
                if (order[i - 1] == FlameHazard.FlameState.Inactive && sr.enabled) sawHiddenWhileInactive = false;
                if (order[i - 1] == FlameHazard.FlameState.Active && !sr.enabled) sawVisibleWhileActive = false;
                yield return null;
            }
            float took = Time.time - start;
            start = Time.time;
            Expect(f.State == order[i], $"after {order[i - 1]} comes {order[i]} (got {f.State})");
            Expect(Mathf.Abs(took - expected[i - 1]) <= Tolerance, $"{order[i - 1]} lasted {took:F3}s, expected {expected[i - 1]:F2}s");
        }
        Expect(sawHiddenWhileInactive, "sprite hidden while Inactive");
        Expect(sawVisibleWhileActive, "sprite visible while Active");
    }

    private IEnumerator CheckStandingInsideAtIgnition()
    {
        FlameHazard f = enterFlame;
        yield return WaitForEntry(f, FlameHazard.FlameState.Inactive, 10f);
        int deathsBefore = deathLogs;
        ParkInside(f);
        rb.Sleep();

        bool diedEarly = false;
        while (f.State != FlameHazard.FlameState.Active)
        {
            if (!GameController.Instance.getPlayerIsAlive()) diedEarly = true;
            yield return null;
        }
        Expect(!diedEarly, "alive through Inactive and Warning while standing in the flame");
        Expect(!GameController.Instance.getPlayerIsAlive(), "killed on the frame the flame ignited");
        Expect(deathLogs - deathsBefore == 1, $"respawnAtCheckpoint called once (saw {deathLogs - deathsBefore})");
    }

    private IEnumerator CheckRespawnedAtCheckpoint()
    {
        // Continues from the death above.
        float t = Time.realtimeSinceStartup;
        while (!GameController.Instance.getPlayerIsAlive() && Time.realtimeSinceStartup - t < 6f) yield return null;
        Expect(GameController.Instance.getPlayerIsAlive(), "player alive again after the curtain");
        Vector3 p = player.transform.position;
        Expect(Vector2.Distance(p, checkpoint) < 0.5f, $"respawned at checkpoint {checkpoint} (was at {p})");
        yield return WaitForRespawnToFinish();
    }

    private IEnumerator CheckExtinguishingIsSafe()
    {
        FlameHazard f = enterFlame;
        yield return WaitForEntry(f, FlameHazard.FlameState.Extinguishing, 10f);
        int deathsBefore = deathLogs;
        ParkInside(f);
        bool died = false;
        while (f.State == FlameHazard.FlameState.Extinguishing || f.State == FlameHazard.FlameState.Inactive)
        {
            if (!GameController.Instance.getPlayerIsAlive()) died = true;
            yield return null;
        }
        ParkAway();
        Expect(!died && deathLogs == deathsBefore, "alive while standing in the flame during Extinguishing and Inactive");
        yield return null;
    }

    private IEnumerator CheckEnterWhileActive()
    {
        FlameHazard f = enterFlame;
        ParkAway();
        yield return WaitForEntry(f, FlameHazard.FlameState.Active, 10f);
        yield return new WaitForSeconds(0.2f);
        int deathsBefore = deathLogs;
        ParkInside(f);
        float t = Time.time;
        while (GameController.Instance.getPlayerIsAlive() && Time.time - t < 0.3f) yield return null;
        Expect(!GameController.Instance.getPlayerIsAlive(), "killed after moving into an Active flame");
        Expect(deathLogs - deathsBefore == 1, $"respawnAtCheckpoint called once (saw {deathLogs - deathsBefore})");
        yield return WaitForRespawnToFinish();
    }

    private IEnumerator CheckNoDuplicateDeath()
    {
        FlameHazard a = overlapFlameA;
        yield return WaitForEntry(a, FlameHazard.FlameState.Inactive, 10f);
        int deathsBefore = deathLogs;
        ParkInside(a); // B sits on top of A with the same timing
        while (a.State != FlameHazard.FlameState.Active) yield return null;
        // Stay inside both flames for the whole curtain: neither flame may trigger a second death.
        yield return WaitForRespawnToFinish();
        Expect(deathLogs - deathsBefore == 1, $"one death from two overlapping flames (saw {deathLogs - deathsBefore})");
    }

    private IEnumerator CheckPhaseOffsets()
    {
        ParkAway();
        var activationTimes = new Dictionary<FlameHazard, float>();
        var last = new Dictionary<FlameHazard, FlameHazard.FlameState>();
        foreach (FlameHazard f in offsetFlames) last[f] = f.State;

        float cycle = offsetFlames[0].inactiveDuration + offsetFlames[0].warningDuration + offsetFlames[0].activeDuration + offsetFlames[0].extinguishDuration;
        float t = Time.time;
        while (activationTimes.Count < offsetFlames.Length && Time.time - t < cycle * 2.5f)
        {
            yield return null;
            foreach (FlameHazard f in offsetFlames)
            {
                if (!activationTimes.ContainsKey(f) && last[f] != FlameHazard.FlameState.Active && f.State == FlameHazard.FlameState.Active)
                    activationTimes[f] = Time.time;
                last[f] = f.State;
            }
        }
        Expect(activationTimes.Count == offsetFlames.Length, "every offset flame ignited");
        if (activationTimes.Count != offsetFlames.Length) yield break;

        // A larger offset means the flame is further into its cycle, so it ignites earlier.
        FlameHazard first = offsetFlames[0];
        for (int i = 1; i < offsetFlames.Length; i++)
        {
            FlameHazard f = offsetFlames[i];
            float expectedLead = Mathf.Repeat(f.phaseOffset - first.phaseOffset, cycle);
            float actualLead = Mathf.Repeat(activationTimes[first] - activationTimes[f], cycle);
            float error = Mathf.Min(Mathf.Abs(actualLead - expectedLead), cycle - Mathf.Abs(actualLead - expectedLead));
            Expect(error <= Tolerance, $"{f.name} (offset {f.phaseOffset}) leads {first.name} by {actualLead:F3}s, expected {expectedLead:F3}s");
        }
        bool allSame = true;
        foreach (FlameHazard f in offsetFlames) if (f.State != first.State) allSame = false;
        Expect(!allSame, "flames are in different states at the same moment");
    }

    private IEnumerator CheckPause()
    {
        FlameHazard f = cycleFlame;
        SpriteRenderer sr = f.GetComponent<SpriteRenderer>();
        yield return WaitForEntry(f, FlameHazard.FlameState.Active, 10f);
        yield return new WaitForSeconds(0.5f);
        float activeBeforePause = 0.5f;

        GameController.Instance.TogglePause(); // the real pause path: timeScale 0 + pause menu
        Expect(Time.timeScale == 0f, "game paused (timeScale 0)");
        Sprite spriteAtPause = sr.sprite;
        FlameHazard.FlameState stateAtPause = f.State;
        bool changed = false;
        float t = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t < 2f)
        {
            if (sr.sprite != spriteAtPause || f.State != stateAtPause) changed = true;
            yield return null;
        }
        Expect(!changed, "state and animation frozen for 2s of real time while paused");

        GameController.Instance.TogglePause();
        Expect(Time.timeScale == 1f, "game resumed (timeScale 1)");
        float resumed = Time.time;
        while (f.State == FlameHazard.FlameState.Active && Time.time - resumed < 5f) yield return null;
        float remaining = Time.time - resumed;
        float expected = f.activeDuration - activeBeforePause;
        Expect(Mathf.Abs(remaining - expected) <= Tolerance, $"Active continued for the remaining {remaining:F3}s after resume, expected {expected:F2}s");
    }

    private IEnumerator CheckSpriteReplacement()
    {
        FlameHazard f = cycleFlame;
        SpriteRenderer sr = f.GetComponent<SpriteRenderer>();
        Sprite[] oldIgnite = f.ignitionFrames, oldActive = f.activeFrames, oldExt = f.extinguishFrames;

        Texture2D tex = new Texture2D(8, 8);
        Sprite replacement = Sprite.Create(tex, new Rect(0, 0, 8, 8), new Vector2(0.5f, 0f), 4f);
        replacement.name = "ReplacementTestSprite";
        f.ignitionFrames = new Sprite[0]; // exercise the "no ignition frames" fallback
        f.activeFrames = new[] { replacement };
        f.extinguishFrames = null;

        yield return WaitForEntry(f, FlameHazard.FlameState.Warning, 10f);
        yield return null;
        Expect(sr.sprite == replacement && sr.enabled, "Warning shows the active frames when there are no ignition frames");
        Expect(Mathf.Abs(sr.color.a - f.warningTint.a) < 0.01f, $"Warning fallback uses the warning tint (alpha {sr.color.a:F2})");

        yield return WaitForEntry(f, FlameHazard.FlameState.Active, 10f);
        yield return null;
        Expect(sr.sprite == replacement && Mathf.Approximately(sr.color.a, 1f), "Active shows the replacement sprite at full opacity");

        yield return WaitForEntry(f, FlameHazard.FlameState.Extinguishing, 10f);
        yield return new WaitForSeconds(f.extinguishDuration * 0.6f);
        Expect(sr.sprite == replacement && sr.color.a < 0.9f, $"Extinguishing fallback fades out (alpha {sr.color.a:F2})");

        // Now with dedicated ignition and extinguishing frames, as Ky's final art would provide.
        Sprite ignite = Sprite.Create(tex, new Rect(0, 0, 4, 8), new Vector2(0.5f, 0f), 4f);
        Sprite extinguish = Sprite.Create(tex, new Rect(4, 0, 4, 8), new Vector2(0.5f, 0f), 4f);
        f.ignitionFrames = new[] { ignite };
        f.extinguishFrames = new[] { extinguish };
        yield return WaitForEntry(f, FlameHazard.FlameState.Warning, 10f);
        yield return null;
        Expect(sr.sprite == ignite && Mathf.Approximately(sr.color.a, 1f), "Warning plays the assigned ignition frames");
        yield return WaitForEntry(f, FlameHazard.FlameState.Extinguishing, 10f);
        yield return null;
        Expect(sr.sprite == extinguish, "Extinguishing plays the assigned extinguish frames");
        yield return WaitForEntry(f, FlameHazard.FlameState.Inactive, 10f);
        yield return null;
        Expect(!sr.enabled, "hidden again when Inactive");
        Destroy(ignite);
        Destroy(extinguish);

        f.ignitionFrames = oldIgnite;
        f.activeFrames = oldActive;
        f.extinguishFrames = oldExt;
        Destroy(replacement);
        Destroy(tex);
    }

    private IEnumerator CheckMissingAudio()
    {
        FlameHazard pf = cycleFlame;
        Expect(pf.audioSource != null, "prefab flame has an AudioSource ready for Dylan");
        Expect(pf.warningSFX == null && pf.igniteSFX == null && pf.activeLoopSFX == null && pf.extinguishSFX == null, "prefab flame has no clips assigned yet");
        Expect(silentFlame.audioSource == null, "silent flame has no AudioSource at all");
        // Both flames have already cycled through every state several times; any error would have been logged.
        yield return WaitForEntry(silentFlame, FlameHazard.FlameState.Extinguishing, 10f);
        Expect(problems.Count == 0, $"no errors or warnings logged so far ({problems.Count})");
    }

    private IEnumerator CheckExistingHazard()
    {
        if (existingHazard == null) { Fail("existing hazard", "no Hazard assigned"); yield break; }
        int deathsBefore = deathLogs;
        ParkAt(existingHazard.GetComponent<Collider2D>().bounds.center);
        float t = Time.time;
        while (GameController.Instance.getPlayerIsAlive() && Time.time - t < 0.5f) yield return null;
        Expect(!GameController.Instance.getPlayerIsAlive(), "existing Hazard killed the player");
        Expect(deathLogs - deathsBefore == 1, $"one death (saw {deathLogs - deathsBefore})");
        yield return WaitForRespawnToFinish();
    }

    // ---------- helpers ----------

    private IEnumerable<FlameHazard> AllFlames()
    {
        var all = new List<FlameHazard> { cycleFlame, enterFlame, overlapFlameA, overlapFlameB, silentFlame };
        all.AddRange(offsetFlames);
        return all;
    }

    private IEnumerator WaitForEntry(FlameHazard f, FlameHazard.FlameState state, float timeout)
    {
        float t = Time.realtimeSinceStartup;
        while (f.State == state && Time.realtimeSinceStartup - t < timeout) yield return null; // wait for a fresh entry
        while (f.State != state && Time.realtimeSinceStartup - t < timeout) yield return null;
        if (f.State != state) Fail("wait", $"{f.name} never reached {state}");
    }

    private IEnumerator WaitForRespawnToFinish()
    {
        float t = Time.realtimeSinceStartup;
        while (!GameController.Instance.getPlayerIsAlive() && Time.realtimeSinceStartup - t < 6f) yield return null;
        yield return new WaitForSecondsRealtime(2f); // curtain re-opens and input is restored
        ParkAway();
    }

    private void ParkInside(FlameHazard f) => ParkAt(f.killCollider.bounds.center);

    private void ParkAway() => ParkAt(checkpoint);

    // Freezes the player so that the collider centre sits exactly on the target point.
    private void ParkAt(Vector3 colliderCentre)
    {
        Vector3 offset = playerCollider.bounds.center - player.transform.position;
        Vector3 pos = colliderCentre - offset;
        pos.z = player.transform.position.z;
        rb.constraints = RigidbodyConstraints2D.FreezeAll;
        rb.velocity = Vector2.zero;
        rb.position = pos;
        player.transform.position = pos;
        Physics2D.SyncTransforms();
    }

    private IEnumerator Run(string name, IEnumerator check)
    {
        int failedBefore = failed;
        Debug.Log("[FlameHazardCheck] running: " + name);
        lines.Add("");
        lines.Add("## " + name);
        yield return check;
        lines.Add(failed == failedBefore ? "=> PASS" : "=> FAIL");
    }

    private void Expect(bool ok, string what)
    {
        if (ok) { passed++; lines.Add("  ok   " + what); }
        else { failed++; lines.Add("  FAIL " + what); }
    }

    private void Fail(string where, string what) => Expect(false, where + ": " + what);

    private void OnLog(string message, string stack, LogType type)
    {
        if (message.StartsWith("DIED")) deathLogs++;
        if (message.StartsWith("[FlameHazardCheck]")) return;
        if (type != LogType.Log) problems.Add($"{type}: {message}");
    }

    private void Finish(bool batch)
    {
        Application.logMessageReceived -= OnLog;
        var sb = new StringBuilder();
        sb.AppendLine("# FlameHazard Play Mode checks");
        sb.AppendLine($"Unity {Application.unityVersion}, {DateTime.Now:yyyy-MM-dd HH:mm}");
        foreach (string l in lines) sb.AppendLine(l);
        sb.AppendLine();
        sb.AppendLine($"Assertions: {passed} passed, {failed} failed");
        sb.AppendLine($"Errors/warnings logged during the run: {problems.Count}");
        foreach (string p in problems) sb.AppendLine("  " + p);
        string report = sb.ToString();

        Debug.Log("[FlameHazardCheck]\n" + report);

        string[] args = Environment.GetCommandLineArgs();
        int idx = Array.IndexOf(args, ResultsFlag);
        string path = idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : Path.Combine(Application.dataPath, "../Temp/FlameHazardCheckResults.md");
        File.WriteAllText(path, report);

        if (batch) UnityEditor.EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}
#endif
