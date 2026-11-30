using UnityEngine;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class TitleBackgroundController : MonoBehaviour
{
    [Header("타이틀 리소스")]
    [SerializeField] private Texture2D groundTexture;
    [SerializeField] private Sprite tankSprite;
    [SerializeField] private Texture2D dustTexture;
    [SerializeField] private Texture2D trackTexture;
    [Header("클릭 발사")]
    [SerializeField] private Texture2D muzzleTexture;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private TitleAudioController titleAudio;
    [SerializeField, Min(0.1f)] private float fireInterval = 0.5f;
    [SerializeField, Min(0f)] private float recoilDistance = 14f;
    [Header("주행 연출")]
    [SerializeField, Min(0f)] private float scrollSpeed = 95f;
    [SerializeField, Range(0f, 5f)] private float shakeAmount = 1.5f;
    [Header("연속 클릭 이스터에그")]
    [SerializeField, Min(2)] private int rapidClickCount = 12;
    [SerializeField, Min(0.1f)] private float rapidClickWindow = 1f;
    private readonly Queue<float> rapidClicks = new Queue<float>();
    private float crashAge = -1f;
    private int crashCount;
    private KonamiExplosionController screenExplosion;
    private RawImage explosion, smoke;
    private Image tankImage;
    public bool IsCrashed => crashAge >= 0f;

    private RectTransform root, stage, tank;
    private readonly RawImage[] ground = new RawImage[2];
    private readonly RawImage[] dust = new RawImage[12];
    private readonly RawImage[] tracks = new RawImage[16];
    private Vector2 previousSize;
    private float distance, elapsed;
    private RawImage muzzle;
    private float lastShot = -100f;
    private TitleScrapController scrap;
    private TitleMagnetController magnet;
    private float magnetAt = -1f;
    private int shotCount;

    // 기존 메뉴 뒤에 배경과 주행 오브젝트 구성
    private void Awake()
    {
        scrap = GetComponent<TitleScrapController>();
        magnet = GetComponent<TitleMagnetController>();
        screenExplosion = GetComponent<KonamiExplosionController>();
        root = new GameObject("Title Background", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(transform, false);
        root.SetAsFirstSibling();
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.sizeDelta = Vector2.zero;
        for (int i = 0; i < ground.Length; i++)
        {
            ground[i] = Picture("Ground " + i, root, groundTexture);
            ground[i].color = new Color(0.72f, 0.66f, 0.54f);
            ground[i].uvRect = new Rect(0, i == 0 ? 0 : 1, 1, i == 0 ? 1 : -1);
        }
        stage = new GameObject("Driving Effects", typeof(RectTransform)).GetComponent<RectTransform>();
        stage.SetParent(root, false);
        stage.sizeDelta = new Vector2(1920, 1080);
        for (int i = 0; i < tracks.Length; i++) tracks[i] = Picture("Track " + i, stage, trackTexture);
        for (int i = 0; i < dust.Length; i++) dust[i] = Picture("Dust " + i, stage, dustTexture);
        tankImage = new GameObject("Tank", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
        tank = tankImage.rectTransform;
        tank.SetParent(stage, false);
        tank.sizeDelta = new Vector2(620, 1290);
        tankImage.sprite = tankSprite;
        tankImage.preserveAspect = true;
        tankImage.raycastTarget = true;
        var trigger = tank.gameObject.AddComponent<EventTrigger>();
        var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        click.callback.AddListener(data =>
        {
            if (data is PointerEventData pointer && pointer.button == PointerEventData.InputButton.Left) Fire();
        });
        trigger.triggers.Add(click);
        muzzle = Picture("Muzzle Flash", tank, muzzleTexture);
        muzzle.rectTransform.pivot = new Vector2(0.5f, 0.2f);
        muzzle.rectTransform.anchoredPosition = new Vector2(0, tank.sizeDelta.y * 0.5f - 13f);
        muzzle.rectTransform.sizeDelta = Vector2.one * 110f;
        muzzle.enabled = false;
        explosion = Picture("Tank Explosion", stage, muzzleTexture);
        smoke = Picture("Tank Smoke", stage, dustTexture);
        explosion.enabled = smoke.enabled = false;

        Layout();
    }

    // 패널과 씬 전환 중 발사 차단
    private void Fire()
    {
        if (!isActiveAndEnabled || !Application.isFocused ||
            (settingsPanel != null && settingsPanel.activeInHierarchy) ||
            ScrapSceneTransition.IsTransitioning || SceneFadeController.IsTransitioning ||
            TitleMagnetController.IsPlaying || KonamiExplosionController.IsPlaying || magnetAt >= 0f || IsCrashed) return;
        // 발사 대기시간의 클릭도 과열 판정에는 포함
        while (rapidClicks.Count > 0 && Time.unscaledTime - rapidClicks.Peek() > rapidClickWindow) rapidClicks.Dequeue();
        rapidClicks.Enqueue(Time.unscaledTime);
        if (rapidClicks.Count >= Mathf.Max(2, rapidClickCount))
        {
            rapidClicks.Clear();
            crashAge = 0f;
            crashCount++;
            lastShot = -100f;
            if (titleAudio != null) titleAudio.PlayNotice("Crusher/Destroyed");
            return;
        }
        if (Time.unscaledTime - lastShot < fireInterval) return;
        lastShot = Time.unscaledTime;
        if (titleAudio != null) titleAudio.PlayTankFire();
        // 유효한 발사 다섯 번마다 기존 고철 연출 실행
        if (++shotCount % 5 == 0 && scrap != null) scrap.RequestDrop();
        // 열 번째 고철 낙하가 끝난 뒤 자석 실행
        if (shotCount >= 10)
        {
            shotCount = 0;
            magnetAt = Time.unscaledTime + 1f;
        }
    }

    private static RawImage Picture(string label, Transform parent, Texture texture)
    {
        var image = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
        image.transform.SetParent(parent, false);
        image.texture = texture;
        image.raycastTarget = false;
        return image;
    }

    // 화면 크기에 맞춰 배경 정렬
    private void Layout()
    {
        previousSize = ((RectTransform)transform).rect.size;
        float scale = Mathf.Max(0.01f, Mathf.Min(previousSize.x / 1920f, previousSize.y / 1080f));
        stage.localScale = Vector3.one * scale;
        stage.anchoredPosition = new Vector2(previousSize.x * 0.22f, 0);
    }

    // 반복 지면과 재사용 먼지·궤도 자국 갱신
    private void Update()
    {
        // 세 번째 전복이 보인 뒤 화면 전체 폭발 실행
        if (crashCount >= 3 && (!IsCrashed || crashAge >= 0.55f) && screenExplosion != null
            && screenExplosion.TryPlayExplosion()) crashCount = 0;
        if (magnetAt >= 0f && Time.unscaledTime >= magnetAt)
        {
            magnetAt = -1f;
            if (magnet != null) magnet.Request();
        }
        if (((RectTransform)transform).rect.size != previousSize) Layout();
        elapsed += Time.unscaledDeltaTime;
        if (!IsCrashed) distance += scrollSpeed * Time.unscaledDeltaTime;
        float tile = Mathf.Max(previousSize.x, previousSize.y);
        float offset = Mathf.Repeat(distance * stage.localScale.x, tile * 2);
        for (int i = 0; i < ground.Length; i++)
        {
            ground[i].rectTransform.sizeDelta = Vector2.one * tile;
            float y = Mathf.Repeat(i * tile - offset + tile, tile * 2) - tile;
            ground[i].rectTransform.anchoredPosition = new Vector2(0, y + (tile - previousSize.y) * 0.5f);
        }
        tank.anchoredPosition = new Vector2(Mathf.Sin(elapsed * 2.1f) * shakeAmount, 80 + Mathf.Sin(elapsed * 18) * shakeAmount);
        tank.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(elapsed * 2.4f) * shakeAmount * 0.35f);
        // 짧은 섬광과 주행 흔들림에 더하는 반동
        float shotAge = Time.unscaledTime - lastShot;
        float recoil = shotAge < 0.06f ? Mathf.Clamp01(shotAge / 0.06f)
            : 1f - Mathf.SmoothStep(0f, 1f, (shotAge - 0.06f) / 0.24f);
        tank.anchoredPosition += Vector2.down * (recoil * recoilDistance);
        muzzle.enabled = muzzleTexture != null && shotAge < 0.1f;
        if (muzzle.enabled) muzzle.color = new Color(1f, 1f, 1f, 1f - shotAge / 0.1f);
        for (int i = 0; i < tracks.Length; i++)
        {
            float age = Mathf.Repeat(distance / 380f + i / 2 * 0.125f, 1f);
            tracks[i].rectTransform.anchoredPosition = new Vector2(i % 2 == 0 ? -112 : 112, -155 - age * 520);
            tracks[i].rectTransform.sizeDelta = new Vector2(85, 130);
            tracks[i].color = new Color(0.38f, 0.29f, 0.17f, Mathf.Sin(age * Mathf.PI) * 0.28f);
        }
        for (int i = 0; i < dust.Length; i++)
        {
            float age = Mathf.Repeat(distance / 280f + i / 2f / 6f, 1f);
            float side = i % 2 == 0 ? -1 : 1;
            dust[i].rectTransform.anchoredPosition = new Vector2(side * (100 + age * 65), -190 - age * 300);
            dust[i].rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(90, 300, age);
            dust[i].color = new Color(0.85f, 0.76f, 0.57f, Mathf.Sin(age * Mathf.PI) * 0.4f);
            dust[i].enabled = !IsCrashed;
        }
        UpdateCrash();
    }

    // 폭발 후 옆으로 넘어졌다가 자동으로 복귀
    private void UpdateCrash()
    {
        if (!IsCrashed) return;
        crashAge += Time.unscaledDeltaTime;
        float fall = Mathf.SmoothStep(0f, 1f, crashAge / 0.55f);
        float recover = Mathf.SmoothStep(0f, 1f, (crashAge - 2.6f) / 0.8f);
        float tilt = fall * (1f - recover);
        tank.localRotation = Quaternion.Euler(0, 0, -85f * tilt);
        tank.anchoredPosition = new Vector2(65f * tilt, 80f - 70f * tilt);
        tankImage.color = Color.Lerp(Color.white, new Color(0.38f, 0.33f, 0.28f), tilt);
        muzzle.enabled = false;
        explosion.enabled = muzzleTexture != null && crashAge < 0.28f;
        explosion.rectTransform.anchoredPosition = tank.anchoredPosition;
        explosion.rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(160f, 440f, Mathf.Clamp01(crashAge / 0.28f));
        explosion.color = new Color(1f, 0.8f, 0.4f, Mathf.Clamp01(1f - crashAge / 0.28f));
        smoke.enabled = dustTexture != null;
        smoke.rectTransform.anchoredPosition = tank.anchoredPosition + Vector2.up * crashAge * 35f;
        smoke.rectTransform.sizeDelta = Vector2.one * (180f + crashAge * 95f);
        smoke.color = new Color(0.3f, 0.28f, 0.25f, 0.65f * (1f - recover));
        if (crashAge < 3.4f) return;
        crashAge = -1f;
        tankImage.color = Color.white;
        explosion.enabled = smoke.enabled = false;
    }

    private void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }

    private void OnEnable() { if (root != null) root.gameObject.SetActive(true); }
    private void OnDisable()
    {
        rapidClicks.Clear();
        crashAge = -1f;
        if (tankImage) tankImage.color = Color.white;
        if (explosion) explosion.enabled = false;
        if (smoke) smoke.enabled = false;
        if (root != null) root.gameObject.SetActive(false);
    }
}
