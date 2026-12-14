using UnityEngine;
using UnityEngine.Rendering.Universal;

// A flame that cycles Inactive -> Warning -> Active -> Extinguishing and only kills the player while Active.
// Uses the same death/respawn calls as Hazard.cs. Artwork and audio are plain Inspector fields, so the
// placeholder sprites and missing sounds can be swapped without touching this script.
[RequireComponent(typeof(SpriteRenderer))]
public class FlameHazard : MonoBehaviour
{
    public enum FlameState
    {
        Inactive,
        Warning,
        Active,
        Extinguishing
    }

    [Header("Timing (seconds)")]
    [SerializeField, Min(0f)] public float inactiveDuration = 1.5f;
    [SerializeField, Min(0f)] public float warningDuration = 0.5f;
    [SerializeField, Min(0f)] public float activeDuration = 1.5f;
    [SerializeField, Min(0f)] public float extinguishDuration = 0.25f;
    [Tooltip("Seconds into the cycle this flame starts at. Give neighbouring flames different offsets so they fire out of sync.")]
    [SerializeField, Min(0f)] public float phaseOffset = 0f;

    [Header("Artwork (swap these for the final sprites)")]
    [Tooltip("Played once during the Warning phase. If empty, the Active frames are shown faded with the warning tint.")]
    [SerializeField] public Sprite[] ignitionFrames;
    [Tooltip("Looped for the whole Active phase.")]
    [SerializeField] public Sprite[] activeFrames;
    [Tooltip("Played once during the Extinguishing phase. If empty, the Active frames fade out.")]
    [SerializeField] public Sprite[] extinguishFrames;
    [SerializeField, Min(1f)] public float framesPerSecond = 20f;
    [Tooltip("Colour multiplier used during Warning when no ignition frames are assigned.")]
    [SerializeField] public Color warningTint = new Color(1f, 1f, 1f, 0.35f);

    [Header("Audio (optional, leave empty if not ready)")]
    [Tooltip("Plays the sounds below. Leave empty to keep the flame silent.")]
    [SerializeField] public AudioSource audioSource;
    [SerializeField] public AudioClip warningSFX;
    [SerializeField] public AudioClip igniteSFX;
    [Tooltip("Looped on the AudioSource while the flame is Active.")]
    [SerializeField] public AudioClip activeLoopSFX;
    [SerializeField] public AudioClip extinguishSFX;

    [Header("Collision")]
    [Tooltip("Trigger that kills the player while Active. Defaults to the Collider2D on this object.")]
    [SerializeField] public Collider2D killCollider;

    [Header("Special Effects GameObjects")]
    [SerializeField] private ParticleSystem fireSparksFX;
    [SerializeField] private Light2D fireGlowLight;
    public FlameState State { get; private set; }
    public bool IsDangerous => State == FlameState.Active;

    private SpriteRenderer spriteRenderer;
    private Color baseColor;
    private float cycleTime;   // position within the full cycle
    private float stateTime;   // time spent in the current state
    private bool audioPausedByUs;
    private readonly Collider2D[] overlapResults = new Collider2D[8];

