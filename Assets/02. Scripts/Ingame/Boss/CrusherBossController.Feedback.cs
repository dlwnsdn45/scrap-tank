using UnityEngine;

public sealed partial class CrusherBossController
{
    [Header("Hit feedback")]
    [SerializeField, Min(0f)] float hitFlashDuration = .065f;
    [SerializeField, Min(.01f)] float hitEffectInterval = .12f;
    [SerializeField, Min(.05f)] float chargeDustSpacing = .45f;
    Material normalMaterial, flashMaterial;
    ParticleSystem combatDust;
    CameraFollow feedbackCamera;
    float flashRemaining, nextHitEffectAt, nextWeakEffectAt, dustTravel;
    bool flashing;

    void InitializeFeedback()
    {
        if (!bossVisual) bossVisual = GetComponentInChildren<SpriteRenderer>();
        if (bossVisual) normalMaterial = bossVisual.sharedMaterial;
        flashMaterial = Resources.Load<Material>("PlayerHitFlash");
        var prefab = CombatParticles.GetPrefab("Dust");
        if (!prefab) return;
        // One persistent emitter per boss; particles remain in world space as it turns and charges.
        combatDust = Instantiate(prefab, transform);
        combatDust.name = "Boss combat dust";
        combatDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = combatDust.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.useUnscaledTime = false;
        main.maxParticles = 320;
        main.stopAction = ParticleSystemStopAction.None;
        CombatParticles.SetEmission(combatDust, false);
        var shape = combatDust.shape;
        shape.enabled = false;
        var renderer = combatDust.GetComponent<ParticleSystemRenderer>();
        if (renderer && bossVisual)
        {
            renderer.sortingLayerID = bossVisual.sortingLayerID;
            renderer.sortingOrder = bossVisual.sortingOrder - 1;
        }
        combatDust.Play();
    }

    void UpdateHitFeedback()
    {
        if (!flashing || Time.timeScale <= 0f) return;
        flashRemaining -= Time.deltaTime;
        if (flashRemaining <= 0f) ClearHitFeedback();
    }

    void ClearHitFeedback()
    {
        if (flashing && bossVisual) bossVisual.sharedMaterial = normalMaterial;
        flashing = false;
        flashRemaining = 0f;
    }

    void PlayHitFeedback(DamageHit hit, bool weakHit)
    {
        // Separate budgets let a weak-point strike read immediately during sustained fire.
        if (Time.time < (weakHit ? nextWeakEffectAt : nextHitEffectAt)) return;
        nextHitEffectAt = Time.time + hitEffectInterval;
        if (weakHit) nextWeakEffectAt = Time.time + hitEffectInterval;
        if (bossVisual && flashMaterial && hitFlashDuration > 0f)
        {
            bossVisual.sharedMaterial = flashMaterial;
            flashing = true;
            flashRemaining = hitFlashDuration * (weakHit ? 1.5f : 1f);
        }

        Vector2 center = transform.TransformPoint(hitbox.offset);
        Vector2 outward = hit.Point - center;
        if (outward.sqrMagnitude < .001f) outward = hit.Source - center;
        if (outward.sqrMagnitude < .001f) outward = transform.up;
        outward.Normalize();
        // Area attacks can supply the center; move their feedback onto the armor surface.
        Vector2 point = hitbox.ClosestPoint(center + outward * (BodySize.magnitude + 1f));
        CombatParticles.Play("Impact", point, outward);
        EmitDust(point, outward * (weakHit ? 2.6f : 1.5f), weakHit ? 12 : 5, weakHit ? .9f : .5f);
        if (weakHit) ShakeFeedback(.12f, .1f);
    }

    void ShakeFeedback(float strength, float duration)
    {
        if (!feedbackCamera && Camera.main) feedbackCamera = Camera.main.GetComponent<CameraFollow>();
        if (feedbackCamera) feedbackCamera.Shake(strength, duration);
    }

    void EmitDust(Vector2 position, Vector2 velocity, int count, float size)
    {
        if (!combatDust) return;
        if (!combatDust.isPlaying) combatDust.Play();
        for (int i = 0; i < count; i++)
        {
            Vector2 spread = Random.insideUnitCircle;
            var particle = new ParticleSystem.EmitParams
            {
                position = new Vector3(position.x + spread.x * size * .3f,
                    position.y + spread.y * size * .3f, -.35f),
                velocity = velocity + spread * size * 1.4f,
                startLifetime = Random.Range(.35f, .75f),
                startSize = Random.Range(size * .65f, size * 1.25f),
                rotation = Random.Range(0f, 360f),
                startColor = new Color(.66f, .52f, .36f, .48f)
            };
            combatDust.Emit(particle, 1);
        }
    }

    void EmitChargeDust(Vector2 from, Vector2 to)
    {
        float distance = Vector2.Distance(from, to);
        if (distance <= .0001f) return;
        float spacing = Mathf.Max(.05f, chargeDustSpacing);
        float first = spacing - dustTravel;
        // Interpolate both tracks along the step so fast charges leave a continuous trail.
        for (float d = first; d <= distance; d += spacing)
        {
            Vector2 rear = Vector2.Lerp(from, to, d / distance) +
                (Vector2)transform.TransformVector(hitbox.offset) - chargeDirection * BodySize.y * .4f;
            Vector2 side = (Vector2)transform.right * BodySize.x * .43f;
            EmitDust(rear + side, -chargeDirection * 1.3f, 2, .75f);
            EmitDust(rear - side, -chargeDirection * 1.3f, 2, .75f);
        }
        dustTravel = (dustTravel + distance) % spacing;
    }

    void ChargeImpactFeedback()
    {
        Vector2 front = (Vector2)transform.TransformPoint(hitbox.offset) + chargeDirection * BodySize.y * .5f;
        EmitDust(front, -chargeDirection * 2f, 28, 1.25f);
        CombatParticles.Play("Impact", front, -chargeDirection);
        ShakeFeedback(.24f, .18f);
    }

    void EmitEruptionDust()
    {
        // Sample only the active warning stripes, with a fixed budget even on large maps.
        int perArea = Mathf.Max(1, 96 / Mathf.Max(1, EruptionAreas.Count));
        foreach (var area in EruptionAreas)
        {
            int count = Mathf.Clamp(Mathf.CeilToInt(area.width * area.height / 9f), 1, perArea);
            for (int i = 0; i < count; i++)
                EmitDust(new Vector2(Random.Range(area.xMin, area.xMax), Random.Range(area.yMin, area.yMax)),
                    Vector2.zero, 3, 1.1f);
        }
    }
}
