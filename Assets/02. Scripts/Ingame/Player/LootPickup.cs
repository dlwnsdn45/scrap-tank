using UnityEngine;

public class LootPickup : MonoBehaviour
{
    PlayerController player;
    WeaponKind? part;
    int scrap;
    float expires, availableAt;
    [SerializeField] CircleCollider2D pickupTrigger, outerTrigger;
    [SerializeField] SpriteRenderer visual;

    internal WeaponKind Kind => part.Value;
    internal float Durability { get; private set; }
    internal bool IsAvailable => isActiveAndEnabled && Time.time < expires;
    internal bool CanAutoEquip => IsAvailable && Time.time >= availableAt;
    internal bool TutorialPickup { get; private set; }

    internal bool IsInReach(bool swapping = false) =>
        IsAvailable && player && player.Overlaps(swapping ? outerTrigger : pickupTrigger);

    internal void Collect()
    {
        if (player) player.PlayWorkshopSound(part.HasValue ? "PartPickup" : "ScrapPickup");
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    public static LootPickup Drop(Vector2 position, PlayerController player, int scrap, WeaponKind? part = null,
        float durability = 1f, bool ejected = false)
    {
        Vector3 spawnPosition = new(position.x, position.y, -0.2f);
        var prefab = player ? player.GetPickupPrefab(part.HasValue) : null;
        var pickup = Instantiate(prefab, spawnPosition, Quaternion.identity);
        pickup.name = part.HasValue ? part.Value + " Pickup" : "Scrap Pickup";
        pickup.player = player;
        pickup.TutorialPickup = SaveTutorialSession.Active;
        pickup.part = part;
        if (part.HasValue)
        {
            var art = IngameSpriteCatalog.DropWeapon(part.Value);
            if (art != null)
            {
                art.Apply(pickup.visual);
            }
        }
        pickup.Durability = Mathf.Clamp01(durability);
        pickup.scrap = part.HasValue ? WeaponLayout.ScrapValue(part.Value) : scrap;
        pickup.availableAt = Time.time + (ejected ? 1.5f : 0f);
        // Practice items must not expire while the player is reading a lesson.
        pickup.expires = SaveTutorialSession.Active ? float.PositiveInfinity : Time.time + (part.HasValue ? 30f : 60f);
        if (part.HasValue && player) player.TrackPart(pickup);
        return pickup;
    }

    void Update()
    {
        if (Time.time >= expires)
        {
            if (part.HasValue && scrap > 0) Drop(transform.position, player, scrap);
            Destroy(gameObject);
            return;
        }
        if (part.HasValue || !player || !player.IsAlive || !IngameTutorial.Allows(TutorialAction.Collect)) return;
        if (player.Overlaps(pickupTrigger))
        {
            player.AddScrap(scrap);
            Collect();
        }
        else if (player.Overlaps(outerTrigger))
            transform.position = Vector3.MoveTowards(transform.position,
                new Vector3(player.transform.position.x, player.transform.position.y, transform.position.z),
                8f * Time.deltaTime);
    }

    void OnDestroy()
    {
        if (part.HasValue && player) player.ForgetPart(this);
    }
}

