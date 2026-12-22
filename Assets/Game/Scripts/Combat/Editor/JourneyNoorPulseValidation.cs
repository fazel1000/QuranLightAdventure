#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class JourneyNoorPulseValidation
{
    [MenuItem("Quran Kids/Noor Pulse/Validate First Grade")]
    private static void Validate()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.name != JourneyNoorPulse.SceneName)
        { Debug.LogWarning("Open First Grade of Elementary School before validating Noor Pulse."); return; }
        int errors = 0;
        void Need(bool condition, string message) { if (!condition) { errors++; Debug.LogError("Noor Pulse: " + message); } }
        var players = Object.FindObjectsByType<JourneyPlayerCombat>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(item => item.gameObject.scene == scene).ToArray();
        Need(players.Length == 1, "Exactly one JourneyPlayerCombat should be present.");
        var combat = players.FirstOrDefault();
        if (combat)
        {
            Need(combat.player && combat.playerAnimator && combat.attackButton && combat.menu, "Player, Animator, attack Button or Menu reference is missing.");
            Need(combat.playerAnimator && combat.playerAnimator.isHuman, "The player must use a humanoid animator.");
            if (combat.playerAnimator && combat.playerAnimator.isHuman)
                Need(combat.playerAnimator.GetBoneTransform(HumanBodyBones.RightHand) && combat.playerAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm),
                    "The active player rig is missing right-hand bones.");
            Need(combat.attackButton && combat.attackButton.GetComponentInParent<Canvas>(true), "Attack Button must be under a Canvas.");
        }
        var radial = Object.FindObjectsByType<JourneyRadialMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(item => item.gameObject.scene == scene);
        Need(radial && radial.menuRoot, "Radial menu or menu root not assigned.");
        if (radial && combat && radial.items.Count + (combat.startingStarBalls > 0 ? 1 : 0) + 1 > radial.slotCount)
            Debug.LogWarning("Noor Pulse: the radial menu will use dynamic slot expansion.");
        var enemies = Object.FindObjectsByType<JourneySkeletonEnemy>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(enemy => enemy.gameObject.scene == scene).ToArray();
        Need(enemies.Length > 0, "No existing game enemy health component found.");
        Need(enemies.Any(e => e.GetComponent<JourneyEmberwing>()), "Emberwing health component not found.");
        Need(enemies.Any(e => e.name.IndexOf("Treestor", System.StringComparison.OrdinalIgnoreCase) >= 0), "Treestor Guard health component not found.");
        Need(enemies.Any(e => e.name.IndexOf("Skeleton", System.StringComparison.OrdinalIgnoreCase) >= 0), "Skeleton health component not found.");
        if (combat)
            Need(enemies.All(e => e.playerCombat == combat), "At least one enemy has no matching Player Combat reference.");
        Need(Resources.Load<Sprite>("JourneyNoorPulseIcon"), "Icon could not be loaded as a Sprite.");
        Need(Resources.Load<Shader>("JourneyNoorCrystal"), "Crystal shader missing.");
        Need(Resources.Load<Shader>("JourneyNoorLightTrail"), "Light trail shader missing.");
        foreach (var clip in new[] {"JourneyNoorEquip", "JourneyNoorPulseSound", "JourneyNoorContact", "JourneyNoorCharge"})
            Need(Resources.Load<AudioClip>(clip), "Audio clip missing: " + clip);
        if (errors == 0) Debug.Log("Noor Pulse: scene and resources validated. " + enemies.Length + " game enemies. Enter Play Mode for action verification.");
        else Debug.LogError("Noor Pulse: validation found " + errors + " issue(s).");
    }
}
#endif
