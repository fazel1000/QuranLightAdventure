using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

// The guide remembers every completed objective independently; blink order is only guidance.
[DisallowMultipleComponent, DefaultExecutionOrder(1900)]
public sealed class JourneyMinimapQuestGuide : MonoBehaviour
{
    [Serializable] public sealed class VoiceGoal
    {
        [Tooltip("Drag a world Transform here to position the minimap hint.")]
        public Transform location;
        [Tooltip("The enabled JourneyVoiceBoard that receives assessment results.")]
        public JourneyVoiceBoard board;
    }
    [Serializable] public sealed class CardGoal
    {
        public Transform location;
        public CardGameManager puzzle;
    }
    public JourneyMinimap minimap;
    [Header("Blinking objective icon")]
    public Sprite objectiveSprite;
    public Color objectiveColor = Color.white;
    [Min(2f)] public float iconSize = 24f;
    [Tooltip("Seconds visible, then the same number of seconds hidden.")]
    [Min(0.05f)] public float blinkSeconds = 0.5f;
    public bool keepOnEdge = true;

    [Header("01–05: record and receive a score on each board")]
    public VoiceGoal buttonsBoard = new VoiceGoal();
    public VoiceGoal buttonsBoard1 = new VoiceGoal();
    public VoiceGoal buttonsBoard2 = new VoiceGoal();
    public VoiceGoal buttonsBoard3 = new VoiceGoal();
    public VoiceGoal buttonsBoard4 = new VoiceGoal();
    [Header("09: two successful stone hits")]
    public Transform stoneLocation;
    public JourneyStoneTower stoneTarget;
    [HideInInspector] public int requiredStoneHits = 2; // legacy serialized field; ordered route uses exactly two
    [Header("11: two completed launch activity hits")]
    public Transform droneLocation;
    [Tooltip("Only hits on these targets count. Setup fills this from the active scene.")]
    public JourneyDroneTarget[] droneTargets = Array.Empty<JourneyDroneTarget>();
    [HideInInspector] public int requiredDroneHits = 2; // legacy serialized field
    [Header("13: Hamd crystal installed")]
    public VoiceGoal hamd = new VoiceGoal();
    [Header("14–17: matching cards completed and rewarded")]
    public CardGoal matchingCardPack1 = new CardGoal();
    public CardGoal matchingCardPack2 = new CardGoal();
    public CardGoal matchingCardPack3 = new CardGoal();
    public CardGoal matchingCardPack4 = new CardGoal();
    [Header("Legacy references (retained for scene and portal compatibility)")]
    public LightBrushPuzzle letterPuzzles;
    public Transform alHamdolellahLocation;
    public Transform salamAlaykomLocation;

