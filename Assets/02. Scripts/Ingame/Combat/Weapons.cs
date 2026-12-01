using System;
using UnityEngine;

public enum WeaponKind { MachineGun, Shotgun, Flamethrower, Missile, Drill, Mine, Emp, Harpoon }

[Serializable]
public sealed class WeaponDefinition
{
    public WeaponKind kind;
    [Min(1)] public int damage = 4;
    [Min(0.01f)] public float interval = 0.2f;
    [Min(0.01f)] public float range = 10f;
    [Range(0f, 360f)] public float arc = 120f;
    [Min(0.01f)] public float projectileSpeed = 22f;
    [Min(1)] public int pellets = 6;
    [Range(0f, 180f)] public float spread = 30f;
    [Min(0f)] public float homingTurnSpeed = 240f;
    internal bool IsCone => kind is WeaponKind.Flamethrower or WeaponKind.Drill or WeaponKind.Emp;

    internal WeaponDefinition WithDamageMultiplier(float multiplier) => new()
    {
        kind = kind, damage = Mathf.CeilToInt(damage * multiplier), interval = interval,
        range = range, arc = arc, projectileSpeed = projectileSpeed, pellets = pellets,
        spread = spread, homingTurnSpeed = homingTurnSpeed
    };

    public bool Covers(Vector2 offset, Vector2 forward)
    {
        return offset.sqrMagnitude <= range * range &&
            Vector2.Angle(forward, offset) <= arc * 0.5f;
    }
}

[Serializable]
public sealed class WeaponMount
{
    public bool equipped = true;
    public Vector2 localMuzzle = new(0f, 1f);
    public float localAngle;
    public WeaponDefinition weapon = new();
    public int Hp { get; private set; }
    public int MaxHp => weapon == null ? 1 : weapon.kind switch
    {
        WeaponKind.Shotgun => 30, WeaponKind.Flamethrower => 35,
        WeaponKind.Missile => 50, WeaponKind.Drill => 60,
        WeaponKind.MachineGun => 24, WeaponKind.Harpoon => 35, _ => 30
    };
    public void Initialize() => Initialize(1f);

    internal void Initialize(float durability)
    {
        Hp = Mathf.RoundToInt(MaxHp * Mathf.Clamp01(durability));
    }

    public void Damage(int amount)
    {
        Hp = Mathf.Max(0, Hp - amount);
    }

    internal void Repair(float fraction)
    {
        Hp = Mathf.Min(MaxHp, Hp + Mathf.RoundToInt(MaxHp * fraction));
    }
    float nextShot;

    public void Tick(Transform owner, EnemyManager enemies)
    {
        if (!equipped || weapon == null || Hp <= 0 || Time.time < nextShot) return;

        Vector2 origin = owner.TransformPoint(localMuzzle);
        Vector2 forward = owner.rotation * Quaternion.Euler(0f, 0f, localAngle) * Vector3.up;
        CombatTarget target = enemies.FindWeaponTarget(origin, forward, weapon);
        if (!target) return;

        nextShot = Time.time + Mathf.Max(0.01f, weapon.interval);
        enemies.Attack(origin, forward, target.AimPoint(origin) - origin, weapon, false);
    }
}

internal static class WeaponCatalog
{
    internal static string NameOf(WeaponKind kind) => kind switch
    {
        WeaponKind.MachineGun => "기관총", WeaponKind.Shotgun => "산탄총",
        WeaponKind.Flamethrower => "화염방사기", WeaponKind.Missile => "미사일 발사대",
        WeaponKind.Drill => "드릴", WeaponKind.Mine => "지뢰 부설기",
        WeaponKind.Emp => "EMP", WeaponKind.Harpoon => "작살", _ => kind.ToString()
    };

    internal static string ShortName(WeaponKind kind) => kind switch
    {
        WeaponKind.Flamethrower => "화염", WeaponKind.Missile => "미사일", WeaponKind.Mine => "지뢰",
        _ => NameOf(kind)
    };

    internal static string Describe(WeaponMount first, WeaponMount second)
    {
        string name = first?.weapon == null ? "" : NameOf(first.weapon.kind);
        if (second?.weapon != null && second != first)
            name += (name.Length == 0 ? "" : ", ") + NameOf(second.weapon.kind);
        return name;
    }

