using System.Collections.Generic;
using UnityEngine;

public sealed partial class CrusherBossController
{
    [Header("Eruption falling debris")]
    [SerializeField, Min(.1f)] float debrisFallDuration = .95f;
    [SerializeField, Min(2f)] float debrisFallHeight = 9f;
    [SerializeField, Range(64, 1024)] int maxFallingDebris = 1024;
    [SerializeField, Min(1f)] float debrisSpacing = 2.5f;
    [SerializeField, Range(0f, .5f)] float debrisStartStagger = .22f;

    sealed class FallingDebris
    {
        public Transform Root;
        public MeshRenderer Body, Outline;
        public LineRenderer Trail, Shadow;
        public Vector2 Landing;
        public float Size, Spin, StartDelay;
    }

    readonly List<FallingDebris> fallingDebris = new();
    readonly System.Random debrisOrderRandom = new();
    Mesh debrisMesh;
    Material debrisMaterial;
    int fallingDebrisCount;

    void PrepareFallingDebris()
    {
        HideFallingDebris();
        var prefab = CombatParticles.GetPrefab("Impact");
        var source = prefab ? prefab.GetComponent<ParticleSystemRenderer>() : null;
        if (!source || !source.sharedMaterial || EruptionAreas.Count == 0) return;
        if (!debrisMesh) debrisMesh = CreateDebrisMesh();
        if (!debrisMaterial)
        {
            var shader = Resources.Load<Shader>("FallingDebris");
            if (shader) debrisMaterial = new Material(shader) { name = "Falling rock (runtime)" };
        }

        // Cover every stripe in world space. If the map is large, widen spacing uniformly
        // instead of dropping later stripes or clipping the layout to the current camera.
        float spacing = Mathf.Max(1f, debrisSpacing);
        int budget = Mathf.Max(64, maxFallingDebris, EruptionAreas.Count);
        while (CountDebrisCells(spacing) > budget) spacing *= 1.15f;
        foreach (var area in EruptionAreas)
        {
            int columns = Mathf.Max(1, Mathf.CeilToInt(area.width / spacing));
            int rows = Mathf.Max(1, Mathf.CeilToInt(area.height / spacing));
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    int index = fallingDebrisCount++;
                    var debris = index < fallingDebris.Count ? fallingDebris[index] : CreateFallingDebris(source.sharedMaterial);
                    debris.Landing = new Vector2(Mathf.Lerp(area.xMin, area.xMax, (x + .5f) / columns),
                        Mathf.Lerp(area.yMin, area.yMax, (y + .5f) / rows));
                    // Stable variation avoids consuming the combat pattern's random sequence.
                    debris.Size = 1.25f + (index * .618034f % 1f) * .5f;
                    debris.Spin = (index % 2 == 0 ? 1f : -1f) * (160f + index % 5 * 35f);
                    debris.StartDelay = (float)debrisOrderRandom.NextDouble() * debrisStartStagger;
                    debris.Root.gameObject.SetActive(true);
                    debris.Body.enabled = debris.Trail.enabled = false;
                    if (debris.Outline) debris.Outline.enabled = false;
                    debris.Shadow.enabled = true;
                    DrawDebrisShadow(debris, .4f, .55f);
                }
        }
        if (combatDust)
        {
            var main = combatDust.main;
            main.maxParticles = Mathf.Max(main.maxParticles, fallingDebrisCount * 5 + 64);
        }
    }

    int CountDebrisCells(float spacing)
    {
        int count = 0;
        foreach (var area in EruptionAreas)
            count += Mathf.Max(1, Mathf.CeilToInt(area.width / spacing)) *
                Mathf.Max(1, Mathf.CeilToInt(area.height / spacing));
        return count;
    }

    FallingDebris CreateFallingDebris(Material material)
    {
        var root = new GameObject("Eruption falling scrap");
        root.transform.SetParent(transform, false);
        root.AddComponent<MeshFilter>().sharedMesh = debrisMesh;
        var debris = new FallingDebris { Root = root.transform, Body = root.AddComponent<MeshRenderer>() };
        debris.Body.sharedMaterial = debrisMaterial ? debrisMaterial : material;
        debris.Body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        debris.Body.receiveShadows = false;
        debris.Body.sortingLayerID = bossVisual ? bossVisual.sortingLayerID : 0;
        debris.Body.sortingOrder = (bossVisual ? bossVisual.sortingOrder : 2) + 8;
        if (debrisMaterial)
        {
            var outline = new GameObject("Rock outline");
            outline.transform.SetParent(root.transform, false);
            outline.transform.localScale = Vector3.one * 1.13f;
            outline.AddComponent<MeshFilter>().sharedMesh = debrisMesh;
            var edge = outline.AddComponent<MeshRenderer>();
            edge.sharedMaterial = debrisMaterial;
            edge.sortingLayerID = debris.Body.sortingLayerID;
            edge.sortingOrder = debris.Body.sortingOrder - 1;
            edge.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_TintColor", new Color(.08f, .07f, .06f, 1f));
            edge.SetPropertyBlock(tint);
            // The outline follows the body's enabled state through its own renderer reference.
            debris.Outline = edge;
        }
        debris.Trail = CreateDebrisLine(root.transform, "Fall streak", material, debris.Body.sortingOrder - 1);
        debris.Trail.positionCount = 2;
        debris.Trail.startWidth = .22f;
        debris.Trail.endWidth = .015f;
        debris.Trail.startColor = new Color(1f, .58f, .22f, .85f);
        debris.Trail.endColor = new Color(1f, .3f, .08f, 0f);
        debris.Shadow = CreateDebrisLine(root.transform, "Landing shadow", material,
            (bossVisual ? bossVisual.sortingOrder : 2) - 1);
        debris.Shadow.loop = true;
        debris.Shadow.positionCount = 16;
        debris.Shadow.widthMultiplier = .12f;
        fallingDebris.Add(debris);
        return debris;
    }

    LineRenderer CreateDebrisLine(Transform parent, string name, Material material, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.sortingLayerID = bossVisual ? bossVisual.sortingLayerID : 0;
        line.sortingOrder = order;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    void UpdateFallingDebris(bool finished)
    {
        bool impacted = State == BossState.Erupt;
        if (finished || (State != BossState.EruptReady && !impacted)) { HideFallingDebris(); return; }
        // Arrive before the physics transition so the last rendered rock cannot pop into a distant impact.
        float settleTime = Mathf.Min(.08f, eruptReadyDuration * .15f);
        float duration = Mathf.Min(debrisFallDuration, Mathf.Max(.01f, eruptReadyDuration - settleTime));
        float remaining = Mathf.Max(0f, eruptReadyDuration - stateElapsed);
        // Falling direction is independent of the boss heading and the warning stripe's orientation.
        Vector2 sky = Vector2.up;
        for (int i = 0; i < fallingDebrisCount; i++)
        {
            var debris = fallingDebris[i];
            // Randomize the start order each wave while retaining the shared impact deadline.
            float fallDuration = Mathf.Max(.01f, duration - Mathf.Min(debris.StartDelay, duration * .45f));
            float progress = impacted ? 1f : Mathf.Clamp01(1f - (remaining - settleTime) / fallDuration);
            bool visible = impacted || remaining <= fallDuration + settleTime;
            debris.Body.enabled = visible;
            if (debris.Outline) debris.Outline.enabled = visible;
            debris.Trail.enabled = visible && progress < 1f;
            // The final visible descent and the impact use the same fixed landing coordinate.
            Vector2 position = new(debris.Landing.x,
                debris.Landing.y + debrisFallHeight * (1f - progress * progress));
            debris.Root.SetPositionAndRotation(new Vector3(position.x, position.y, -.4f),
                Quaternion.Euler(0f, 0f, progress * debris.Spin));
            float impactProgress = impacted ? Mathf.Clamp01(stateElapsed / Mathf.Max(.01f, eruptDuration)) : 0f;
            debris.Root.localScale = Vector3.one * (debris.Size * Mathf.Lerp(1f, .65f, impactProgress));
            debris.Trail.SetPosition(0, new Vector3(position.x, position.y, -.49f));
            Vector2 tail = position + sky * Mathf.Lerp(.4f, 2.4f, progress);
            debris.Trail.SetPosition(1, new Vector3(tail.x, tail.y, -.49f));
            DrawDebrisShadow(debris, Mathf.Lerp(.4f, .75f, progress),
                Mathf.Lerp(.55f, .9f, progress) * (1f - impactProgress));
        }
    }

    static void DrawDebrisShadow(FallingDebris debris, float radius, float alpha)
    {
        debris.Shadow.startColor = debris.Shadow.endColor = new Color(1f, .68f, .23f, alpha);
        for (int i = 0; i < 16; i++)
        {
            float angle = i * Mathf.PI * 2f / 16f;
            debris.Shadow.SetPosition(i, new Vector3(debris.Landing.x + Mathf.Cos(angle) * radius,
                debris.Landing.y + Mathf.Sin(angle) * radius * .6f, -.4f));
        }
    }

    void ImpactFallingDebris()
    {
        if (fallingDebrisCount == 0) EmitEruptionDust();
        for (int i = 0; i < fallingDebrisCount; i++)
        {
            var debris = fallingDebris[i];
            EmitDust(debris.Landing, Vector2.zero, 5, 1.25f);
            CombatParticles.Play("Impact", debris.Landing, Vector2.up);
        }
        if (fallingDebrisCount > 0) ShakeFeedback(.2f, .16f);
        // Keep the landed rocks at the exact dust/spark coordinates through the impact state.
        UpdateFallingDebris(false);
    }

    void HideFallingDebris()
    {
        foreach (var debris in fallingDebris)
            if (debris.Root) debris.Root.gameObject.SetActive(false);
        fallingDebrisCount = 0;
    }

    static Mesh CreateDebrisMesh()
    {
        var mesh = new Mesh { name = "Falling scrap facets" };
        mesh.vertices = new[] { new Vector3(-.42f, -.3f), new Vector3(.15f, -.5f),
            new Vector3(.45f, .08f), new Vector3(.22f, .43f), new Vector3(-.3f, .35f), Vector3.zero };
        mesh.triangles = new[] { 0, 1, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 0, 5 };
        mesh.colors = new[] { new Color(.4f, .38f, .34f), new Color(.57f, .52f, .44f),
            new Color(.95f, .84f, .65f), new Color(.88f, .86f, .77f),
            new Color(.52f, .51f, .46f), new Color(.82f, .77f, .65f) };
        mesh.uv = new Vector2[6];
        mesh.RecalculateBounds();
        return mesh;
    }

    void OnDestroy()
    {
        if (debrisMesh) Destroy(debrisMesh);
        if (debrisMaterial) Destroy(debrisMaterial);
    }
}
