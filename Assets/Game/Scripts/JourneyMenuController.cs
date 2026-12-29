
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Attach to an always-active object, for example --Logic/MenuManager.
// Routes button feedback and menu music through the shared JourneyUIFeedback component.
// Requires the existing Game Creator 2, RightScreenDragArea and LightBrushPuzzle.
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class JourneyMenuController : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject settingPanel;

    [Header("Main Menu Buttons")]
    [SerializeField] private Button startButton;
    [SerializeField] private Button settingButton;
    [SerializeField] private Button exitButton;

    [Header("Back Buttons")]
    [SerializeField] private Button settingBackButton;

    [Header("Gameplay Back Button (optional)")]
    [SerializeField] private Button gameplayBackButton;

    [Header("First launch language selection")]
    [SerializeField] private GameObject firstPanel;
    [SerializeField] private Button firstPersianButton, firstEnglishButton, firstArabicButton;
    [SerializeField] private bool alwaysShowFirstPanel;
    private const string FirstLanguageKey = "JourneyOfLight.FirstLanguageChosen";
    private bool firstLanguageOpen;
    public bool IsFirstLanguageOpen => firstLanguageOpen;
    private JourneyUIFeedback feedback;

    [Header("Game Creator Player (optional: found automatically)")]
    [SerializeField] private global::GameCreator.Runtime.Characters.Character player;

    // Kept for the combat setup editor to recover its respawn marker.
    [SerializeField, HideInInspector] private Transform startPoint;

    [Header("First install spawn")]
    [Tooltip("Use world coordinates for the player's feet on the first start of this installation. Saved progress takes precedence.")]
    [SerializeField] private bool useFirstInstallPosition;
    [SerializeField] private Vector3 firstInstallPosition;

#if UNITY_EDITOR
    [Tooltip("Preview the actual first launch in Play Mode. Untick to return. Position saving pauses during preview.")]
    [SerializeField] private bool previewFirstInstallSpawn;
    [SerializeField, HideInInspector] private bool spawnPreviewActive;
    [SerializeField, HideInInspector] private Vector3 previewReturnFeet;
    [SerializeField, HideInInspector] private Quaternion previewReturnRotation;

    private Vector3 FirstLaunchFeet => useFirstInstallPosition && float.IsFinite(firstInstallPosition.sqrMagnitude)
        ? firstInstallPosition : sceneStartPosition;

    private void UpdateSpawnPreview()
    {
        if (previewFirstInstallSpawn == spawnPreviewActive || !IsGameplayActive ||
            !player || !player.isActiveAndEnabled || player.IsDead || player.Driver == null ||
            Time.timeScale <= 0f || JourneyRideSession.IsOccupied || JourneyPlayerSwimming.IsSwimming ||
            !player.Player.IsControllable) return;

        if (previewFirstInstallSpawn)
        {
            previewReturnFeet = player.Feet;
            previewReturnRotation = player.transform.rotation;
        }
        player.Driver.SetPosition(previewFirstInstallSpawn ? FirstLaunchFeet : previewReturnFeet);
        player.Driver.SetRotation(previewFirstInstallSpawn ? sceneStartRotation : previewReturnRotation);
        player.Driver.ResetVerticalVelocity();
        spawnPreviewActive = previewFirstInstallSpawn;
    }

    private void OnDrawGizmosSelected()
    {
        if (!previewFirstInstallSpawn || !useFirstInstallPosition ||
            !float.IsFinite(firstInstallPosition.sqrMagnitude)) return;
        Color previous = Gizmos.color;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(firstInstallPosition, 0.24f);
        Gizmos.DrawLine(firstInstallPosition, firstInstallPosition + Vector3.up * 1.6f);
        Gizmos.color = previous;
    }
