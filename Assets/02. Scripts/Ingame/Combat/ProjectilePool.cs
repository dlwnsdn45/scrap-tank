using System.Collections.Generic;
using UnityEngine;

internal sealed class ProjectilePool
{
    internal const float MineTriggerRadius = 1f;
    const float MineArmDelay = 0.45f;
    sealed class Shot
    {
        public LineRenderer Visual;
        public SpriteRenderer MineVisual;
        public Vector2 Position;
        public Vector2 Direction;
        public float Speed;
        public float Remaining;
        public int Damage;
        public bool Hostile;
        public WeaponKind Kind;
        public Vector2 Origin;
        public float MineAge;
        public float HomingTurnSpeed;
        public CombatTarget Target;
        public uint TargetVersion;
    }

    readonly List<Shot> active = new();
    readonly Stack<Shot> free = new();
    readonly List<RaycastHit2D> hits = new();
    readonly Transform parent;
    readonly LineRenderer prefab;
    readonly Material material;
    readonly MaterialPropertyBlock projectileProperties = new();
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    internal void GetArmedHostileMines(List<Vector2> positions)
    {
        positions.Clear();
        foreach (var shot in active)
            if (shot.Hostile && shot.Kind == WeaponKind.Mine && shot.MineAge >= MineArmDelay)
                positions.Add(shot.Position);
    }

    public ProjectilePool(Transform parent, LineRenderer prefab)
    {
        this.parent = parent;
        this.prefab = prefab;
        material = prefab.sharedMaterial;
    }

    public void Fire(Vector2 origin, Vector2 direction, WeaponDefinition weapon, bool hostile)
    {
        if (direction.sqrMagnitude == 0f) return;
        Shot shot = free.Count > 0 ? free.Pop() : Create();
        shot.Position = origin;
        shot.Direction = direction.normalized;
        shot.Speed = Mathf.Max(0.01f, weapon.projectileSpeed);
        shot.Remaining = weapon.range;
        shot.Damage = weapon.damage;
        shot.Hostile = hostile;
        shot.Kind = weapon.kind;
        shot.Origin = origin;
        shot.MineAge = 0f;
        shot.HomingTurnSpeed = weapon.homingTurnSpeed;
        shot.Target = null;
        shot.TargetVersion = 0;
        if (shot.Kind == WeaponKind.Missile && !hostile)
            AcquireTarget(shot);
        Color color = hostile ? Color.red : Color.yellow;
        if (shot.Kind == WeaponKind.Missile) color = new Color(1f, 0.5f, 0f);
        if (shot.Kind == WeaponKind.Harpoon) color = Color.cyan;
        shot.Visual.startColor = shot.Visual.endColor = color;
        if (material && shot.Kind != WeaponKind.Mine)
        {
            var emission = Color.Lerp(color, Color.white, 0.28f) * 4f;
            emission.a = 1f;
            projectileProperties.SetColor(EmissionColor, emission);
            shot.Visual.SetPropertyBlock(projectileProperties);
        }
        shot.Visual.widthMultiplier = shot.Kind == WeaponKind.Mine || shot.Kind == WeaponKind.Missile
            ? 0.16f : 0.07f;
        bool isMine = shot.Kind == WeaponKind.Mine;
        shot.Visual.enabled = !isMine;
        shot.MineVisual.enabled = isMine;
        if (isMine)
        {
            var sprite = IngameSpriteCatalog.DeployedMine;
            if (sprite)
            {
                shot.MineVisual.sprite = sprite;
                shot.MineVisual.transform.localRotation = Quaternion.identity;
                // The former placeholder used a tiny scale. Size the authored mine in world units.
                Vector2 size = sprite.bounds.size;
                float scale = .85f / Mathf.Max(.01f, Mathf.Max(size.x, size.y));
                shot.MineVisual.transform.localScale = Vector3.one * scale;
            }
            shot.MineVisual.transform.position = new Vector3(origin.x, origin.y, -0.1f);
        }
        Draw(shot);
        shot.Visual.gameObject.SetActive(true);
        active.Add(shot);
    }

