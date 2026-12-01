#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

// Real-scene checks; never saves the scene or changes tutorial save data.
[InitializeOnLoad]
public static class DustStormValidation
{
    const string Pending = "DustStormValidation.Pending";
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static IEnumerator checks;
    static int frames, assertions;
    static DustStormValidation() => EditorApplication.playModeStateChanged += StateChanged;

    [MenuItem("Tools/Scrap Tank/Validate Dust Storm")]
    public static void Run()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        SessionState.SetInt(Pending + ".Options", (int)EditorSettings.enterPlayModeOptions);
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.None;
        SessionState.SetInt(Pending + ".Exit", 1);
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene("Assets/00. Scenes/Ingame.unity");
        EditorApplication.isPlaying = true;
    }
    static void StateChanged(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Pending, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            frames = assertions = 0;
            checks = null;
            EditorApplication.update += Tick;
        }
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)SessionState.GetInt(Pending + ".Options", 0);
            SessionState.SetBool(Pending, false);
            if (Application.isBatchMode) EditorApplication.Exit(SessionState.GetInt(Pending + ".Exit", 1));
        }
    }
    static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || ++frames < 20) return;
        try
        {
            checks ??= Check();
            if (checks.MoveNext()) return;
            Debug.Log($"DUST STORM VALIDATION PASSED ({assertions} assertions)");
            SessionState.SetInt(Pending + ".Exit", 0);
        }
        catch (Exception error) { Debug.LogError("DUST STORM VALIDATION FAILED: " + error); }
        EditorApplication.update -= Tick;
        Time.timeScale = 1f;
        EditorApplication.isPlaying = false;
    }
    static IEnumerator Check()
    {
        Require(!DustStormEffect.IsWarning(114.99f) && DustStormEffect.IsWarning(115f), "Warning begins at 1:55");
        Require(!DustStormEffect.IsActive(119.99f) && DustStormEffect.IsActive(120f), "Storm begins at 2:00");
        Require(DustStormEffect.IsActive(179.99f) && !DustStormEffect.IsActive(180f), "Alarm ends at 3:00");
        Near(DustStormEffect.ClearRadiusAt(120f), 20f, "Entry starts at 20m");
        Near(DustStormEffect.ClearRadiusAt(121f), 13f, "Entry midpoint");
        Near(DustStormEffect.ClearRadiusAt(122f), 6f, "Entry reaches 6m in two seconds");
        Near(DustStormEffect.ClearRadiusAt(181f), 13f, "Exit midpoint");
        Near(DustStormEffect.StrengthAt(182f), 0f, "Fade ends at 3:02");
        Near(DustStormEffect.OpacityAt(140f, 6f), 0f, "Inside 6m is clear");
        Near(DustStormEffect.OpacityAt(140f, 7.5f), .425f, "6–9m density ramp");
        Near(DustStormEffect.OpacityAt(140f, 9f), .85f, "Maximum density at 9m");
        Near(DustStormEffect.OpacityAt(140f, 90f), .85f, "Far opacity stays capped");

        typeof(SaveTutorialSession).GetField("dismissedForEntry", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
        var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        var clock = GameTimeManager.Instance;
        Require(player && clock, "Scene clock and player exist");
        yield return null;
        Time.timeScale = 0f;
        var effect = UnityEngine.Object.FindAnyObjectByType<DustStormEffect>();
        Require(effect, "Clock automatically attached the storm");
        var surface = effect.GetComponent<MeshRenderer>();
        Require(surface && surface.sharedMaterial, "Storm surface was created");
        var material = surface.sharedMaterial;
        Require(material.GetTexture("_DirtTex") && material.GetTexture("_CloudTex"), "Both cloud textures are bound");
        SetTime(clock, 114f);
        yield return null;
        Require(!surface.enabled, "Storm is hidden before its warning");
        SetTime(clock, 140f);
        yield return null;
        yield return null;
        Require(surface.enabled, "Storm is rendered during the alarm");
        Near(material.GetFloat("_ClearRadius"), 6f, "Live shader clear radius");
        Near(material.GetFloat("_Strength"), 1f, "Live shader full density");
        Require(!ShaderUtil.ShaderHasError(material.shader), "Storm shader compiled");
        var root = player.GetComponent<IngameUIBinder>().GetType().GetField("root", Fields)
            .GetValue(player.GetComponent<IngameUIBinder>()) as VisualElement;
        Require(root != null, "HUD is bound");
        Require(root.Q<Label>("boss-name").text.Contains("분진 폭풍"), "Alarm occupies boss panel");
        Require(root.Q<Label>("next-event").text.Contains("분진 폭풍"), "Timer shows storm countdown");
        Near(root.Q("boss-fill").style.width.value.value, 100f * 40f / 60f, "Alarm bar tracks the remaining 40 seconds");
        SetTime(clock, 140.5f);
        yield return null;
        Near(material.GetFloat("_StormTime"), 20.5f, "Wind follows gameplay time");
        Vector3 originalPosition = player.transform.position;
        float originalCenter = material.GetVector("_PlayerPosition").x;
        player.transform.position += Vector3.right * 2f;
        Physics2D.SyncTransforms();
        yield return null;
        Near(material.GetVector("_PlayerPosition").x, originalCenter, "Paused clear area stays still");
        Time.timeScale = 1f;
        for (int i = 0; i < 5; i++) yield return null;
        Time.timeScale = 0f;
        float followingCenter = material.GetVector("_PlayerPosition").x;
        Require(followingCenter > originalCenter && followingCenter < player.transform.position.x,
            "Clear area moves toward the car gradually without snapping");
        Vector2 at30 = Vector2.zero, at60 = Vector2.zero;
        for (int i = 0; i < 30; i++) at30 = DustStormEffect.FollowCenter(at30, Vector2.right * 10f, 5f, 1f / 30f);
        for (int i = 0; i < 60; i++) at60 = DustStormEffect.FollowCenter(at60, Vector2.right * 10f, 5f, 1f / 60f);
        Near(at30.x, at60.x, "Follow response is independent of frame rate");
        player.transform.position = originalPosition;
        Physics2D.SyncTransforms();
        SetTime(clock, 140f);
        yield return null;
        var manager = EnemyManager.Instance;
        Require(manager, "Projectile manager exists");
        for (int i = 0; i < 4; i++)
        {
            typeof(EnemyManager).GetMethod("Spawn", Fields).Invoke(manager, null);
            var enemy = manager.ActiveEnemies[manager.ActiveEnemies.Count - 1];
            enemy.transform.position = originalPosition + new Vector3(9f + i, i - 2f);
        }
        var carrier = manager.ActiveEnemies[manager.ActiveEnemies.Count - 1];
        carrier.weapon = new WeaponDefinition { kind = WeaponKind.MachineGun };
        carrier.AttackAt = Time.time + 10f;
        carrier.AttackDirection = Vector2.left;
        LootPickup.Drop((Vector2)originalPosition + new Vector2(-9f, -2f), player, 0, WeaponKind.MachineGun);
        manager.Projectiles.Fire((Vector2)originalPosition + new Vector2(8f, 2f), Vector2.left,
            new WeaponDefinition { kind = WeaponKind.MachineGun }, true);
        manager.Projectiles.Fire((Vector2)originalPosition + new Vector2(10f, -3f), Vector2.left,
            new WeaponDefinition { kind = WeaponKind.Mine }, true);
        var shots = (IEnumerable)typeof(ProjectilePool).GetField("active", Fields).GetValue(manager.Projectiles);
        foreach (var shot in shots)
        {
            var bullet = (LineRenderer)shot.GetType().GetField("Visual").GetValue(shot);
            var mine = (SpriteRenderer)shot.GetType().GetField("MineVisual").GetValue(shot);
            Require(bullet.sortingOrder > surface.sortingOrder, "Live bullet sorts above dust");
            Require(mine.sortingOrder > surface.sortingOrder, "Live mine sorts above dust");
        }
        yield return null;
        float frozen = clock.ElapsedSeconds;
        float wind = material.GetFloat("_StormTime");
        player.SetPauseOpen(true);
        yield return null;
        yield return null;
        Near(clock.ElapsedSeconds, frozen, "Pause freezes alarm countdown");
        Near(material.GetFloat("_StormTime"), wind, "Pause freezes wind movement");
        player.SetPauseOpen(false);
        player.SetAssemblyOpen(true);
        yield return null;
        yield return null;
        Near(clock.ElapsedSeconds, frozen, "Assembly freezes alarm countdown");
        player.SetAssemblyOpen(false);
        var output = Path.Combine(Application.dataPath, "02. Scripts/Ingame/.codex/validation");
        Directory.CreateDirectory(output);
        ScreenCapture.CaptureScreenshot(Path.Combine(output, "dust-storm-active.png"));
        for (int i = 0; i < 5; i++) yield return null;
        // Fixed game-time steps also give a reproducible visual preview of passing gusts.
        for (int frame = 0; frame < 12; frame++)
        {
            SetTime(clock, 140f + frame * .25f);
            yield return null;
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(output, $"dust-wind-{frame:00}.png"));
            yield return null;
            yield return null;
        }
        // Capture the repair card and authored area artwork near their real triggers.
        if (RepairZone.ActiveZones.Count > 0)
        {
            var zone = RepairZone.ActiveZones[0];
            var camera = Camera.main;
            var follow = camera.GetComponent<CameraFollow>();
            Vector3 cameraPosition = camera.transform.position;
            if (follow) follow.enabled = false;
            var collider = player.BodyCollider;
            Vector3 centerOffset = collider.bounds.center - player.transform.position;
            player.transform.position = zone.transform.position + Vector3.right * (1.75f + collider.bounds.extents.x) - centerOffset;
            camera.transform.position = new Vector3(zone.transform.position.x, zone.transform.position.y, cameraPosition.z);
            Physics2D.SyncTransforms();
            SetTime(clock, 140f);
            yield return null;
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "repair-station-ui.png"));
            for (int i = 0; i < 4; i++) yield return null;
            player.transform.position = originalPosition;
            camera.transform.position = cameraPosition;
            if (follow) follow.enabled = true;
        }
        SetTime(clock, 181f);
        yield return null;
        Near(material.GetFloat("_ClearRadius"), 13f, "Live exit widens clear area");
        SetTime(clock, 182f);
        yield return null;
        Require(!surface.enabled, "Surface hidden after exit transition");
        Require(surface.sortingOrder < DustStormEffect.HazardOrder, "Projectiles sort above dust");
        var panel = UnityEngine.Object.FindAnyObjectByType<PanelRenderer>();
        Require(panel && panel.sortingOrder > surface.sortingOrder, "HUD and warning meshes sort above dust");
        // Exercise the two previously covered buttons using the live tutorial canvas.
        var tutorial = (IngameTutorial)typeof(IngameUIBinder).GetField("tutorial", Fields)
            .GetValue(player.GetComponent<IngameUIBinder>());
        var dismissed = typeof(SaveTutorialSession).GetField("dismissedForEntry", BindingFlags.Static | BindingFlags.NonPublic);
        dismissed.SetValue(null, false);
        typeof(IngameTutorial).GetField("started", Fields).SetValue(tutorial, true);
        player.SetPauseOpen(true);
        foreach (var step in new[] { TutorialStep.SettingsOpen, TutorialStep.PauseClose })
        {
            typeof(IngameTutorial).GetField("<CurrentStep>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, step);
            typeof(IngameTutorial).GetMethod("BeginStep", Fields).Invoke(tutorial, null);
            for (int i = 0; i < 5; i++) yield return null;
            var button = root.Q<Button>(step == TutorialStep.SettingsOpen ? "pause-settings" : "pause-resume");
            var guide = root.Q("tutorial-guide");
            Require(button.enabledInHierarchy, step + " button remains enabled");
            Require(!guide.worldBound.Overlaps(button.worldBound), step + " explanation does not cover the button");
            Require(root.Q("tutorial-focus").resolvedStyle.display == DisplayStyle.None, "Rectangular focus decoration is hidden");
            Require(root.Q("tutorial-dim").resolvedStyle.display == DisplayStyle.None, "Rectangular dim overlays are hidden");
            ScreenCapture.CaptureScreenshot(Path.Combine(output, step == TutorialStep.SettingsOpen
                ? "tutorial-settings-clear.png" : "tutorial-resume-clear.png"));
            for (int i = 0; i < 4; i++) yield return null;
        }
        dismissed.SetValue(null, true);
        player.SetPauseOpen(false);
        yield return null;
        yield return null;
        // Draw the production repair HUD at a fixed progress without synthesizing keys.
        var binder = player.GetComponent<IngameUIBinder>();
        binder.enabled = false;
        var repairPart = typeof(PlayerController).GetField("fieldRepairPart", Fields);
        var repairElapsed = typeof(PlayerController).GetField("fieldRepairElapsed", Fields);
        repairPart.SetValue(player, new WeaponMount { weapon = new WeaponDefinition() });
        float duration = (float)typeof(PlayerController).GetField("fieldRepairDuration", Fields).GetValue(player);
        repairElapsed.SetValue(player, duration * .62f);
        typeof(IngameUIBinder).GetMethod("DrawFieldRepair", Fields).Invoke(binder, null);
        repairPart.SetValue(player, null);
        repairElapsed.SetValue(player, 0f);
        for (int i = 0; i < 3; i++) yield return null;
        var repairPanel = root.Q("field-repair-hud");
        var repairTrack = root.Q("field-repair-track");
        var repairFill = root.Q("field-repair-fill");
        Require(repairPanel.resolvedStyle.display != DisplayStyle.None, "Repair panel is visible");
        Require(root.Q<Label>("field-repair-percent").text == "62%", "Repair progress is readable as a percentage");
        Require(repairPanel.worldBound.Contains(repairTrack.worldBound.min) &&
            repairPanel.worldBound.Contains(repairTrack.worldBound.max), "Gauge stays inside the repair card");
        Require(repairFill.worldBound.width > 0f && repairFill.worldBound.width < repairTrack.worldBound.width,
            "Repair fill follows partial progress");
        ScreenCapture.CaptureScreenshot(Path.Combine(output, "field-repair-ui.png"));
        for (int i = 0; i < 4; i++) yield return null;
    }
    static void SetTime(GameTimeManager clock, float time) => typeof(GameTimeManager)
        .GetField("<ElapsedSeconds>k__BackingField", Fields).SetValue(clock, time);
    static void Near(float actual, float expected, string message) => Require(Mathf.Abs(actual - expected) < .001f, message);
    static void Require(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }
}
#endif
