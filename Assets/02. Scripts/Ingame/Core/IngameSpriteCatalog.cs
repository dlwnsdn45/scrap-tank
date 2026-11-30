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

        internal void Apply(SpriteRenderer renderer)
        {
            renderer.sprite = sprite;
            renderer.transform.localRotation = Quaternion.Euler(0, 0, angle);
        }
    }

    [SerializeField] Art gun, rocket, flame, missile, drill, boss;
    [SerializeField] Art[] drops = Array.Empty<Art>();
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
            _ => null
        };
        return art?.sprite ? art : null;
    }

    internal static Art Boss => Instance && Instance.boss?.sprite ? Instance.boss : null;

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