    internal static WeaponDefinition PlayerWeapon(WeaponKind kind)
    {
        switch (kind)
        {
            case WeaponKind.Shotgun: return Create(kind, 2, 0.9f, 7, 20, 140);
            case WeaponKind.Flamethrower: return Create(kind, 3, 0.2f, 5, 0, 60);
            case WeaponKind.Missile: return Create(kind, 25, 1.8f, 14, 9);
            case WeaponKind.Drill: return Create(kind, 25, 0.5f, 1.4f, 0, 65);
            case WeaponKind.Mine: return Create(kind, 20, 2, 4, 0);
            case WeaponKind.Emp: return Create(kind, 5, 6, 6, 0, 90);
            case WeaponKind.Harpoon: return Create(kind, 10, 4, 9, 18, 60);
            default: return new WeaponDefinition();
        }
    }

    internal static readonly WeaponDefinition[] EnemyLoadouts =
    {
        Create(WeaponKind.MachineGun, 5, 0.55f, 6, 16),
        Create(WeaponKind.Shotgun, 4, 2.5f, 5, 14),
        Create(WeaponKind.Flamethrower, 4, 0.3f, 3, 0, 60),
        Create(WeaponKind.Missile, 12, 3.8f, 11, 7),
        Create(WeaponKind.Drill, 18, 1.4f, 1.4f, 0, 65),
        Create(WeaponKind.Mine, 20, 2, 4, 0),
        Create(WeaponKind.Emp, 5, 6, 6, 0, 90),
        Create(WeaponKind.Harpoon, 10, 4, 9, 18, 60)
    };

    static WeaponDefinition Create(WeaponKind kind, int damage, float interval,
        float range, float speed, float arc = 120)
    {
        return new WeaponDefinition
        {
            kind = kind, damage = damage, interval = interval, range = range,
            projectileSpeed = speed, arc = arc
        };
    }
}

internal sealed class WeaponLayout
{
    static readonly string[] Slots = { "FL", "FR", "RF", "RR", "BR", "BL", "LR", "LF" };
    static readonly int[] AutoOrder = { 0, 1, 2, 7, 3, 6, 4, 5 };
    static readonly int[] PairOrder = { 0, 2, 6, 4 };
    static readonly float[] OpenAt = { 0f, 0f, 0f, 90f, 150f, 150f, 90f, 0f };
    readonly Vector2[] positions;

    WeaponMount[] Mounts { get; }
    internal int SlotCount => Mounts.Length;
    internal WeaponMount MountAt(int index) => Mounts[index];
    internal Transform MountVisual(int index) => visuals[index] && visuals[index].enabled
        ? visuals[index].transform : null;
    internal bool HasDamagedParts => Array.Exists(Mounts, IsDamaged);

    internal void ClearForTutorial()
    {
        if (!SaveTutorialSession.Active) return;
        Array.Clear(Mounts, 0, Mounts.Length);
        RefreshVisuals();
    }

    static bool IsDamaged(WeaponMount mount) =>
        mount != null && mount.equipped && mount.weapon != null && mount.Hp < mount.MaxHp;

    internal void RepairParts()
    {
        for (int i = 0; i < Mounts.Length; i++)
        {
            var mount = Mounts[i];
            if (!IsPrimary(i) || !IsDamaged(mount)) continue;
            mount.Repair(0.4f);
            RefreshVisual(i);
        }
    }
    readonly Transform owner;
    readonly SpriteRenderer[] visuals;
    readonly Vector3[] visualScales;
    readonly Sprite fallbackSprite;
    internal void Tick(EnemyManager enemies)
    {
        for (int i = 0; i < Mounts.Length; i++)
        {
            var mount = Mounts[i];
            if (IsPrimary(i)) mount.Tick(owner, enemies);
        }
    }

