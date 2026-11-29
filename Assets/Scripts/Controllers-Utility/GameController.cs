using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using Unity.VisualScripting;
using TMPro;

public class GameController : MonoBehaviour
{
    //Singleton pattern
    private static GameController _instance;
    public static GameController Instance { get { return _instance; } }

    //Block reference for spawning
    [Header("Player Info")]
    private bool playerIsAlive = true;

    [Header("Timer")]
    // Total run time: only counts while inside a level, keeps counting across levels, reset by resetGame()
    public float globalTimer = 0f;
    public TMP_Text timerText;
    [SerializeField] private GameObject timerPanel; // Box behind the timer text; defaults to the text's parent
    private bool showTimer = true; // Player setting, saved in PlayerPrefs


    [Header("Masks Info")]
    [SerializeField] private bool hasTragedyMask = false;
    [SerializeField] private bool hasComedyMask = false;

    [Header("Checkpoints")]
    // Latest checkpoint per level, keyed by scene name, so each level remembers its own progress
    private Dictionary<string, int> checkpointIDs = new Dictionary<string, int>();
    private Dictionary<string, Vector3> checkpointPositions = new Dictionary<string, Vector3>();

    [Header("Dialogue Control")]
    private bool hasSeenIntro = false; // ensure intro is only seen once
    private bool hasSeenOutro = false; // ensure outro is only seen once 

    [Header("Dialogue Flags")]
    [SerializeField] private Dictionary<string, bool> flags = new Dictionary<string, bool>();

    public GameObject mainmenu;

    [Header("Pause Menu")]
    public GameObject pauseMenu;
    private bool isPaused = false;
    public bool canPause = true;

    private string currentSceneName;

    void Awake()
    {
        // Prevent duplicate GameManagers by checking if there is more than one singleton
        // This is also nice because all our testing scenes can have a manager
        // without it ultimately impacting all the other scenes by creating duplicates
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;

        DontDestroyOnLoad(this.gameObject);  // Controller persists between scenes

        currentSceneName = SceneManager.GetActiveScene().name;

        SetShowTimer(PlayerPrefs.GetInt("ShowTimer", 1) == 1);
    }

    void Update()
    {
        // Pause the game at any time
        if ((Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) && canPause)
        {
            TogglePause();
        }


        // Only count time while in a level, so the timer starts when a level is entered and pauses in menus.
        // Pausing also stops it, since Time.deltaTime is 0 while timeScale is 0.
        if (IsInLevel())
        {
            globalTimer += Time.deltaTime;
        }
        timerText.text = "TIME: " + Mathf.Floor(globalTimer / 60).ToString("00") + ":" + Mathf.FloorToInt(globalTimer % 60).ToString("00");

    }

    public void LoadSceneByName(string sceneName)
    {
        // Delete the following two lines and uncomment the rest for level swapping
        // // Keeping the old code here for compatibility 
        // SceneManager.LoadScene(sceneName); // Takes the scene name
        // currentSceneName = sceneName; // Assumes load scene always works (bad code)
        // Change scenes normally if we are heading to the main/end menu
        if (sceneName == "MainMenu1" || sceneName == "EndMenu")
        {
            Debug.Log("Inside first IF in LoadSceneNameByName");
            SceneManager.LoadScene(sceneName); // Takes the scene name
            currentSceneName = sceneName; // Assumes load scene always works (bad code)
            return;
        }

        //ASSUMES EACH LEVEL'S SCENE NAME STARTS WITH EITHER "Hard" OR "Easy"
        // Go into a level only if we are in the main/end menu
        if (currentSceneName == "MainMenu1" || currentSceneName == "EndMenu")
        {
            if (getHasComedyMask() == false && getHasTragedyMask() == false)
            {
                SceneManager.LoadScene("Easy" + sceneName); // Takes the scene name
                currentSceneName = "Easy" + sceneName; // Assumes load scene always works (bad code)
                                              // replace with try?
            }
            else
            {
                SceneManager.LoadScene("Hard" + sceneName); // Takes the scene name
                currentSceneName = "Hard" + sceneName; // Assumes load scene always works (bad code)
                                              // replace with try?
            }
            return;
        }

    }

