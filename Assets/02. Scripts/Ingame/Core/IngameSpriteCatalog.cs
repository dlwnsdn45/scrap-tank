using System;
using UnityEngine;

// Use the sprites authored by Unity's texture importer directly.
internal sealed class IngameSpriteCatalog : ScriptableObject
{
    [Serializable]
    internal sealed class Art
    {
        public Sprite sprite;
        public float angle;
        [Min(0f)] public float worldSize;

        internal void Apply(SpriteRenderer renderer, Vector3? authoredScale = null)
        {
            renderer.sprite = sprite;
            renderer.transform.localRotation = Quaternion.Euler(0, 0, angle);
            ApplyScale(renderer, authoredScale ?? renderer.transform.localScale);
        }

        internal void ApplyScale(SpriteRenderer renderer, Vector3 authoredScale)
        {
            if (worldSize <= 0f || !sprite) { renderer.transform.localScale = authoredScale; return; }
            Vector3 parentScale = renderer.transform.parent ? renderer.transform.parent.lossyScale : Vector3.one;
            Vector2 bounds = sprite.bounds.size;
            float side = Mathf.Max(bounds.x * Mathf.Abs(parentScale.x), bounds.y * Mathf.Abs(parentScale.y));
            float scale = worldSize / Mathf.Max(.001f, side);
            renderer.transform.localScale = new Vector3(scale, scale, authoredScale.z);
        }
    }

    [SerializeField] Art gun, rocket, flame, missile, drill, mine, emp, harpoon, boss;
    [SerializeField] Art[] drops = Array.Empty<Art>();
    [SerializeField] Sprite repairArea, repairIcon;
    [SerializeField] Sprite deployedMine;
    static IngameSpriteCatalog instance;
    static IngameSpriteCatalog Instance => instance ? instance : instance = Resources.Load<IngameSpriteCatalog>("IngameSpriteCatalog");

    internal static Art Weapon(WeaponKind kind)
    {
        var catalog = Instance;
        if (!catalog) return null;
        var art = kind switch
        {
            WeaponKind.MachineGun => catalog.gun,
            WeaponKind.Shotgun => catalog.rocket,
            WeaponKind.Flamethrower => catalog.flame,
            WeaponKind.Missile => catalog.missile,
            WeaponKind.Drill => catalog.drill,
            WeaponKind.Mine => catalog.mine,
            WeaponKind.Emp => catalog.emp,
            WeaponKind.Harpoon => catalog.harpoon,
            _ => null
        };
        return art?.sprite ? art : null;
    }

    internal static Art Boss => Instance && Instance.boss?.sprite ? Instance.boss : null;
    internal static Sprite RepairArea => Instance ? Instance.repairArea : null;
    internal static Sprite RepairIcon => Instance ? Instance.repairIcon : null;
    internal static Sprite DeployedMine => Instance ? Instance.deployedMine : null;

    internal static Art DropWeapon(WeaponKind kind)
    {
        var catalog = Instance;
        int index = (int)kind;
        var art = catalog && index >= 0 && index < catalog.drops.Length ? catalog.drops[index] : null;
        return art?.sprite ? art : null;
    }

    void OnDisable()
    {
        if (instance == this) instance = null;
    }
}