    internal WeaponLayout(Transform owner, WeaponMount[] configured, SpriteRenderer[] slotVisuals)
    {
        this.owner = owner;
        visuals = slotVisuals;
        visualScales = new Vector3[visuals.Length];
        fallbackSprite = visuals[0].sprite;
        positions = new Vector2[visuals.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i] = owner.InverseTransformPoint(visuals[i].transform.position);
            visualScales[i] = visuals[i].transform.localScale;
        }
        int count = Mathf.Min(configured?.Length ?? 0, visuals.Length);
        Mounts = new WeaponMount[visuals.Length];
        if (count > 0) Array.Copy(configured, Mounts, count);
        for (int i = 0; i < count; i++)
        {
            if (!IsPrimary(i)) continue;
            var mount = Mounts[i];
            if (i < Slots.Length && mount.weapon != null) PlaceMount(mount, i);
            mount.Initialize();
            RefreshVisual(i);
        }
    }

    internal int FindEmptySlot(WeaponKind kind)
    {
        foreach (int i in kind == WeaponKind.Missile ? PairOrder : AutoOrder)
            if (CanInstall(i, kind) && TargetIsEmpty(kind, i)) return i;
        return -1;
    }

    internal bool IsOpenSlot(int index) => index >= Slots.Length || Mounts[index] != null ||
        (GameTimeManager.Instance ? GameTimeManager.Instance.ElapsedSeconds : 0f) >= OpenAt[index];

    internal static int Partner(WeaponKind kind, int index) =>
        kind == WeaponKind.Missile && index < Slots.Length ? index ^ 1 : -1;

    internal bool TargetIsEmpty(WeaponKind kind, int index)
    {
        int other = Partner(kind, index);
        return Mounts[index] == null && (other < 0 || Mounts[other] == null);
    }

    internal static int ScrapValue(WeaponKind kind) => kind == WeaponKind.Missile ? 6 : 3;

    internal bool CanInstall(int index, WeaponKind kind) => index >= 0 && index < Slots.Length && IsOpenSlot(index) && (kind switch
    {
        WeaponKind.Missile => IsOpenSlot(index ^ 1),
        WeaponKind.Drill => index < 2,
        WeaponKind.Flamethrower => index >= 2,
        WeaponKind.Mine => index >= 3 && index <= 6,
        WeaponKind.Harpoon => index != 4 && index != 5,
        _ => true
    });

    internal bool HasSwapTarget(WeaponKind kind) => Array.Exists(AutoOrder, index => CanInstall(index, kind));

    internal int UnlockTime(int index) => (int)OpenAt[index];

    internal int FindBrokenSlot(Vector2 point)
    {
        int nearest = -1;
        float best = float.PositiveInfinity;
        for (int i = 0; i < Mounts.Length; i++)
        {
            var mount = Mounts[i];
            if (mount?.weapon == null || !mount.equipped || mount.Hp > 0) continue;
            float distance = ((Vector2)SlotPosition(i) - point).sqrMagnitude;
            if (distance >= best) continue;
            nearest = i;
            best = distance;
        }
        return nearest;
    }

    internal bool RepairBroken(int index, float fraction)
    {
        if (index < 0 || index >= Mounts.Length) return false;
        var mount = Mounts[index];
        if (mount?.weapon == null || !mount.equipped || mount.Hp > 0) return false;
        mount.Repair(fraction);
        for (int i = 0; i < Mounts.Length; i++) if (Mounts[i] == mount) RefreshVisual(i);
        return mount.Hp > 0;
    }

    internal bool TryMove(int from, int to)
    {
        if (from < 0 || from >= Slots.Length || to < 0 || to >= Slots.Length) return false;
        var moving = Mounts[from];
        if (moving?.weapon == null || !CanInstall(to, moving.weapon.kind)) return false;
        var displaced = Mounts[to];
        if (moving == displaced) return true;
        int partner = Partner(moving.weapon.kind, to);
        if (partner >= 0 && (displaced != null || Mounts[partner] != null)) return false;
        if (displaced != null && (displaced.weapon == null || displaced.weapon.kind == WeaponKind.Missile ||
            !CanInstall(from, displaced.weapon.kind))) return false;

        for (int i = 0; i < Mounts.Length; i++)
            if (Mounts[i] == moving || (displaced != null && Mounts[i] == displaced)) Mounts[i] = null;
        PlaceMount(moving, to);
        if (displaced != null) PlaceMount(displaced, from);
        RefreshVisuals();
        return true;
    }

    void PlaceMount(WeaponMount mount, int index)
    {
        int other = Partner(mount.weapon.kind, index);
        int primary = other >= 0 ? Mathf.Min(index, other) : index;
        mount.localMuzzle = other >= 0 ? (positions[index] + positions[other]) * .5f : positions[index];
        mount.localAngle = -90f * (primary / 2);
        Mounts[primary] = mount;
        if (other >= 0) Mounts[Mathf.Max(index, other)] = mount;
    }

    internal int Dismantle(int index)
    {
        var mount = Mounts[index];
        if (mount?.weapon == null) return 0;
        RemoveMount(mount);
        return ScrapValue(mount.weapon.kind);
    }

    internal bool TryInstall(int index, WeaponKind kind, float durability, out WeaponMount previous,
        out WeaponMount second)
    {
        previous = second = null;
        if (!CanInstall(index, kind)) return false;
        int other = Partner(kind, index);
        previous = Mounts[index];
        if (other >= 0) second = Mounts[other];
        if (second == previous) second = null;
        if (previous != null) RemoveMount(previous);
        if (second != null) RemoveMount(second);
        var mount = new WeaponMount
        {
            weapon = WeaponCatalog.PlayerWeapon(kind)
        };
        mount.Initialize(durability);
        PlaceMount(mount, index);
        RefreshVisual(other >= 0 ? Mathf.Min(index, other) : index);
        return true;
    }

    void RemoveMount(WeaponMount mount)
    {
        for (int i = 0; i < Mounts.Length; i++)
        {
            if (Mounts[i] != mount) continue;
            Mounts[i] = null;
            RefreshVisual(i);
        }
    }

    internal Vector3 SlotPosition(int index) => owner.TransformPoint(positions[index]);
    internal int FindSwapSlot(WeaponKind kind, Camera camera, Vector2 mouse)
    {
        int nearest = -1;
        Vector2 center = camera.WorldToScreenPoint(owner.position);
        Vector2 cursor = (mouse - center).normalized;
        if (cursor == Vector2.zero) return nearest;
        float best = float.NegativeInfinity;
        for (int i = 0; i < Slots.Length; i++)
        {
            if (!CanInstall(i, kind)) continue;
            Vector3 screen = camera.WorldToScreenPoint(SlotPosition(i));
            float alignment = Vector2.Dot(cursor, ((Vector2)screen - center).normalized);
            if (screen.z <= 0f || alignment <= best) continue;
            nearest = i;
            best = alignment;
        }
        return nearest;
    }

    internal int AbsorbDamage(int damage, Vector2 source)
    {
        Vector2 direction = source - (Vector2)owner.position;
        int index = -1;
        float best = -2f;
        for (int i = 0; i < Mounts.Length; i++)
        {
            var mount = Mounts[i];
            if (mount == null || !mount.equipped || mount.weapon == null) continue;
            Vector2 outward = owner.TransformVector(mount.localMuzzle);
            float alignment = Vector2.Dot(direction.normalized, outward.normalized);
            if (alignment < 0.5f || alignment <= best) continue;
            best = alignment;
            index = i;
        }
        if (index < 0) return damage;
        var part = Mounts[index];
        // Disabled parts stay attached, but no longer protect the chassis.
        if (part.Hp <= 0) return damage;
        part.Damage(damage);
        if (part.Hp == 0 && owner.TryGetComponent<PlayerController>(out var player)) player.PlayVehicleSound(5);
        RefreshVisual(index);
        return Mathf.CeilToInt(damage * 0.3f);
    }

    bool IsPrimary(int index) => Mounts[index] != null && (index == 0 || Mounts[index - 1] != Mounts[index]);

    void RefreshVisuals()
    {
        for (int i = 0; i < Mounts.Length; i++) RefreshVisual(i);
    }

    void RefreshVisual(int index)
    {
        var mount = Mounts[index];
        if (!IsPrimary(index) || !mount.equipped || mount.weapon == null)
        {
            if (visuals[index]) visuals[index].enabled = false;
            return;
        }

        var art = IngameSpriteCatalog.Weapon(mount.weapon.kind);
        var renderer = visuals[index];
        renderer.name = mount.weapon.kind + " Mount";
        renderer.transform.localPosition = new Vector3(mount.localMuzzle.x, mount.localMuzzle.y, -0.15f);
        renderer.sprite = art?.sprite ? art.sprite : fallbackSprite;
        if (art != null) art.ApplyScale(renderer, visualScales[index]);
        else renderer.transform.localScale = visualScales[index];
        renderer.transform.localRotation = Quaternion.Euler(0, 0, mount.localAngle + (art?.angle ?? 0f));
        renderer.color = mount.Hp > 0 ? Color.white : Color.gray;
        renderer.enabled = true;
    }
}

