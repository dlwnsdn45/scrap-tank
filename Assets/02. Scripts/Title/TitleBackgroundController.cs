using UnityEngine;
using System.Collections.Generic;
using System.Collections;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class TitleBackgroundController : MonoBehaviour
{
    [Header("타이틀 리소스")]
    [SerializeField] private Texture2D groundTexture;
    [SerializeField] private Sprite tankSprite;
    [SerializeField] private Texture2D dustTexture;
    [SerializeField] private Texture2D trackTexture;
    [Header("타이틀 메뉴 발사")]
    [SerializeField] private RectTransform menuButtons;
    [SerializeField] private Texture2D buttonProjectile;
    private readonly Dictionary<Button, Button.ButtonClickedEvent> menuActions = new();
    private bool menuFiring;
    [Header("탱크 크기와 이펙트 기준")]
    [SerializeField, Min(100f)] private float tankHeight = 600f;
    [SerializeField] private Vector2 muzzlePoint = new Vector2(0.5f, 0.938f);
    [SerializeField] private Vector2 bodyPoint = new Vector2(0.5f, 0.38f);
    [SerializeField] private Rect visibleArea = new Rect(0.176f, 0.086f, 0.648f, 0.852f);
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

    // 기존 버튼 기능을 보관하고 짧은 발사 연출 뒤 실행
    private IEnumerator Start()
    {
        yield return null;
        if (menuButtons == null) yield break;
        foreach (var button in menuButtons.GetComponentsInChildren<Button>(true))
        {
            var action = button.onClick;
            menuActions.Add(button, action);
            var flash = Picture("Button Muzzle", button.transform, muzzleTexture);
            flash.rectTransform.anchorMin = flash.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            flash.rectTransform.pivot = new Vector2(0.5f, 0.2f);
            flash.rectTransform.localRotation = Quaternion.Euler(0, 0, -90f);
            flash.rectTransform.sizeDelta = Vector2.one * 85f;
            flash.enabled = false;
            var projectile = Picture("Button Projectile", button.transform, buttonProjectile);
            projectile.uvRect = new Rect(0.25f, 0.25f, 0.5f, 0.5f);
            projectile.rectTransform.anchorMin = projectile.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            projectile.rectTransform.sizeDelta = new Vector2(38f, 20f);
            projectile.enabled = false;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() =>
            {
                if (!menuFiring && isActiveAndEnabled && !ScrapSceneTransition.IsTransitioning &&
                    !SceneFadeController.IsTransitioning && !TitleMagnetController.IsPlaying && !KonamiExplosionController.IsPlaying)
                    StartCoroutine(FireMenu(button, action, flash, projectile));
            });
        }
    }

    private IEnumerator FireMenu(Button button, Button.ButtonClickedEvent action, RawImage flash, RawImage projectile)
    {
        menuFiring = true;
        var rect = (RectTransform)button.transform;
        Vector2 position = rect.anchoredPosition;
        var states = new Dictionary<Button, bool>();
        foreach (var entry in menuActions) { states[entry.Key] = entry.Key.interactable; entry.Key.interactable = false; }
        if (titleAudio != null) titleAudio.PlayTankFire();
        float age = 0f;
        try
        {
            while (age < 0.18f)
            {
                age += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(age / 0.18f);
                rect.anchoredPosition = position + Vector2.left * (Mathf.Sin(progress * Mathf.PI) * 9f);
                flash.enabled = muzzleTexture != null && age < 0.09f;
                projectile.enabled = buttonProjectile != null;
                projectile.rectTransform.anchoredPosition = Vector2.right * (20f + progress * 140f);
                projectile.color = new Color(1, 1, 1, 1f - progress);
                yield return null;
            }
        }
        finally
        {
            if (rect) rect.anchoredPosition = position;
            if (flash) flash.enabled = false;
            if (projectile) projectile.enabled = false;
            foreach (var entry in states) if (entry.Key) entry.Key.interactable = entry.Value;
            menuFiring = false;
        }
        if (button && isActiveAndEnabled && !(settingsPanel && settingsPanel.activeInHierarchy) &&
            !ScrapSceneTransition.IsTransitioning && !SceneFadeController.IsTransitioning) action.Invoke();
    }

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
        float aspect = tankSprite != null ? tankSprite.rect.width / Mathf.Max(1f, tankSprite.rect.height) : 0.75f;
        tank.sizeDelta = new Vector2(tankHeight * aspect, tankHeight);
        tankImage.sprite = tankSprite;
        tankImage.preserveAspect = true;
        tankImage.raycastTarget = true;
        var trigger = tank.gameObject.AddComponent<EventTrigger>();
        var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        click.callback.AddListener(data =>
        {
            if (data is PointerEventData pointer && pointer.button == PointerEventData.InputButton.Left &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(tank, pointer.position, pointer.pressEventCamera, out var local))
            {
                Vector2 normalized = new Vector2(local.x / tank.rect.width + 0.5f, local.y / tank.rect.height + 0.5f);
                if (visibleArea.Contains(normalized)) Fire();
            }
        });
        trigger.triggers.Add(click);
        muzzle = Picture("Muzzle Flash", tank, muzzleTexture);
        muzzle.rectTransform.pivot = new Vector2(0.5f, 0.2f);
        muzzle.rectTransform.anchoredPosition = TankPoint(muzzlePoint);
        muzzle.rectTransform.sizeDelta = Vector2.one * tankHeight * 0.26f;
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
            (GetComponent<SettingPanelController>()?.IsCharacterPanelOpen ?? false) ||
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

    // 이미지 여백을 포함한 정규화 좌표를 UI 위치로 변환
    private Vector2 TankPoint(Vector2 point) => Vector2.Scale(point - Vector2.one * 0.5f, tank.sizeDelta);
    private Vector2 StagePoint(Vector2 point) => stage.InverseTransformPoint(tank.TransformPoint(TankPoint(point)));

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
        tank.anchoredPosition += Vector2.down * (recoil * recoilDistance * tankHeight / 600f);
        muzzle.enabled = muzzleTexture != null && shotAge < 0.14f;
        if (muzzle.enabled) muzzle.color = new Color(1f, 1f, 1f, 1f - shotAge / 0.14f);
        float bodyWidth = tank.sizeDelta.x * visibleArea.width;
        float trailLength = tankHeight * 0.55f;
        for (int i = 0; i < tracks.Length; i++)
        {
            float age = Mathf.Repeat(distance / 380f + i / 2 * 0.125f, 1f);
            Vector2 rear = StagePoint(new Vector2(i % 2 == 0 ? 0.29f : 0.71f, visibleArea.yMin + 0.035f));
            tracks[i].rectTransform.anchoredPosition = rear + Vector2.down * (age * trailLength);
            tracks[i].rectTransform.sizeDelta = new Vector2(bodyWidth * 0.28f, tankHeight * 0.20f);
            tracks[i].color = new Color(0.38f, 0.29f, 0.17f, Mathf.Sin(age * Mathf.PI) * 0.42f);
        }
        for (int i = 0; i < dust.Length; i++)
        {
            float age = Mathf.Repeat(distance / 280f + i / 2f / 6f, 1f);
            float side = i % 2 == 0 ? -1 : 1;
            Vector2 rear = StagePoint(new Vector2(side < 0f ? 0.29f : 0.71f, visibleArea.yMin));
            dust[i].rectTransform.anchoredPosition = rear + new Vector2(side * age * bodyWidth * 0.18f, -age * trailLength * 0.7f);
            dust[i].rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(bodyWidth * 0.55f, bodyWidth * 1.25f, age);
            dust[i].color = new Color(0.92f, 0.82f, 0.62f, Mathf.Sin(age * Mathf.PI) * 0.6f);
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
        tank.anchoredPosition = new Vector2(tankHeight * 0.108f * tilt, 80f - tankHeight * 0.117f * tilt);
        tankImage.color = Color.Lerp(Color.white, new Color(0.38f, 0.33f, 0.28f), tilt);
        muzzle.enabled = false;
        explosion.enabled = muzzleTexture != null && crashAge < 0.28f;
        explosion.rectTransform.anchoredPosition = StagePoint(bodyPoint);
        explosion.rectTransform.sizeDelta = Vector2.one * tankHeight * Mathf.Lerp(0.35f, 0.95f, Mathf.Clamp01(crashAge / 0.28f));
        explosion.color = new Color(1f, 0.8f, 0.4f, Mathf.Clamp01(1f - crashAge / 0.28f));
        smoke.enabled = dustTexture != null;
        smoke.rectTransform.anchoredPosition = StagePoint(bodyPoint) + Vector2.up * crashAge * tankHeight * 0.058f;
        smoke.rectTransform.sizeDelta = Vector2.one * tankHeight * (0.4f + crashAge * 0.16f);
        smoke.color = new Color(0.3f, 0.28f, 0.25f, 0.65f * (1f - recover));
        if (crashAge < 3.4f) return;
        crashAge = -1f;
        tankImage.color = Color.white;
        explosion.enabled = smoke.enabled = false;
    }

    private void OnDestroy()
    {
        foreach (var entry in menuActions) if (entry.Key) entry.Key.onClick = entry.Value;
        if (root != null) Destroy(root.gameObject);
    }

    private void OnEnable() { if (root != null) root.gameObject.SetActive(true); }
    private void OnDisable()
    {
        StopAllCoroutines();
        rapidClicks.Clear();
        crashAge = -1f;
        if (tankImage) tankImage.color = Color.white;
        if (explosion) explosion.enabled = false;
        if (smoke) smoke.enabled = false;
        if (root != null) root.gameObject.SetActive(false);
    }
}