    public VoiceGoal falagh = new VoiceGoal();
    public VoiceGoal naas = new VoiceGoal();
    [Header("Ordered first-grade route (auto-connected from the scene)")]
    [Tooltip("Chests indexed by their number, 01 through 10; auto-filled if empty.")]
    public JourneyChestQuiz[] orderedChests = new JourneyChestQuiz[10];
    [Tooltip("Quran, Quran (2), Quran (3), Quran (4), in that order; auto-filled if empty.")]
    public JourneyQuranReader[] orderedQuranBooks = new JourneyQuranReader[4];
    [Tooltip("Interactive game objects to show on the minimap during the launch activity.")]
    public JourneyDroneLauncher[] orderedDroneLocations = Array.Empty<JourneyDroneLauncher>();
    [SerializeField, Tooltip("Runtime only: 0–25, or 26 when finished.")]
    private int currentStep;
    public int CurrentStep => currentStep;
    public const int TotalSteps = 26;
    public const string CompletionKey = "Finale.Objectives26";
    private const string ProgressKey = "OrderedQuest.Progress26.v1";
    private const string LegacyKey = "Finale.Objectives16";
    private const int CompleteMask = (1 << TotalSteps) - 1;
    public bool IsComplete => (completedMask & CompleteMask) == CompleteMask;
    // The finale's counter reports completed activities, not the index of
    // the first unfinished hint (which can be smaller with free exploration).
    public int CompletedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < TotalSteps; i++)
                if ((completedMask & (1 << i)) != 0) count++;
            return count;
        }
    }
    private int completedMask;
    private bool ready;
    private float nextCheck;
    private Image secondGraphic;
    private Transform firstDroneHint, secondDroneHint;
    private Image graphic;
    private float blinkStarted;

    private void Awake()
    {
        currentStep = 0;
        blinkStarted = Time.time;
        if (minimap == null) minimap = GetComponent<JourneyMinimap>();
    }
    private void Start()
    {
        if (gameObject.scene.name != "First Grade of Elementary School") return;
        BindRoute();
        string key = JourneyPlayProgress.Key(gameObject.scene, ProgressKey);
        string old = JourneyPlayProgress.Key(gameObject.scene, LegacyKey);
        string done = JourneyPlayProgress.Key(gameObject.scene, CompletionKey);
        // Preserve the completed activities of a player who finished the old
        // sixteen-activity guide. Chests and book progress are independently
        // persisted by their own components, so only credit activities the
        // legacy milestone actually guaranteed.
        if (!PlayerPrefs.HasKey(key))
        {
            completedMask = 0;
            if (PlayerPrefs.GetInt(old, 0) == 1)
            {
                for (int i = 0; i < 5; i++) completedMask |= 1 << i;
                foreach (int i in new[] { 8, 10, 12, 13, 14, 15, 16 }) completedMask |= 1 << i;
            }
            PlayerPrefs.SetInt(key, completedMask);
            // The older portal reads this flag. Invalidate the outdated unlock
            // until the new ordered requirements are actually fulfilled.
            PlayerPrefs.DeleteKey(old);
            PlayerPrefs.DeleteKey(done);
            PlayerPrefs.Save();
        }
        else completedMask = PlayerPrefs.GetInt(key, 0) & CompleteMask;
        currentStep = 0;
        // Discover all existing completions before showing the first hint.
        RefreshCompletedObjectives();
        // Keep both portal versions synchronized even when loading a partial
        // new route from disk, or if an older game build set the legacy flag.
        int unlock = IsComplete ? 1 : 0;
        if (PlayerPrefs.GetInt(old, 0) != unlock || PlayerPrefs.GetInt(done, 0) != unlock)
        {
            PlayerPrefs.SetInt(old, unlock);
            PlayerPrefs.SetInt(done, unlock);
            PlayerPrefs.Save();
        }
        blinkStarted = Time.time;
        ready = true;
    }

    private T[] SceneComponents<T>() where T : Component
    {
        var result = new List<T>();
        foreach (var root in gameObject.scene.GetRootGameObjects())
            result.AddRange(root.GetComponentsInChildren<T>(true));
        return result.ToArray();
    }
    private void BindRoute()
    {
        if (orderedChests == null || orderedChests.Length != 10)
            Array.Resize(ref orderedChests, 10);
        var chests = SceneComponents<JourneyChestQuiz>();
        for (int number = 1; number <= 10; number++)
        {
            int index = number - 1;
            var assigned = orderedChests[index];
            if (assigned != null && assigned.gameObject.scene == gameObject.scene && assigned.chestNumber == number) continue;
            orderedChests[index] = Array.Find(chests, c => c != null && c.chestNumber == number);
            int found = Array.FindAll(chests, c => c != null && c.chestNumber == number).Length;
            if (found != 1)
            {
                orderedChests[index] = null;
                Debug.LogError($"Ordered quest: chest {number:00} has {found} matches. Assign its reference on the guide.", this);
            }
        }
        if (orderedQuranBooks == null || orderedQuranBooks.Length != 4)
            Array.Resize(ref orderedQuranBooks, 4);
        var books = SceneComponents<JourneyQuranReader>();
        for (int i = 0; i < 4; i++)
        {
            if (orderedQuranBooks[i] != null && orderedQuranBooks[i].gameObject.scene == gameObject.scene) continue;
            string expected = i == 0 ? "Quran" : "Quran(" + (i + 1) + ")";
            var matches = Array.FindAll(books, b => b != null && string.Equals(
                Regex.Replace(b.name, @"\s+", ""), expected, StringComparison.OrdinalIgnoreCase));
            if (matches.Length == 1) orderedQuranBooks[i] = matches[0];
            else Debug.LogError($"Ordered quest: {expected} has {matches.Length} matches. Assign its reader reference.", this);
        }
        for (int i = 0; i < orderedQuranBooks.Length; i++)
            for (int j = 0; j < i; j++)
                if (orderedQuranBooks[i] != null && orderedQuranBooks[i] == orderedQuranBooks[j])
                { orderedQuranBooks[i] = null; Debug.LogError("Ordered quest: duplicate Quran reader reference.", this); }
        if (orderedDroneLocations == null || orderedDroneLocations.Length == 0)
            orderedDroneLocations = SceneComponents<JourneyDroneLauncher>();
        if (droneTargets == null || droneTargets.Length == 0) droneTargets = SceneComponents<JourneyDroneTarget>();
    }

    private void RefreshCompletedObjectives()
    {
        int previousMask = completedMask;
        int previousStep = currentStep;
        // Scan every unfinished activity, not just the one currently shown.
        // This records session-only board, crystal, card and hit progress
        // immediately, even when completed before an earlier recommended step.
        for (int step = 0; step < TotalSteps; step++)
        {
            int bit = 1 << step;
            if ((completedMask & bit) == 0 && StepComplete(step))
                completedMask |= bit;
        }

        // Always display the earliest unfinished activity in the same route.
        currentStep = 0;
        while (currentStep < TotalSteps && (completedMask & (1 << currentStep)) != 0)
            currentStep++;

        if (completedMask != previousMask)
        {
            PlayerPrefs.SetInt(JourneyPlayProgress.Key(gameObject.scene, ProgressKey), completedMask);
            if (IsComplete)
            {
                PlayerPrefs.SetInt(JourneyPlayProgress.Key(gameObject.scene, CompletionKey), 1);
                PlayerPrefs.SetInt(JourneyPlayProgress.Key(gameObject.scene, LegacyKey), 1);
            }
            PlayerPrefs.Save();
        }
        // Completing a later activity must not interrupt the current blink.
        if (currentStep != previousStep)
        {
            blinkStarted = Time.time;
            firstDroneHint = secondDroneHint = null;
        }
    }
    private static bool Recorded(VoiceGoal goal) => goal != null && goal.board != null &&
        goal.board.HasAssessedVerse(goal.board.VerseNumber);
    private JourneyChestQuiz Chest(int number) => orderedChests[number - 1];
    private bool ChestComplete(int number) => Chest(number) != null && Chest(number).Completed;
    private Transform ChestLocation(int number) => Chest(number) != null ? Chest(number).transform : null;
    private JourneyQuranReader Book(int index) => orderedQuranBooks[index];
    private bool BookComplete(int index) => Book(index) != null && Book(index).QuestBookComplete;
    private Transform BookLocation(int index) => Book(index) != null ? Book(index).transform : null;
    private bool HamdInstalled()
    {
        if (hamd == null || hamd.board == null) return false;
        var crystalBoard = hamd.board.GetComponent<JourneyHamdBoard>();
        if (crystalBoard == null) crystalBoard = hamd.board.GetComponentInParent<JourneyHamdBoard>();
        return crystalBoard != null && crystalBoard.IsActivated;
    }
    private static bool Matched(CardGoal goal) => goal != null && goal.puzzle != null && goal.puzzle.IsComplete;
    private bool DroneGoalComplete()
    {
        long total = 0;
        // Ignore duplicate Inspector assignments so one impact cannot count twice.
        if (droneTargets == null) return false;
        for (int i = 0; i < droneTargets.Length; i++)
        {
            var target = droneTargets[i];
            if (target == null) continue;
            bool duplicate = false;
            for (int j = 0; j < i; j++) if (droneTargets[j] == target) { duplicate = true; break; }
            if (!duplicate) total += target.SuccessfulHits;
        }
        return total >= 2;
    }
    private bool StepComplete(int step)
    {
        switch (step)
        {
            case 0: return Recorded(buttonsBoard);
            case 1: return Recorded(buttonsBoard1);
            case 2: return Recorded(buttonsBoard2);
            case 3: return Recorded(buttonsBoard3);
            case 4: return Recorded(buttonsBoard4);
            case 5: return ChestComplete(1);
            case 6: return ChestComplete(2);
            case 7: return ChestComplete(3);
            case 8: return stoneTarget != null && stoneTarget.SuccessfulHits >= 2;
            case 9: return ChestComplete(4);
            case 10: return DroneGoalComplete();
            case 11: return ChestComplete(5);
            case 12: return HamdInstalled();
            case 13: return Matched(matchingCardPack1);
            case 14: return Matched(matchingCardPack2);
            case 15: return Matched(matchingCardPack3);
            case 16: return Matched(matchingCardPack4);
            case 17: return BookComplete(0);
            case 18: return BookComplete(1);
            case 19: return BookComplete(2);
            case 20: return BookComplete(3);
            case 21: return ChestComplete(7);
            case 22: return ChestComplete(6);
            case 23: return ChestComplete(8);
            case 24: return ChestComplete(9);
            case 25: return ChestComplete(10);
            default: return false;
        }
    }

    private void SelectDroneHints()
    {
        // Only minimap positions: these are existing game objects, not changes
        // to the launch or impact implementations.
        firstDroneHint = secondDroneHint = null;
        Vector3 reference = droneLocation != null ? droneLocation.position :
            minimap != null && minimap.followTarget != null ? minimap.followTarget.position : transform.position;
        float firstDistance = float.PositiveInfinity, secondDistance = float.PositiveInfinity;
        foreach (var item in orderedDroneLocations)
        {
            if (item == null || !item.isActiveAndEnabled || item.gameObject.scene != gameObject.scene) continue;
            Transform target = item.transform;
            if (target == firstDroneHint || target == secondDroneHint) continue;
            float distance = (target.position - reference).sqrMagnitude;
            if (distance < firstDistance)
            {
                secondDroneHint = firstDroneHint;
                secondDistance = firstDistance;
                firstDroneHint = target;
                firstDistance = distance;
            }
            else if (distance < secondDistance)
            {
                secondDroneHint = target;
                secondDistance = distance;
            }
        }
    }

    private Transform Location()
    {
        switch (currentStep)
        {
            case 0: return buttonsBoard?.location;
            case 1: return buttonsBoard1?.location;
            case 2: return buttonsBoard2?.location;
            case 3: return buttonsBoard3?.location;
            case 4: return buttonsBoard4?.location;
            case 5: return ChestLocation(1);
            case 6: return ChestLocation(2);
            case 7: return ChestLocation(3);
            case 8: return stoneLocation;
            case 9: return ChestLocation(4);
            case 10: return firstDroneHint != null ? firstDroneHint : droneLocation;
            case 11: return ChestLocation(5);
            case 12: return hamd?.location;
            case 13: return matchingCardPack1?.location;
            case 14: return matchingCardPack2?.location;
            case 15: return matchingCardPack3?.location;
            case 16: return matchingCardPack4?.location;
            case 17: return BookLocation(0);
            case 18: return BookLocation(1);
            case 19: return BookLocation(2);
            case 20: return BookLocation(3);
            case 21: return ChestLocation(7);
            case 22: return ChestLocation(6);
            case 23: return ChestLocation(8);
            case 24: return ChestLocation(9);
            case 25: return ChestLocation(10);
            default: return null;
        }
    }
    private void LateUpdate()
    {
        if (!ready)
        {
            HideHints(); return;
        }
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.25f;
            RefreshCompletedObjectives();
            if (currentStep == 10) SelectDroneHints();
        }
        // Capture Quran completion even while the reading panel suspends the
        // world. Only the visual hints need to be suppressed in that state.
        if (JourneyQuranReader.WorldSuspended)
        {
            HideHints(); return;
        }
        RenderHint(ref graphic, Location(), "Current Quest Hint");
        RenderHint(ref secondGraphic, currentStep == 10 ? secondDroneHint : null, "Second Quest Hint");
        if (currentStep == 10 && graphic != null && secondGraphic != null &&
            graphic.gameObject.activeSelf && secondGraphic.gameObject.activeSelf)
        {
            // Different objects can clamp to almost the same map-edge position.
            // Separate their two blinking icons without changing the map targets.
            Vector2 a = graphic.rectTransform.anchoredPosition;
            Vector2 b = secondGraphic.rectTransform.anchoredPosition;
            float size = Mathf.Max(2f, iconSize);
            if ((b - a).sqrMagnitude < size * size)
            {
                float radius = Mathf.Max(1f, Mathf.Min(minimap.iconRoot.rect.width, minimap.iconRoot.rect.height) * 0.5f - size * 0.6f);
                Vector2 tangent = a.sqrMagnitude > 1f ? new Vector2(-a.y, a.x).normalized : Vector2.right;
                Vector2 offset = tangent * (size * .72f);
                graphic.rectTransform.anchoredPosition = Vector2.ClampMagnitude(a - offset, radius);
                secondGraphic.rectTransform.anchoredPosition = Vector2.ClampMagnitude(b + offset, radius);
            }
        }
    }

    private void RenderHint(ref Image hint, Transform target, string label)
    {
        bool visible = target != null && objectiveSprite != null && minimap != null && minimap.isActiveAndEnabled &&
            minimap.offlineMap != null && minimap.mapImage != null && minimap.iconRoot != null &&
            minimap.iconRoot.gameObject.activeInHierarchy && minimap.followTarget != null &&
            (minimap.menu == null || minimap.menu.IsGameplayActive);
        if (!visible) { if (hint != null) hint.gameObject.SetActive(false); return; }
        if (hint == null)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image));
            hint = go.GetComponent<Image>(); hint.raycastTarget = false; hint.preserveAspect = true;
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = hint.rectTransform.pivot = Vector2.one * 0.5f;
        }
        var rect = hint.rectTransform;
        if (rect.parent != minimap.iconRoot) rect.SetParent(minimap.iconRoot, false);
        rect.SetAsLastSibling();
        float diameter = Mathf.Max(10f, minimap.viewDiameter);
        Vector3 delta = target.position - minimap.followTarget.position;
        Vector2 point = new Vector2(delta.x / diameter * minimap.iconRoot.rect.width, delta.z / diameter * minimap.iconRoot.rect.height);
        float size = Mathf.Max(2f, iconSize);
        float radius = Mathf.Max(1f, Mathf.Min(minimap.iconRoot.rect.width, minimap.iconRoot.rect.height) * 0.5f - size * 0.6f);
        bool on = Mathf.Repeat(Time.time - blinkStarted, Mathf.Max(0.05f, blinkSeconds) * 2f) < Mathf.Max(0.05f, blinkSeconds);
        hint.gameObject.SetActive(on && (keepOnEdge || point.sqrMagnitude <= radius * radius));
        rect.anchoredPosition = keepOnEdge ? Vector2.ClampMagnitude(point, radius) : point;
        rect.sizeDelta = Vector2.one * size;
        hint.sprite = objectiveSprite; hint.color = objectiveColor;
    }
    private void HideHints()
    {
        if (graphic != null) graphic.gameObject.SetActive(false);
        if (secondGraphic != null) secondGraphic.gameObject.SetActive(false);
    }
    private void OnApplicationPause(bool paused)
    {
        if (paused && ready) RefreshCompletedObjectives();
    }
    private void OnApplicationQuit()
    {
        if (ready) RefreshCompletedObjectives();
    }
    private void OnDisable()
    {
        if (ready) RefreshCompletedObjectives();
        HideHints();
    }
    private void OnDestroy()
    {
        if (graphic != null) Destroy(graphic.gameObject);
        if (secondGraphic != null) Destroy(secondGraphic.gameObject);
    }
}
