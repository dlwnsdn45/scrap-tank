using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using System.Collections.Generic;

// Shared gameplay colors and viewport scaling. Screen structure and styling live in IngameUI.uxml.
internal static class IngameUIStyle
{
    internal static readonly Color Ink = new Color32(61, 57, 45, 255);
    internal static readonly Color Panel = new Color32(46, 90, 82, 255);
    internal static readonly Color Raised = new Color32(71, 117, 103, 255);
    internal static readonly Color Dark = new Color32(33, 64, 59, 255);
    internal static readonly Color Text = new Color32(244, 233, 198, 255);
    internal static readonly Color Muted = new Color32(204, 222, 202, 255);
    internal static readonly Color Gold = new Color32(255, 214, 45, 255);
    internal static readonly Color Teal = new Color32(0, 195, 177, 255);
    internal static readonly Color Red = new Color32(255, 151, 108, 255);

    internal static void WeaponIcon(VisualElement slot, string name, Sprite sprite)
    {
        var icon = slot.Q(name);
        if (icon == null) return;
        icon.style.backgroundImage = sprite ? new StyleBackground(sprite) : new StyleBackground(StyleKeyword.None);
    }

    internal static void Fit(VisualElement overlay, VisualElement card, float width, float height,
        float padding = 0f, float minScale = .01f)
    {
        if (overlay.panel == null) return;
        float w = overlay.layout.width, h = overlay.layout.height;
        if (!float.IsFinite(w) || !float.IsFinite(h) || w <= 0 || h <= 0) return;
        float scale = Mathf.Min((w - padding) / width, (h - padding) / height);
        card.style.scale = new Scale(Vector3.one * Mathf.Max(minScale, scale));
    }

    internal static void Show(VisualElement element, bool show) =>
        element.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

    internal static void Border(VisualElement element, Color color, float width)
    {
        var style = element.style;
        style.borderLeftColor = style.borderRightColor = style.borderTopColor = style.borderBottomColor = color;
        style.borderLeftWidth = style.borderRightWidth = style.borderTopWidth = style.borderBottomWidth = width;
    }

    internal static bool LoadScene(string path)
    {
        if (!Application.CanStreamedLevelBeLoaded(path)) { Debug.LogWarning("Scene is not in the build list: " + path); return false; }
        Time.timeScale = 1;
        SceneManager.LoadScene(path); return true;
    }
}

internal static class IngamePreferences
{
    const string Prefix = "Ingame.UI.";
    internal static float Shake => PlayerPrefs.GetFloat(Prefix + "Shake", 1);
    internal static bool LowFlash => PlayerPrefs.GetInt(Prefix + "LowFlash", 0) != 0;
    internal static float Volume => PlayerPrefs.GetFloat(Prefix + "Volume", AudioListener.volume);
    internal static bool HitStop => PlayerPrefs.GetInt(Prefix + "HitStop", 1) != 0;
    internal static bool DamageNumbers => PlayerPrefs.GetInt(Prefix + "DamageNumbers", 0) != 0;
    internal static void SetVolume(float value) { AudioListener.volume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(Prefix + "Volume", AudioListener.volume); PlayerPrefs.Save(); }
    internal static void SetHitStop(bool value) { PlayerPrefs.SetInt(Prefix + "HitStop", value ? 1 : 0); PlayerPrefs.Save(); }
    internal static void SetDamageNumbers(bool value) { PlayerPrefs.SetInt(Prefix + "DamageNumbers", value ? 1 : 0); PlayerPrefs.Save(); }
    internal static void SetShake(float value) { PlayerPrefs.SetFloat(Prefix + "Shake", value); PlayerPrefs.Save(); }
    internal static void SetLowFlash(bool value) { PlayerPrefs.SetInt(Prefix + "LowFlash", value ? 1 : 0); PlayerPrefs.Save(); }
}

internal static class IngameDamageNumbers
{
    internal readonly struct Entry
    {
        internal readonly Vector3 Position;
        internal readonly int Damage;
        internal readonly float Time;
        internal readonly bool Player;
        internal Entry(Vector3 position, int damage, bool player)
        { Position = position; Damage = damage; Player = player; Time = UnityEngine.Time.time; }
    }
    internal static readonly List<Entry> Active = new();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => Active.Clear();
    internal static void Report(Vector3 position, int damage, bool player = false)
    {
        if (!IngamePreferences.DamageNumbers || damage <= 0) return;
        if (Active.Count >= 48) Active.RemoveAt(0);
        Active.Add(new Entry(position, damage, player));
    }
}

internal static class IngameAudio
{
    internal static float Volume(int channel = 2)
    {
        if (PlayerPrefs.GetInt("Title.Sound.0.Muted", 0) == 1 ||
            PlayerPrefs.GetInt($"Title.Sound.{channel}.Muted", 0) == 1) return 0f;
        return Mathf.Clamp01(PlayerPrefs.GetFloat("Title.Sound.0.Volume", 1f)) *
            Mathf.Clamp01(PlayerPrefs.GetFloat($"Title.Sound.{channel}.Volume", .7f));
    }

    internal static void Stop(IEnumerable<AudioSource> sources)
    {
        foreach (var source in sources) if (source) source.Stop();
    }
}

internal static class CombatParticles
{
    static readonly Dictionary<string, ParticleSystem> prefabs = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => prefabs.Clear();

    internal static ParticleSystem GetPrefab(string name)
    {
        if (prefabs.TryGetValue(name, out var prefab)) return prefab;
        prefab = Resources.Load<ParticleSystem>("Particles/" + name);
        if (prefab) prefabs[name] = prefab;
        else Debug.LogWarning($"Particle prefab '{name}' is missing from Resources/Particles.");
        return prefab;
    }

    internal static void SetEmission(ParticleSystem particles, bool enabled)
    {
        if (!particles) return;
        var emission = particles.emission;
        emission.enabled = enabled;
    }

    internal static void Play(string name, Vector2 position, Vector2 direction, Transform follow = null,
        float range = 0f, float arc = 0f)
    {
        var prefab = GetPrefab(name);
        if (!prefab) return;
        Quaternion rotation = Quaternion.LookRotation(Vector3.forward, direction == Vector2.zero ? Vector3.up : (Vector3)direction);
        var effect = Object.Instantiate(prefab, new Vector3(position.x, position.y, -0.4f), rotation, follow);
        if (name == "Flame" && range > 0f)
        {
            var main = effect.main;
            main.startLifetime = 0.6f;
            main.startSpeed = range / 0.6f;
            var shape = effect.shape;
            shape.angle = arc * 0.5f;
        }
        if (name == "EmpWave" && range > 0f)
        {
            var main = effect.main;
            main.startSpeed = range / 0.45f;
            var shape = effect.shape;
            shape.arc = arc;
            shape.rotation = new Vector3(0f, 0f, 90f - arc * 0.5f);
        }
        effect.Play(true);
    }

    internal static void Jam(Transform target)
    {
        var existing = target.Find("EmpSparks(Clone)");
        if (existing)
        {
            var particles = existing.GetComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.Play(true);
            return;
        }
        Play("EmpSparks", target.position, Vector2.up, target);
    }

    internal static void ClearJam(Transform target)
    {
        var existing = target.Find("EmpSparks(Clone)");
        if (existing) Object.Destroy(existing.gameObject);
    }
}

