using UnityEngine;

public class LootPickup : MonoBehaviour
{
    PlayerController player;
    WeaponKind? part;
    int scrap;
    float expires, availableAt;
    [SerializeField] CircleCollider2D pickupTrigger, outerTrigger;
    [SerializeField] SpriteRenderer visual;
    [Header("Pickup presentation")]
    [SerializeField, Min(0f)] float hoverHeight = .32f;
    [SerializeField, Min(0f)] float bobAmplitude = .18f;
    [SerializeField, Min(0f)] float bobFrequency = .7f;
    Vector3 visualOrigin;
    Vector2 shadowSize;
    float bobPhase, bobTime, shadowOffset;
    bool presentationReady;
    SpriteRenderer groundShadow;
    static Sprite shadowSprite;

    void Start() => InitializePresentation();

    void InitializePresentation()
    {
        if (presentationReady) return;
        if (!visual) visual = GetComponentInChildren<SpriteRenderer>();
        if (!visual) return;
        // Keep the pickup root and its colliders on the ground, including root-renderer prefabs.
        if (visual.transform == transform)
        {
            var child = new GameObject("Floating visual");
            child.layer = gameObject.layer;
            child.transform.SetParent(transform, false);
            var renderer = child.AddComponent<SpriteRenderer>();
            renderer.sprite = visual.sprite;
            renderer.sharedMaterial = visual.sharedMaterial;
            renderer.color = visual.color;
            renderer.flipX = visual.flipX;
            renderer.flipY = visual.flipY;
            renderer.sortingLayerID = visual.sortingLayerID;
            renderer.sortingOrder = visual.sortingOrder;
            visual.enabled = false;
            visual = renderer;
        }
        visualOrigin = visual.transform.localPosition;
        bobPhase = Random.Range(0f, Mathf.PI * 2f);
        // Old instances may retain zero values after a script reload.
        if (hoverHeight <= 0f) hoverHeight = .32f;
        if (bobAmplitude <= 0f) bobAmplitude = .18f;
        if (bobFrequency <= 0f) bobFrequency = .7f;
        if (!shadowSprite)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = "Pickup shadow";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var offset = new Vector2((x + .5f) / size * 2f - 1f, (y + .5f) / size * 2f - 1f);
                    float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - offset.sqrMagnitude) * 2f));
                    pixels[y * size + x] = new Color(.06f, .035f, .02f, alpha);
                }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            shadowSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size);
            shadowSprite.name = "Pickup shadow";
        }
        // Reuse an existing child when entering play with domain reload disabled.
        var shadowTransform = transform.Find("Ground shadow");
        if (shadowTransform && !shadowTransform.GetComponent<SpriteRenderer>())
        {
            Destroy(shadowTransform.gameObject);
            shadowTransform = null;
        }
        if (!shadowTransform)
        {
            var shadowObject = new GameObject("Ground shadow");
            shadowObject.layer = gameObject.layer;
            shadowObject.transform.SetParent(transform, false);
            shadowTransform = shadowObject.transform;
            groundShadow = shadowObject.AddComponent<SpriteRenderer>();
        }
        else groundShadow = shadowTransform.GetComponent<SpriteRenderer>();
        groundShadow.sprite = shadowSprite;
        groundShadow.sortingLayerID = visual.sortingLayerID;
        groundShadow.sortingOrder = visual.sortingOrder - 1;
        float width = Mathf.Max(.35f, visual.bounds.size.x * .85f);
        shadowSize = new Vector2(width, Mathf.Max(.16f, width * .28f));
        // Anchor the ellipse at the bottom of the art so large drops cannot cover it.
        shadowOffset = visual.bounds.min.y - visual.transform.position.y;
        presentationReady = true;
    }

    void LateUpdate()
    {
        // Start is not called again on pickups already alive during script recompilation.
        if (!presentationReady || !groundShadow) { presentationReady = false; InitializePresentation(); }
        if (!presentationReady) return;
        bobTime += Time.deltaTime;
        float wave = .5f + .5f * Mathf.Sin(bobPhase + bobTime * bobFrequency * Mathf.PI * 2f);
        Vector3 groundPosition = visual.transform.parent.TransformPoint(visualOrigin);
        float height = Mathf.Max(0f, hoverHeight + (wave * 2f - 1f) * bobAmplitude);
        visual.transform.position = groundPosition + Vector3.up * height;
        groundShadow.transform.position = groundPosition + new Vector3(0f, shadowOffset, .01f);
        float spread = Mathf.Lerp(1.05f, .85f, wave);
        Vector3 parentScale = transform.lossyScale;
        groundShadow.transform.localScale = new Vector3(
            shadowSize.x * spread / Mathf.Max(.001f, Mathf.Abs(parentScale.x)),
            shadowSize.y * spread / Mathf.Max(.001f, Mathf.Abs(parentScale.y)), 1f);
        groundShadow.color = new Color(1f, 1f, 1f, Mathf.Lerp(.6f, .45f, wave));
    }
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