    // Pauses or unpauses the game. Used by the Escape key and the pause menu's Resume button
    public void TogglePause()
    {
        isPaused = !isPaused;

        // stop and restart time
        if (isPaused)
        {
            Time.timeScale = 0.0f;
            AudioController.Instance.loopedSFXSource.Pause();

        }
        else
        {
            Time.timeScale = 1.0f;
            AudioController.Instance.loopedSFXSource.UnPause();
        }

        // Show curtains only on level scenes
        if (SceneManager.GetActiveScene().name != "MainMenu1" && SceneManager.GetActiveScene().name != "EndMenu")
        {
            // Get the curtains and play the pause curtain animation
            GameObject curtains = GameObject.Find("CurtainContainer");
            Curtains curtainScript = curtains.GetComponent<Curtains>();
            curtainScript.toggleCurtain(Curtains.CurtainMode.Pause);

            StartCoroutine(showPauseText());
        }
        else
        {
            // Don't play curtain animation on menu scenes
            pauseMenu.SetActive(isPaused);
        }
    }

    // Opens the pause menu on its settings view. Only used on the main menu, where the menu shows instantly
    public void OpenSettingsMenu()
    {
        if (!isPaused) TogglePause();
        pauseMenu.GetComponent<PauseMenu>().ShowSettings();
    }

    private IEnumerator showPauseText()
    {
        // Wait specfied time for curtain drop animation to finish
        yield return new WaitForSecondsRealtime(.13f);

        // Show pause text after wait
        pauseMenu.SetActive(isPaused);
    }

    // Setters and Getters
    public void setHasTragedyMask(bool hasMask)
    {
        hasTragedyMask = hasMask;
    }

    public bool getHasTragedyMask()
    {
        return hasTragedyMask;
    }

    public void setHasComedyMask(bool hasMask)
    {
        hasComedyMask = hasMask;
    }

    public bool getHasComedyMask()
    {
        return hasComedyMask;
    }

    public void setHasSeenIntro(bool seen)
    {
        hasSeenIntro = seen;
    }

    public bool getHasSeenIntro()
    {
        return hasSeenIntro;
    }

    public void setHasSeenOutro(bool seen)
    {
        hasSeenOutro = seen;
    }

    public bool getHasSeenOutro()
    {
        return hasSeenOutro;
    }

    public void setMainMenu()
    {
        mainmenu = GameObject.Find("MainMenu");
    }

    public void setIsPaused(bool paused)
    {
        isPaused = paused;
    }

    public bool getIsPaused()
    {
        return isPaused;
    }

    public string getCurrentSceneName()
    {
        return currentSceneName;
    }

    // ASSUMES EACH LEVEL'S SCENE NAME STARTS WITH EITHER "Hard" OR "Easy" (same as LoadSceneByName)
    private bool IsInLevel()
    {
        string activeScene = SceneManager.GetActiveScene().name;
        return activeScene.StartsWith("Easy") || activeScene.StartsWith("Hard");
    }

    // Shows or hides the timer and saves the choice. Called by the "Show Timer" toggle in settings
    public void SetShowTimer(bool show)
    {
        showTimer = show;
        PlayerPrefs.SetInt("ShowTimer", show ? 1 : 0);

        // Hide the whole timer box, not just the text
        if (timerPanel == null) timerPanel = timerText.transform.parent.gameObject;
        timerPanel.SetActive(show);
    }

    public bool getShowTimer()
    {
        return showTimer;
    }

    public void setLastCheckpoint(int newID, Vector3 pos)
    {

        // Only update the checkpoint if it is further along the level than the previous checkpoint
        if (!checkpointIDs.TryGetValue(currentSceneName, out int lastID) || lastID < newID)
        {
            checkpointIDs[currentSceneName] = newID;
            checkpointPositions[currentSceneName] = pos;
        }
    }