#endif

    private Vector3 sceneStartPosition;
    private Quaternion sceneStartRotation;
    private bool capturedScenePose;
    [System.Serializable]
    private class ResumePose
    {
        public Vector3 feet;
        public float yaw;
    }
    private readonly ResumePose lastGrounded = new ResumePose();
    private string resumeKey;
    private bool poseDirty;
    private float nextSave;
    public bool HasStartedGame { get; private set; }
    public bool IsGameplayActive => HasStartedGame && !IsMenuOpen && !JourneyPlayerCombat.IsRespawning;

    public enum GameLanguage { Persian = 0, English = 1, Arabic = 2 }
    [Header("Language Buttons")]
    [SerializeField] private Button persianButton;
    [SerializeField] private Button englishButton;
    [SerializeField] private Button arabicButton;
    [SerializeField] private UnityEvent<int> onLanguageChanged = new UnityEvent<int>();
    private const string LanguageKey = "JourneyOfLight.Language";
    public GameLanguage SelectedLanguage { get; private set; }

    public bool IsMenuOpen { get; private set; } = true;

    private readonly global::System.Collections.Generic.Dictionary<GameObject, bool> savedObjectStates =
        new global::System.Collections.Generic.Dictionary<GameObject, bool>();
    private readonly global::System.Collections.Generic.Dictionary<Behaviour, bool> savedBehaviourStates =
        new global::System.Collections.Generic.Dictionary<Behaviour, bool>();

    private bool capturedGameplayInput;
    private bool capturedPlayerControl;
    private bool previousPlayerControl;
    private bool started;
    private GameObject currentPanel;
    private JourneyShuffleMusic gameplayMusic;
    public bool IsSettingsOpen
    {
        get
        {
            var pages = GetComponent<JourneySettingsPages>();
            return pages != null ? pages.IsOpen : settingPanel != null && settingPanel.activeSelf;
        }
    }
    private void RefreshMenuMusicContext()
    {
        if (feedback == null) return;
        if (gameplayMusic != null && (gameplayMusic.UserPaused || (gameplayMusic.playInSettings && IsSettingsOpen))) feedback.StopMenuMusic();
        else feedback.ShowMenuMusic(false);
    }

    private void Awake()
    {
        SelectedLanguage = (GameLanguage)Mathf.Clamp(PlayerPrefs.GetInt(LanguageKey, 0), 0, 2);
        JourneyLocalization.SetLanguage((int)SelectedLanguage);
        // Migration: the obsolete selector must not initialize after removing its UI.
        foreach (JourneyLevelsController selector in FindObjectsByType<JourneyLevelsController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (selector.gameObject.scene == gameObject.scene) selector.enabled = false;
        feedback = GetComponent<JourneyUIFeedback>();
        if (feedback == null) feedback = gameObject.AddComponent<JourneyUIFeedback>();
        gameplayMusic = FindFirstObjectByType<JourneyShuffleMusic>(FindObjectsInactive.Include);
        if (player != null) CaptureScenePose();
        if (!ValidateReferences()) enabled = false;
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
        // Runtime fallback for unmodified scenes. A saved component still owns Preview.
        if (enabled && gameObject.scene.name == "First Grade of Elementary School" &&
            !GetComponent<JourneyPlatformControls>())
            gameObject.AddComponent<JourneyPlatformControls>();
#endif
    }

    private void OnEnable()
    {
        BindButtons(true);

        if (started && currentPanel != null) ShowPanel(currentPanel);
    }

    private void Start()
    {
        started = true;
        bool showFirst = firstPanel != null && (alwaysShowFirstPanel || PlayerPrefs.GetInt(FirstLanguageKey, 0) == 0);
        if (showFirst && firstPersianButton != null && firstEnglishButton != null && firstArabicButton != null)
        { firstLanguageOpen = true; ShowPanel(firstPanel); }
        else
        {
            if (showFirst) Debug.LogWarning("First Panel requires all three first-launch language buttons.", this);
            ShowMainMenu();
            JourneyOpeningFilmSplit.PlayIfNeeded(this, (int)SelectedLanguage);
        }
        onLanguageChanged?.Invoke((int)SelectedLanguage);
    }

    private void LateUpdate()
    {
#if UNITY_EDITOR
        UpdateSpawnPreview();
#endif
        RememberGroundedPose();
        if (poseDirty && Time.unscaledTime >= nextSave) SavePose();
        // The Windows camera owns capture. Do not unlock it every LateUpdate.
        if (!JourneyPlatformControls.IsDesktop)
        {
            Cursor.lockState = CursorLockMode.None;
#if UNITY_EDITOR || UNITY_STANDALONE
            Cursor.visible = true;
#else
            Cursor.visible = false;
#endif
        }
        if (!IsMenuOpen) return;
        RefreshMenuMusicContext();

        BlockPlayerControl();

        // Game Creator can create these controls after this manager starts.
        HideAndRemember(global::GameCreator.Runtime.Common.TouchStickLeft.INSTANCE);
        HideAndRemember(global::GameCreator.Runtime.Common.TouchStickRight.INSTANCE);

        foreach (global::System.Collections.Generic.KeyValuePair<GameObject, bool> item in savedObjectStates)
        {
            if (item.Key != null && item.Key.activeSelf)
                item.Key.SetActive(false);
        }

        foreach (global::System.Collections.Generic.KeyValuePair<Behaviour, bool> item in savedBehaviourStates)
        {
            if (item.Key != null && item.Key.enabled)
                item.Key.enabled = false;
        }
    }

    public void ShowMainMenu()
    {
        if (firstLanguageOpen) { ShowPanel(firstPanel); return; }
        ShowPanel(mainMenuPanel);
    }

    // Compatibility for old Inspector events; there is no level selection screen.
    public void ShowLevels() => StartGame();

    private void CaptureScenePose()
    {
        sceneStartPosition = player.transform.position;
        sceneStartRotation = player.transform.rotation;
        capturedScenePose = true;
    }

    private void RememberGroundedPose()
    {
#if UNITY_EDITOR
        if (spawnPreviewActive) return;
#endif
        if (!IsGameplayActive || !player || !player.isActiveAndEnabled || player.IsDead ||
            JourneyRideSession.IsOccupied || JourneyPlayerSwimming.IsSwimming ||
            player.Driver == null || !player.Driver.IsGrounded) return;

        // UnitDriverController.SetPosition expects feet rather than the capsule center.
        Vector3 feet = player.Feet;
        float yaw = player.transform.eulerAngles.y;
        if ((feet - lastGrounded.feet).sqrMagnitude < 0.0001f &&
            Mathf.Abs(Mathf.DeltaAngle(lastGrounded.yaw, yaw)) < 0.5f) return;
        lastGrounded.feet = feet;
        lastGrounded.yaw = yaw;
        poseDirty = true;
    }

    private void SavePose()
    {
#if UNITY_EDITOR
        if (spawnPreviewActive) return;
#endif
        if (!poseDirty || string.IsNullOrEmpty(resumeKey)) return;
        PlayerPrefs.SetString(resumeKey, JsonUtility.ToJson(lastGrounded));
        PlayerPrefs.Save();
        poseDirty = false;
        nextSave = Time.unscaledTime + 5f;
    }

    private void FlushPose()
    {
        RememberGroundedPose();
        SavePose();
    }

    private void OnApplicationPause(bool paused) { if (paused) FlushPose(); }
    private void OnApplicationFocus(bool focused) { if (!focused) FlushPose(); }
    private void OnApplicationQuit() => SavePose();

    private ResumePose LoadPose()
    {
        resumeKey = JourneyPlayProgress.Key(gameObject.scene, "Player");
        if (!PlayerPrefs.HasKey(resumeKey)) return null;
        try
        {
            var pose = JsonUtility.FromJson<ResumePose>(PlayerPrefs.GetString(resumeKey));
            if (pose != null && float.IsFinite(pose.feet.sqrMagnitude) && float.IsFinite(pose.yaw))
                return pose;
        }
        catch (System.ArgumentException) { }
        return null;
    }

    public void StartGame()
    {
        if (!isActiveAndEnabled || IsGameplayActive || firstLanguageOpen || JourneyOpeningFilmSplit.IsPlaying) return;
        if (!HasStartedGame)
        {
            if (player == null || player.Driver == null) return;
            if (!capturedScenePose) CaptureScenePose();
            var saved = LoadPose();
            Quaternion facing = saved == null ? sceneStartRotation : Quaternion.Euler(0f, saved.yaw, 0f);
            bool firstStart = saved == null && !PlayerPrefs.HasKey(resumeKey);
            Vector3 startFeet = saved != null ? saved.feet : sceneStartPosition;
#if UNITY_EDITOR
            spawnPreviewActive = previewFirstInstallSpawn;
            if (spawnPreviewActive)
            {
                previewReturnFeet = saved != null ? saved.feet : FirstLaunchFeet;
                previewReturnRotation = facing;
                startFeet = FirstLaunchFeet;
                facing = sceneStartRotation;
            }
            else
#endif
            if (firstStart && useFirstInstallPosition && float.IsFinite(firstInstallPosition.sqrMagnitude))
            {
                startFeet = firstInstallPosition;
                // Seed the existing save even if the game closes before the first grounded frame.
                lastGrounded.feet = startFeet;
                lastGrounded.yaw = facing.eulerAngles.y;
                poseDirty = true;
                SavePose();
            }
            player.Driver.SetPosition(startFeet);
            player.Driver.SetRotation(facing);
            player.Driver.ResetVerticalVelocity();
            var presets = FindFirstObjectByType<JourneyCameraPresets>(FindObjectsInactive.Include);
            var shot = presets != null ? presets.thirdPersonShot : null;
            if (shot != null && shot.ShotType.GetSystem(GameCreator.Runtime.Cameras.ShotSystemThirdPerson.ID)
                is GameCreator.Runtime.Cameras.ShotSystemThirdPerson orbit)
                orbit.SetRotation(new Vector2(orbit.Pitch, facing.eulerAngles.y));
            HasStartedGame = true;
        }
        HideMenusForGameplay();
    }

    public void SelectPersian() => SelectLanguage(GameLanguage.Persian);
    public void SelectEnglish() => SelectLanguage(GameLanguage.English);
    public void SelectArabic() => SelectLanguage(GameLanguage.Arabic);

    private void SelectLanguage(GameLanguage language)
    {
        SelectedLanguage = language;
        JourneyLocalization.SetLanguage((int)language);
        PlayerPrefs.SetInt(LanguageKey, (int)language);
        PlayerPrefs.Save();
        onLanguageChanged?.Invoke((int)language);
        if (firstLanguageOpen)
        {
            PlayerPrefs.SetInt(FirstLanguageKey, 1); PlayerPrefs.Save();
            firstLanguageOpen = false;
            ShowMainMenu();
            JourneyOpeningFilmSplit.PlayIfNeeded(this, (int)SelectedLanguage);
        }
    }

    private void OnPersianClicked() => PlayClick(persianButton, JourneyUIFeedback.ButtonSound.Settings, SelectPersian);
    private void OnEnglishClicked() => PlayClick(englishButton, JourneyUIFeedback.ButtonSound.Settings, SelectEnglish);
    private void OnArabicClicked() => PlayClick(arabicButton, JourneyUIFeedback.ButtonSound.Settings, SelectArabic);

    public void ShowSettings()
    {
        if (!firstLanguageOpen) ShowPanel(settingPanel);
    }

    // Preserve old Inspector calls while ensuring the initial spawn is applied.
    public void HideMenusForGameplay()
    {
        if (!HasStartedGame) { StartGame(); return; }
        ClearSelection();
        mainMenuPanel.SetActive(false);
        settingPanel.SetActive(false);
        GetComponent<JourneySettingsPages>()?.HideAll();
        if (firstPanel != null) firstPanel.SetActive(false);
        currentPanel = null;
        feedback.StopMenuMusic();
        RestoreGameplayInput();
    }

    public void QuitGame()
    {
        FlushPose();
        // Application.Quit alone does nothing in the Unity Editor.
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ShowPanel(GameObject target)
    {
        if (IsGameplayActive) FlushPose();
        if (target == null) return;

        ClearSelection();
        currentPanel = target;

        mainMenuPanel.SetActive(target == mainMenuPanel);
        settingPanel.SetActive(target == settingPanel);
        var pages = GetComponent<JourneySettingsPages>();
        if (pages != null)
        {
            if (target == settingPanel) pages.ShowPageImmediate(0);
            else pages.HideAll();
        }
        if (firstPanel != null) firstPanel.SetActive(target == firstPanel);
        target.transform.SetAsLastSibling();
        RefreshMenuMusicContext();

        if (!IsMenuOpen || !capturedGameplayInput)
        {
            IsMenuOpen = true;
            CaptureGameplayInput();
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = JourneyPlatformControls.IsDesktop;
    }

    private void CaptureGameplayInput()
    {
        capturedGameplayInput = true;
        if (player == null)
        {
            global::GameCreator.Runtime.Characters.Character[] characters =
                FindObjectsByType<global::GameCreator.Runtime.Characters.Character>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (global::GameCreator.Runtime.Characters.Character character in characters)
            {
                if (!character.IsPlayer || character.gameObject.scene != gameObject.scene)
                    continue;

                player = character;
                if (!capturedScenePose) CaptureScenePose();
                break;
            }
        }

        BlockPlayerControl();
        HideAndRemember(global::GameCreator.Runtime.Common.TouchStickLeft.INSTANCE);
        HideAndRemember(global::GameCreator.Runtime.Common.TouchStickRight.INSTANCE);

        RightScreenDragArea[] dragAreas = FindObjectsByType<RightScreenDragArea>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (RightScreenDragArea area in dragAreas)
        {
            if (area.gameObject.scene == gameObject.scene)
                HideAndRemember(area.gameObject);
        }

        RightScreenDragArea.ClearInput();

        // LightBrushPuzzle reads touch input independently of the UI.
        // Disable its input loop while menus are open to prevent background draws.
        LightBrushPuzzle[] puzzles = FindObjectsByType<LightBrushPuzzle>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (LightBrushPuzzle puzzle in puzzles)
        {
            if (puzzle.gameObject.scene != gameObject.scene) continue;
            savedBehaviourStates.Add(puzzle, puzzle.enabled);
            puzzle.enabled = false;
        }
    }

    private void BlockPlayerControl()
    {
        if (player == null || player.Player == null) return;

        if (!capturedPlayerControl)
        {
            previousPlayerControl = player.Player.IsControllable;
            capturedPlayerControl = true;
        }

        player.Player.IsControllable = false;
    }

    private void HideAndRemember(GameObject target)
    {
        if (target == null) return;

        // Never hide the manager, its parents, or an ancestor of a menu panel.
        if (transform.IsChildOf(target.transform) ||
            mainMenuPanel.transform.IsChildOf(target.transform) ||
            settingPanel.transform.IsChildOf(target.transform)) return;

        if (!savedObjectStates.ContainsKey(target))
            savedObjectStates.Add(target, target.activeSelf);

        if (target.activeSelf) target.SetActive(false);
    }

    private void RestoreGameplayInput()
    {
        IsMenuOpen = false;
        capturedGameplayInput = false;

        foreach (global::System.Collections.Generic.KeyValuePair<GameObject, bool> item in savedObjectStates)
        {
            if (item.Key != null) item.Key.SetActive(item.Value);
        }
        savedObjectStates.Clear();

        foreach (global::System.Collections.Generic.KeyValuePair<Behaviour, bool> item in savedBehaviourStates)
        {
            if (item.Key != null) item.Key.enabled = item.Value;
        }
        savedBehaviourStates.Clear();

        if (capturedPlayerControl && player != null && player.Player != null)
            player.Player.IsControllable = previousPlayerControl;

        capturedPlayerControl = false;
        RightScreenDragArea.ClearInput();

        // Leave the cursor unlocked: this project's gameplay also uses absolute
        // UI pointer positions for the joystick and camera drag area.
    }

    private static void ClearSelection()
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }

    private void BindButtons(bool add)
    {
        Bind(startButton, OnStartClicked, add);
        Bind(settingButton, OnSettingsClicked, add);
        Bind(exitButton, OnExitClicked, add);
        Bind(firstPersianButton, SelectPersian, add);
        Bind(firstEnglishButton, SelectEnglish, add);
        Bind(firstArabicButton, SelectArabic, add);
        Bind(persianButton, OnPersianClicked, add);
        Bind(englishButton, OnEnglishClicked, add);
        Bind(arabicButton, OnArabicClicked, add);
        Bind(settingBackButton, OnSettingsBackClicked, add);
        Bind(gameplayBackButton, OnGameplayBackClicked, add);
    }

    private void OnStartClicked()
    {
        PlayClick(startButton, JourneyUIFeedback.ButtonSound.Start, StartGame);
    }

    private void OnSettingsClicked()
    {
        PlayClick(settingButton, JourneyUIFeedback.ButtonSound.Settings, ShowSettings);
    }

    private void OnExitClicked()
    {
        PlayClick(exitButton, JourneyUIFeedback.ButtonSound.Exit, QuitGame);
    }

    private void OnSettingsBackClicked()
    {
        PlayClick(settingBackButton, JourneyUIFeedback.ButtonSound.Back, ShowMainMenu);
    }

    private void OnGameplayBackClicked()
    {
        PlayClick(gameplayBackButton, JourneyUIFeedback.ButtonSound.Back, ShowMainMenu);
    }

    private void PlayClick(Button button, JourneyUIFeedback.ButtonSound sound, global::System.Action action)
    {
        if (feedback != null && feedback.isActiveAndEnabled)
            feedback.PlayButton(button, sound, action);
        else
            action?.Invoke();
    }

    private static void Bind(Button button, UnityAction action, bool add)
    {
        if (button == null) return;
        button.onClick.RemoveListener(action);
        if (add) button.onClick.AddListener(action);
    }

    [ContextMenu("Reset first-launch language choice")]
    private void ResetFirstLanguageChoice() { PlayerPrefs.DeleteKey(FirstLanguageKey); PlayerPrefs.Save(); }
    private bool ValidateReferences()
    {
        if (mainMenuPanel == null || settingPanel == null || startButton == null ||
            settingButton == null || exitButton == null || settingBackButton == null)
        {
            Debug.LogError("JourneyMenuController: assign Main Menu, Setting Panel, Start, Settings, Exit and Settings Back.", this);
            return false;
        }
        if (mainMenuPanel == settingPanel || transform.IsChildOf(mainMenuPanel.transform) ||
            transform.IsChildOf(settingPanel.transform))
        {
            Debug.LogError("JourneyMenuController: use separate panels and keep MenuManager outside them.", this);
            return false;
        }
        return true;
    }

    private void OnDisable()
    {
        SavePose();
        BindButtons(false);
        if (IsMenuOpen) RestoreGameplayInput();
    }
}