    private float CycleLength => inactiveDuration + warningDuration + activeDuration + extinguishDuration;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        baseColor = spriteRenderer.color;
        if (killCollider == null) killCollider = GetComponent<Collider2D>();
        if (killCollider != null) killCollider.isTrigger = true;
    }

    private void Start()
    {
        cycleTime = CycleLength > 0f ? phaseOffset % CycleLength : 0f;
        FlameState startState = StateAt(cycleTime, out float timeInState);
        EnterState(startState, playSound: false);
        stateTime = timeInState;
        UpdateVisuals();
    }

    private void Update()
    {
        // Time.deltaTime is 0 while the game is paused (timeScale = 0), so the cycle freezes with it.
        HandleAudioPause();
        if (Time.deltaTime <= 0f) return;

        float length = CycleLength;
        if (length <= 0f) return;

        cycleTime = (cycleTime + Time.deltaTime) % length;
        stateTime += Time.deltaTime;

        FlameState newState = StateAt(cycleTime, out float timeInState);
        if (newState != State)
        {
            EnterState(newState, playSound: true);
            stateTime = timeInState;
        }

        UpdateVisuals();
    }

    // Works out which state a point in the cycle falls in, and how far into that state it is.
    private FlameState StateAt(float t, out float timeInState)
    {
        if (t < inactiveDuration) { timeInState = t; return FlameState.Inactive; }
        t -= inactiveDuration;
        if (t < warningDuration) { timeInState = t; return FlameState.Warning; }
        t -= warningDuration;
        if (t < activeDuration) { timeInState = t; return FlameState.Active; }
        t -= activeDuration;
        timeInState = t;
        return FlameState.Extinguishing;
    }

    private void EnterState(FlameState newState, bool playSound)
    {
        State = newState;

        if (playSound)
        {
            switch (newState)
            {
                case FlameState.Warning: PlayOneShot(warningSFX); break;
                case FlameState.Active: PlayOneShot(igniteSFX); break;
                case FlameState.Extinguishing: PlayOneShot(extinguishSFX); break;
            }
        }

        if (newState == FlameState.Active)
        {
            StartLoop();
            // Catch a player who was already standing in the flame when it ignited.
            // OnTriggerStay2D is not reliable here because a resting player's Rigidbody2D can be asleep.
            KillOverlappingPlayer();
        }
        else
        {
            StopLoop();
        }
    }

    private void UpdateVisuals()
    {
        switch (State)
        {
            case FlameState.Inactive:
                spriteRenderer.enabled = true;
                fireSparksFX.Stop();
                fireGlowLight.enabled = false;
                break;

            case FlameState.Warning:
                fireSparksFX.Play();
                fireGlowLight.enabled = false;
                if (HasFrames(ignitionFrames))
                    ShowFrame(ignitionFrames, PlayOnceIndex(ignitionFrames, warningDuration), baseColor);
                else
                    ShowFrame(activeFrames, LoopIndex(activeFrames), baseColor * warningTint);
                break;

            case FlameState.Active:
                fireSparksFX.Stop();
                fireGlowLight.enabled = true;
                ShowFrame(activeFrames, LoopIndex(activeFrames), baseColor);
                break;

            case FlameState.Extinguishing:
                fireSparksFX.Play();
                fireGlowLight.enabled = false;
                if (HasFrames(extinguishFrames))
                {
                    ShowFrame(extinguishFrames, PlayOnceIndex(extinguishFrames, extinguishDuration), baseColor);
                }
                else
                {
                    fireSparksFX.Stop();
                    fireGlowLight.enabled = false;
                    float fade = extinguishDuration > 0f ? 1f - Mathf.Clamp01(stateTime / extinguishDuration) : 0f;
                    Color c = baseColor;
                    c.a *= fade;
                    ShowFrame(activeFrames, LoopIndex(activeFrames), c);
                }
                break;
        }
    }

    private void ShowFrame(Sprite[] frames, int index, Color color)
    {
        if (!HasFrames(frames))
        {
            // No artwork assigned: keep whatever sprite the renderer already has.
            spriteRenderer.enabled = spriteRenderer.sprite != null;
        }
        else
        {
            spriteRenderer.sprite = frames[index];
            spriteRenderer.enabled = true;
        }
        spriteRenderer.color = color;
    }

    private static bool HasFrames(Sprite[] frames) => frames != null && frames.Length > 0;

    private int LoopIndex(Sprite[] frames)
    {
        if (!HasFrames(frames)) return 0;
        return Mathf.FloorToInt(stateTime * framesPerSecond) % frames.Length;
    }

    // Stretches a one-shot animation across the whole phase so it always finishes on its last frame.
    private int PlayOnceIndex(Sprite[] frames, float duration)
    {
        if (!HasFrames(frames) || duration <= 0f) return 0;
        float progress = Mathf.Clamp01(stateTime / duration);
        return Mathf.Min(Mathf.FloorToInt(progress * frames.Length), frames.Length - 1);
    }

    // ---------- Damage ----------

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (IsDangerous) TryKill(collision);
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        if (IsDangerous) TryKill(collision);
    }

    private void KillOverlappingPlayer()
    {
        if (killCollider == null || !killCollider.enabled) return;

        ContactFilter2D filter = new ContactFilter2D();
        filter.NoFilter(); // no layer/depth filtering, includes triggers
        int count = killCollider.OverlapCollider(filter, overlapResults);
        for (int i = 0; i < count; i++)
        {
            if (TryKill(overlapResults[i])) return;
        }
    }

    // Same calls as Hazard.cs. getPlayerIsAlive() stops a second death while the respawn curtain is running.
    private bool TryKill(Collider2D collision)
    {
        if (collision == null || !collision.CompareTag("Player")) return false;

        GameController game = GameController.Instance;
        if (game == null || !game.getPlayerIsAlive()) return false;

        game.setPlayerIsAlive(false);
        game.respawnAtCheckpoint();
        return true;
    }

    // ---------- Audio (every clip is optional) ----------

    private void PlayOneShot(AudioClip clip)
    {
        if (audioSource != null && clip != null) audioSource.PlayOneShot(clip);
    }

    private void StartLoop()
    {
        if (audioSource == null || activeLoopSFX == null) return;
        audioSource.clip = activeLoopSFX;
        audioSource.loop = true;
        audioSource.Play();
    }

    private void StopLoop()
    {
        if (audioSource == null || audioSource.clip == null || audioSource.clip != activeLoopSFX) return;
        audioSource.Stop();
        audioSource.clip = null;
    }

    // GameController pauses with timeScale = 0 and only pauses its own looped source, so pause ours too.
    private void HandleAudioPause()
    {
        if (audioSource == null) return;
        bool paused = Time.timeScale == 0f;
        if (paused && !audioPausedByUs && audioSource.isPlaying)
        {
            audioSource.Pause();
            audioPausedByUs = true;
        }
        else if (!paused && audioPausedByUs)
        {
            audioSource.UnPause();
            audioPausedByUs = false;
        }
    }

    private void OnDisable()
    {
        StopLoop();
    }

    private void OnDrawGizmos()
    {
        Collider2D col = killCollider != null ? killCollider : GetComponent<Collider2D>();
        if (col == null) return;
        Gizmos.color = Application.isPlaying && IsDangerous ? new Color(1f, 0.2f, 0f, 0.9f) : new Color(1f, 0.6f, 0f, 0.6f);
        Bounds b = col.bounds;
        Gizmos.DrawWireCube(b.center, b.size);
    }
}
