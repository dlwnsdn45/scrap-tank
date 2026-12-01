using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class RepairZone : MonoBehaviour
{
    internal const float OuterRadius = 2f;
    internal const float InnerRadius = 1.5f;
    const float HoldDuration = 1f;
    const float RelocationDelay = 45f;
    static readonly Vector2[] Destinations =
    {
        new(-30f, 30f), new(30f, 30f), new(-30f, -30f), new(30f, -30f), Vector2.zero
    };
    internal static readonly List<RepairZone> ActiveZones = new();

    [SerializeField] PlayerController player;
    float heldTime, readyAt;
    float noticeUntil;
    string notice;
    uint lastDamageVersion;
    bool wasPressed, holding;
    CameraFollow map;
    [SerializeField] CircleCollider2D outerTrigger, innerTrigger;
    [SerializeField, Tooltip("Keep below vehicle sorting orders so the station is drawn on the ground.")]
    int rangeSortingOrder = -2;
    readonly List<SpriteRenderer> rangeVisuals = new();

    public int ScrapCost => player ? player.RepairCost : 12;
    internal bool TutorialZone { get; set; }
    internal bool AvailableInSession => !SaveTutorialSession.Active || TutorialZone;
    internal float Progress => Mathf.Clamp01(heldTime / HoldDuration);
    internal string Notice => Time.unscaledTime < noticeUntil ? notice : null;
    public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);
    public bool IsInRange => player && player.IsAlive && player.Overlaps(innerTrigger);
    public bool CanRepair => isActiveAndEnabled && AvailableInSession && IsInRange && CooldownRemaining <= 0f &&
        player.NeedsRepair && player.Scrap >= ScrapCost;

    void OnEnable()
    {
        ActiveZones.Add(this);
        RefreshRangeVisibility();
    }

    void Start()
    {
        if (!player) player = FindAnyObjectByType<PlayerController>();
        var camera = Camera.main;
        if (camera) map = camera.GetComponent<CameraFollow>();
        BuildRangeVisuals();
        RefreshRangeVisibility();
    }

    void BuildRangeVisuals()
    {
        var sprite = IngameSpriteCatalog.RepairArea;
        if (!sprite) return;
        // Keep collider dimensions intact; only replace the old solid green marker.
        var oldMarker = GetComponent<SpriteRenderer>();
        if (oldMarker) oldMarker.enabled = false;
        // The texture already has a translucent fill; retain its bright outline.
        AddRangeVisual("Approach range", outerTrigger, sprite, .72f);
        AddRangeVisual("Repair range", innerTrigger, sprite, 1f);
        var iconSprite = IngameSpriteCatalog.RepairIcon;
        if (iconSprite)
        {
            var icon = new GameObject("Repair station icon").AddComponent<SpriteRenderer>();
            icon.transform.SetParent(transform, false);
            icon.transform.localPosition = new Vector3(0f, 0f, -.1f);
            float size = .8f / Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.x));
            icon.transform.localScale = Vector3.one * (size / Mathf.Max(iconSprite.bounds.size.x, iconSprite.bounds.size.y));
            icon.sprite = iconSprite;
            icon.sortingOrder = rangeSortingOrder + 1;
            rangeVisuals.Add(icon);
        }
    }

    void AddRangeVisual(string name, CircleCollider2D trigger, Sprite sprite, float alpha)
    {
        if (!trigger) return;
        var visual = new GameObject(name).AddComponent<SpriteRenderer>();
        visual.transform.SetParent(trigger.transform, false);
        visual.transform.localPosition = new Vector3(trigger.offset.x, trigger.offset.y, -.05f);
        visual.transform.localScale = new Vector3(trigger.radius * 2f / sprite.bounds.size.x,
            trigger.radius * 2f / sprite.bounds.size.y, 1f);
        visual.sprite = sprite;
        visual.color = new Color(1f, 1f, 1f, alpha);
        visual.sortingOrder = rangeSortingOrder;
        rangeVisuals.Add(visual);
    }

    void RefreshRangeVisibility()
    {
        bool visible = isActiveAndEnabled && AvailableInSession;
        foreach (var visual in rangeVisuals) if (visual) visual.enabled = visible;
    }

    internal float DistanceSquared(Vector2 position) => ((Vector2)transform.position - position).sqrMagnitude;

    internal static RepairZone FindNearest(PlayerController controller)
    {
        RepairZone nearest = null;
        float best = float.PositiveInfinity;
        foreach (var zone in ActiveZones)
        {
            if (!zone.AvailableInSession) continue;
            if (zone.player != controller || !controller.Overlaps(zone.outerTrigger)) continue;
            float distance = zone.DistanceSquared(controller.transform.position);
            if (distance > best || (nearest && distance == best)) continue;
            best = distance;
            nearest = zone;
        }
        return nearest;
    }

    void LateUpdate()
    {
        RefreshRangeVisibility();
        if (!AvailableInSession) return;
        if (readyAt > 0f && CooldownRemaining <= 0f)
        {
            Relocate();
            readyAt = 0f;
        }

        bool pressed = player && player.IsInteractHeld;
        if (pressed && !wasPressed && CooldownRemaining <= 0f && FindNearest(player) == this)
        {
            holding = true;
            lastDamageVersion = player.DamageVersion;
        }
        wasPressed = pressed;
        if (!holding) return;
        if (!pressed)
        {
            StopHolding();
            return;
        }
        if (heldTime > 0f && player.DamageVersion != lastDamageVersion)
        {
            StopHolding();
            ShowNotice("피격으로 수리가 취소되었습니다");
            return;
        }

        if (!IsInRange) return;
        lastDamageVersion = player.DamageVersion;
        heldTime += Time.deltaTime;
        player.RefreshRepairSound();
        if (heldTime < HoldDuration) return;
        StopHolding();
        if (player.Scrap < ScrapCost) ShowNotice($"고철 부족 필요 {ScrapCost}");
        else if (!player.NeedsRepair) ShowNotice("차체와 무기의 내구도가 가득 찼습니다");
        else if (CanRepair && player.TryRepair(ScrapCost))
        {
            readyAt = Time.time + RelocationDelay;
            ShowNotice($"수리 완료 다음 비용 {ScrapCost}", true);
        }
    }

    void ShowNotice(string message, bool success = false)
    {
        if (!success && player) player.PlayWorkshopSound("ActionDenied");
        notice = message;
        noticeUntil = Time.unscaledTime + 2f;
    }

    void StopHolding()
    {
        if (holding && player) player.StopRepairSound();
        holding = false;
        heldTime = 0f;
    }

    void Relocate()
    {
        int start = Random.Range(0, Destinations.Length);
        for (int i = 0; i < Destinations.Length; i++)
        {
            Vector3 target = Destinations[(start + i) % Destinations.Length];
            target.z = transform.position.z;
            if (map) target = map.ClampToMap(target, Vector2.one * OuterRadius);
            if (DistanceSquared(target) < 0.01f) continue;
            if (ActiveZones.Exists(zone => zone != this && zone.DistanceSquared(target) < 0.01f)) continue;
            transform.position = target;
            break;
        }
    }

    void OnDisable()
    {
        ActiveZones.Remove(this);
        RefreshRangeVisibility();
        StopHolding();
        wasPressed = false;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, OuterRadius);
        Gizmos.DrawWireSphere(transform.position, InnerRadius);
    }
}