    public void Tick(float deltaTime, LayerMask obstacles)
    {
        var filter = new ContactFilter2D { useTriggers = true };
        for (int i = active.Count - 1; i >= 0; i--)
        {
            Shot shot = active[i];
            if (shot.Kind == WeaponKind.Mine)
            {
                shot.MineAge += deltaTime;
                if (shot.MineAge >= 8f ||
                    (shot.MineAge >= MineArmDelay && EnemyManager.Instance.TryDetonateMine(
                        shot.Position, shot.Damage, shot.Hostile)))
                    Recycle(i, shot);
                continue;
            }
            if (shot.Kind == WeaponKind.Missile) SteerMissile(shot, deltaTime);
            float step = Mathf.Min(shot.Remaining, shot.Speed * deltaTime);
            Physics2D.Raycast(shot.Position, shot.Direction, filter, hits, step);
            bool stopped = false;
            foreach (var hit in hits)
            {
                if (hit.collider.isTrigger &&
                    (hit.collider.GetComponentInParent<LootPickup>() || hit.collider.GetComponentInParent<RepairZone>() ||
                     (BossEncounterController.Instance && BossEncounterController.Instance.IsExitCollider(hit.collider))))
                    continue;
                IDamageable target = shot.Hostile
                    ? (IDamageable)hit.collider.GetComponentInParent<PlayerController>()
                    : hit.collider.GetComponentInParent<CombatTarget>();
                bool obstacle = (obstacles.value & (1 << hit.collider.gameObject.layer)) != 0 &&
                    !hit.collider.GetComponentInParent<PlayerController>() &&
                    !hit.collider.GetComponentInParent<CombatTarget>();
                if (target == null && !obstacle) continue;
                Impact(shot, hit.point, target);
                stopped = true;
                break;
            }

            shot.Position += shot.Direction * step;
            shot.Remaining -= step;
            if (stopped || shot.Remaining <= 0f)
                Recycle(i, shot);
            else Draw(shot);
        }
    }

    static void Impact(Shot shot, Vector2 point, IDamageable target)
    {
        var manager = EnemyManager.Instance;
        if (target != null || shot.Kind != WeaponKind.Missile) manager.WeaponImpact(shot.Kind, point);
        CombatParticles.Play("Impact", point, -shot.Direction);
        if (shot.Kind == WeaponKind.Missile) manager.Blast(point, 1.6f, shot.Damage, shot.Hostile);
        else if (target is PlayerController player) player.TakeDamage(shot.Damage, shot.Position - shot.Direction);
        else if (target is CombatTarget combatTarget) combatTarget.TakeDamage(new DamageHit(shot.Damage, shot.Origin, point));
        else target?.TakeDamage(shot.Damage);
        if (shot.Kind == WeaponKind.Harpoon && target != null) manager.Pull(target, shot.Origin);
    }

    void Recycle(int index, Shot shot)
    {
        shot.Target = null;
        active.RemoveAt(index);
        shot.Visual.gameObject.SetActive(false);
        free.Push(shot);
    }

    void AcquireTarget(Shot shot)
    {
        var manager = EnemyManager.Instance;
        shot.Target = manager ? manager.FindMissileTarget(shot.Position, shot.Direction, shot.Remaining) : null;
        shot.TargetVersion = shot.Target ? shot.Target.ActivationVersion : 0;
    }

    void SteerMissile(Shot shot, float deltaTime)
    {
        Vector2 aim;
        if (shot.Hostile)
        {
            var player = EnemyManager.Instance ? EnemyManager.Instance.Player : null;
            if (!player || !player.IsAlive) return;
            aim = player.transform.position;
        }
        else
        {
            if (!shot.Target || !shot.Target.IsTargetable || shot.Target.ActivationVersion != shot.TargetVersion)
                AcquireTarget(shot);
            if (!shot.Target) return;
            aim = shot.Target.AimPoint(shot.Position);
        }
        Vector2 offset = aim - shot.Position;
        if (offset.sqrMagnitude < 0.0001f) return;
        float turn = Mathf.Clamp(Vector2.SignedAngle(shot.Direction, offset),
            -shot.HomingTurnSpeed * deltaTime, shot.HomingTurnSpeed * deltaTime);
        shot.Direction = (Vector2)(Quaternion.Euler(0f, 0f, turn) * shot.Direction);
        shot.Direction.Normalize();
    }

    Shot Create()
    {
        var visual = Object.Instantiate(prefab, parent, false);
        var mine = visual.GetComponentInChildren<SpriteRenderer>(true);
        // Bullets and mines remain readable above the dust storm.
        visual.sortingOrder = Mathf.Max(visual.sortingOrder, DustStormEffect.HazardOrder);
        if (mine) mine.sortingOrder = Mathf.Max(mine.sortingOrder, DustStormEffect.HazardOrder);
        return new Shot { Visual = visual, MineVisual = mine };
    }

    static void Draw(Shot shot)
    {
        if (shot.Kind == WeaponKind.Mine) return;
        shot.Visual.SetPosition(0, shot.Position);
        shot.Visual.SetPosition(1, shot.Position - shot.Direction * 0.22f);
    }

}
