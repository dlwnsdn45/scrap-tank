using UnityEngine;

public interface IDamageable { void TakeDamage(int dmg); }

public class Enemy : CombatTarget
{
    public int maxHp = 10;
    public float speed = 2f;
    [SerializeField] float facingOffset;
    [HideInInspector] public float nextAttack;
    internal Vector2 knockbackVelocity;
    internal float knockbackRemaining;
    internal WeaponDefinition weapon;
    internal float AttackAt { get; set; }
    internal Vector2 AttackDirection { get; set; }
    int hp;
    int spawnMaxHp;
    internal float DamageMultiplier { get; private set; } = 1f;
    public override bool IsTargetable => isActiveAndEnabled && hp > 0;
    internal float HealthFraction => (float)hp / Mathf.Max(1, spawnMaxHp);
    [SerializeField] ParticleSystem movementDust;
    Vector2 previousPosition;
    [SerializeField] SpriteRenderer weaponVisual;
    Vector3 weaponVisualScale = Vector3.one;

    void Awake()
    {
        if (weaponVisual) weaponVisualScale = weaponVisual.transform.localScale;
    }

    internal void RefreshWeaponVisual()
    {
        var art = weapon != null ? IngameSpriteCatalog.Weapon(weapon.kind) : null;
        if (weaponVisual) weaponVisual.enabled = art != null;
        if (art == null) return;
        art.Apply(weaponVisual, weaponVisualScale);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        previousPosition = transform.position;
        if (!movementDust) return;
        movementDust.Clear();
        CombatParticles.SetEmission(movementDust, false);
        movementDust.Play();
    }

    void LateUpdate()
    {
        Vector2 position = transform.position;
        CombatParticles.SetEmission(movementDust, (position - previousPosition).sqrMagnitude > 0.000001f);
        previousPosition = position;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        CombatParticles.ClearJam(transform);
        if (movementDust)
            movementDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    public void Face(Vector2 direction)
    {
        if (direction.sqrMagnitude < 0.0001f) return;

        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;
        transform.rotation = Quaternion.Euler(0f, 0f, angle + facingOffset);
    }

    public void Init()
        => InitScaled(1f, 1f);

    internal void InitScaled(float healthMultiplier, float damageMultiplier)
    {
        spawnMaxHp = Mathf.Max(1, Mathf.CeilToInt(maxHp * healthMultiplier));
        hp = spawnMaxHp;
        DamageMultiplier = damageMultiplier;
        nextAttack = 0f;
        AttackAt = 0f;
        knockbackRemaining = 0f;
    }

    public override void TakeDamage(int dmg)
    {
        if (hp <= 0 || dmg <= 0) return;
        IngameDamageNumbers.Report(transform.position, Mathf.Min(hp, dmg));
        hp -= dmg;
        if (hp > 0 && EnemyManager.Instance) EnemyManager.Instance.EnemyHitSound(transform.position);
        if (hp <= 0) EnemyManager.Instance.Kill(this);
    }
}