    public Vector3 getLastCheckpointPosition()
    {
        checkpointPositions.TryGetValue(currentSceneName, out Vector3 pos);
        return pos;
    }

    public void clearCheckpoints()
    {
        checkpointIDs.Remove(currentSceneName);
        checkpointPositions.Remove(currentSceneName);
    }

    public void setPlayerIsAlive(bool isAlive)
    {
        playerIsAlive = isAlive;
    }

    public bool getPlayerIsAlive()
    {
        return playerIsAlive;
    }

    public void respawnAtCheckpoint()
    {
        if (getLastCheckpointPosition() != Vector3.zero)
        {

            Debug.Log("DIED");

            // disable pause to avoid animator conflicts
            canPause = false;

            // Get all components
            GameObject curtains = GameObject.Find("CurtainContainer");
            Curtains curtainScript = curtains.GetComponent<Curtains>();
            GameObject player = GameObject.Find("Player");
            Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
            PlayerInput input = player.GetComponent<PlayerInput>();

            // Freeze player movement
            AudioController.Instance.PlayHurtSFX();
            rb.constraints = RigidbodyConstraints2D.FreezeAll;
            input.enabled = false;

            // Toggle death curtain
            curtainScript.toggleCurtain(Curtains.CurtainMode.Death);
            StartCoroutine(RespawnAfterCurtain(player, rb, curtainScript, input));
        }
    }

    private IEnumerator RespawnAfterCurtain(GameObject player, Rigidbody2D rb, Curtains cs, PlayerInput ip)
    {
        // Wait specfied time for curtain close animation to finish before resetting player
        yield return new WaitForSecondsRealtime(2.0f);

        // Reset player pos: offset by [0, 0, -2] so that player respawns in front of checkpoint
        player.transform.position = getLastCheckpointPosition() + new Vector3(0, 0, -2);
        setPlayerIsAlive(true);  // end the death animation
        rb.constraints = RigidbodyConstraints2D.None;  // Let the player fall to ground
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;

        // give player time to reset and hide animation changes
        yield return new WaitForSecondsRealtime(0.4f);

        // Open curtains
        cs.toggleCurtain(Curtains.CurtainMode.Death);

        // Re-enable pause and movement after opening animation is done
        yield return new WaitForSecondsRealtime(1.4f);
        canPause = true;
        ip.enabled = true;
    }

    public void resetGame()
    {
        // resets game once they have completed it

        globalTimer = 0f; // Restarting the game restarts the run timer

        setHasComedyMask(false);
        setHasTragedyMask(false);
        setHasSeenIntro(false);
        setHasSeenOutro(false);
        checkpointIDs.Clear(); // Clear every level's checkpoint, not just the current scene's
        checkpointPositions.Clear();
        clearFlags();   
        setPlayerIsAlive(true);
    }

    // dealing with dialogue flags
    // reused code and comments from DialogueFlags.cs from canvas base unity 

    /// Static fuctions to shorten calls to the singleton instance
    /// ie. DialogueFlags.SetFlag(...) is better than DialogueFlags.Instance.SetFlag(...)

    /// <summary>
    /// Sets the flag.
    /// </summary>
    /// <param name="flag">The flag ID</param>
    /// <param name="value">Value to set the flag to.</param>
    public static void SetFlag(string flag, bool value)
    {
        _instance.flags[flag] = value;

    }

    /// <summary>
    /// Obtains the flag value. Doesn't error check, leave to users to catch exceptions.
    /// </summary>
    /// <param name="flag">Which flag to retrieve.</param>
    /// <returns>The contents of the given flag.</returns>
    public static bool GetFlagValue(string flag)
    {
        if (_instance.flags != null)
        {
            if (_instance.flags.ContainsKey(flag))
            {
                return _instance.flags[flag];
            }
        }
        return false;

    }

    public void clearFlags()
    {
        if (_instance.flags != null)
        {
            _instance.flags.Clear();
        }
    }
}