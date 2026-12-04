using TMPro;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

public sealed class CreditController : MonoBehaviour
{
    [SerializeField] TMP_FontAsset font;
    [SerializeField] Sprite returnButtonSprite;
    [SerializeField] AudioClip bgmClip;
    [SerializeField] Sprite combineTank, robotArrival, robotHeroPose;
    [SerializeField] AudioClip combineClip, revealClip;
    readonly HashSet<string> completedNames = new();
    readonly HashSet<string> creditNames = new();
    RectTransform combinationLayer;
    Image[] flyingTanks, heroRays;
    Image robotImage, combinationFlash;
    AudioSource combinationAudio;
    float combinationAge;
    bool combinationPlayed, combining, combineSoundPlayed, revealed;
    [SerializeField, Range(0f, 1f)] float bgmVolume = 0.55f;
    AudioSource music;
    float musicFade;
    [SerializeField, Min(1f)] float scrollSpeed = 75f;
    [SerializeField, TextArea(10, 30)] string credits;
    RectTransform canvasRect, textRect;
    float textHeight, scrollPosition;
    Button returnButton, retryButton;
    bool finished;
    float skipSpeed;
    TextMeshProUGUI creditText, nameGlow;
    Material glowMaterial;
    float glowAge = 1f;
    int glowClicks;
    string glowingName;
    float lastGlowClick = -10f;
    float glowDuration = 1.2f;
    RectTransform fountainLayer;
    readonly Image[] sparks = new Image[96];
    readonly Vector2[] sparkVelocity = new Vector2[96];
    readonly float[] sparkDelay = new float[96];
    Vector2 fountainOrigin;
    float fountainAge = 3f;
    RectTransform backgroundFireworks;
    readonly Image[] skySparks = new Image[144];
    readonly Vector2[] skyVelocity = new Vector2[144];
    readonly Vector2[] burstPositions = { new Vector2(0.23f, 0.65f), new Vector2(0.77f, 0.7f), new Vector2(0.5f, 0.82f) };
    readonly Color[] burstColors = { new Color(1f, 0.78f, 0.3f), new Color(0.35f, 0.9f, 1f), new Color(1f, 0.5f, 0.68f) };
    float skyAge;

    // 크레딧 화면 구성
    void Start()
    {
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.spatialBlend = 0f;
        music.loop = true;
        music.volume = 0f;
        music.clip = bgmClip;
        if (bgmClip != null) music.Play();
        var root = new GameObject("Credit Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRect = root.GetComponent<RectTransform>();
        if (EventSystem.current == null)
        {
            var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        var background = new GameObject("Background", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        background.transform.SetParent(root.transform, false);
        background.rectTransform.anchorMin = Vector2.zero;
        background.rectTransform.anchorMax = Vector2.one;
        background.rectTransform.offsetMin = background.rectTransform.offsetMax = Vector2.zero;
        background.color = new Color(0.035f, 0.065f, 0.06f);
        var text = new GameObject("Credits", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(root.transform, false);
        text.font = font;
        text.fontSize = 42;
        text.color = new Color(0.96f, 0.92f, 0.79f);
        text.alignment = TextAlignmentOptions.Top;
        creditText = text;
        foreach (Match match in Regex.Matches(credits, "<size=56>(.*?)</size>"))
            creditNames.Add(match.Groups[1].Value);
        text.text = Regex.Replace(credits, "<size=56>(.*?)</size>", "<link=\"$1\"><size=56>$1</size></link>");
        text.raycastTarget = false;
        textRect = text.rectTransform;
        textRect.anchorMin = new Vector2(0.08f, 0f);
        textRect.anchorMax = new Vector2(0.92f, 0f);
        textRect.pivot = new Vector2(0.5f, 1f);
        Canvas.ForceUpdateCanvases();
        textHeight = text.GetPreferredValues(credits, textRect.rect.width, Mathf.Infinity).y;
        textRect.sizeDelta = new Vector2(0f, textHeight);
        BuildReturnButton();
        BuildNameGlow();
        scrollPosition = -60f;
        textRect.anchoredPosition = new Vector2(0f, scrollPosition);
    }

    // 이름 전용 머티리얼로 부드러운 금빛 테두리 생성
    void BuildNameGlow()
    {
        nameGlow = new GameObject("Name Glow", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        nameGlow.transform.SetParent(textRect, false);
        nameGlow.font = font;
        glowMaterial = new Material(creditText.fontSharedMaterial);
        nameGlow.fontSharedMaterial = glowMaterial;
        glowMaterial.SetFloat("_OutlineWidth", 0.3f);
        glowMaterial.SetColor("_OutlineColor", new Color(1f, 0.7f, 0.15f));
        if (glowMaterial.HasProperty("_OutlineSoftness")) glowMaterial.SetFloat("_OutlineSoftness", 0.3f);
        nameGlow.UpdateMeshPadding();
        nameGlow.fontSize = 56;
        nameGlow.alignment = TextAlignmentOptions.Center;
        nameGlow.raycastTarget = false;
        nameGlow.rectTransform.anchorMin = nameGlow.rectTransform.anchorMax = textRect.pivot;
        nameGlow.gameObject.SetActive(false);
    }

    // 스크롤 중 이름 클릭 감지와 반짝임
    void UpdateNameGlow()
    {
        var mouse = Mouse.current;
        if (Application.isFocused && mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            creditText.ForceMeshUpdate();
            int index = TMP_TextUtilities.FindIntersectingLink(creditText, mouse.position.ReadValue(), null);
            if (index >= 0)
            {
                var link = creditText.textInfo.linkInfo[index];
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
                Vector2 max = new Vector2(float.MinValue, float.MinValue);
                for (int i = link.linkTextfirstCharacterIndex; i < link.linkTextfirstCharacterIndex + link.linkTextLength; i++)
                {
                    var character = creditText.textInfo.characterInfo[i];
                    min = Vector2.Min(min, character.bottomLeft);
                    max = Vector2.Max(max, character.topRight);
                }
                string clickedName = link.GetLinkText();
                // 같은 이름을 빠르게 누를수록 밝기와 번짐 증가
                int previousClicks = glowClicks;
                bool sameChain = clickedName == glowingName && Time.unscaledTime - lastGlowClick <= 1.5f;
                glowClicks = clickedName == glowingName && Time.unscaledTime - lastGlowClick <= 1.5f
                    ? Mathf.Min(glowClicks + 1, 8) : 1;
                glowingName = clickedName;
                lastGlowClick = Time.unscaledTime;
                float power = (glowClicks - 1) / 7f;
                glowDuration = Mathf.Lerp(1.2f, 2.4f, power);
                glowMaterial.SetFloat("_OutlineWidth", Mathf.Lerp(0.18f, 0.75f, power));
                glowMaterial.SetColor("_OutlineColor", Color.Lerp(new Color(1f, 0.65f, 0.1f), new Color(1f, 0.98f, 0.8f), power));
                if (glowMaterial.HasProperty("_OutlineSoftness")) glowMaterial.SetFloat("_OutlineSoftness", Mathf.Lerp(0.2f, 0.55f, power));
                if (glowMaterial.HasProperty("_FaceDilate")) glowMaterial.SetFloat("_FaceDilate", power * 0.15f);
                nameGlow.UpdateMeshPadding();
                nameGlow.text = clickedName;
                nameGlow.rectTransform.sizeDelta = max - min + new Vector2(30f, 30f);
                nameGlow.rectTransform.anchoredPosition = (min + max) * 0.5f;
                nameGlow.gameObject.SetActive(true);
                glowAge = 0f;
                if (glowClicks == 8 && (!sameChain || previousClicks < 8))
                {
                    StartFountain(new Vector2((min.x + max.x) * 0.5f, min.y - 12f));
                    StartBackgroundFireworks();
                    completedNames.Add(clickedName);
                    if (!combinationPlayed && creditNames.Count > 0 && completedNames.IsSupersetOf(creditNames)) StartCombination();
                }
            }
        }
        if (!nameGlow.gameObject.activeSelf) return;
        glowAge += Time.unscaledDeltaTime;
        float intensity = (glowClicks - 1) / 7f;
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(glowAge / glowDuration));
        Color light = Color.Lerp(new Color(1f, 0.9f, 0.45f), Color.white, intensity);
        light.a = Mathf.Lerp(0.55f, 1f, intensity) * fade;
        nameGlow.color = light;
        if (glowAge >= glowDuration) nameGlow.gameObject.SetActive(false);
    }

    // 이름 뒤에서 양쪽으로 솟는 분수 입자 재사용
    void StartFountain(Vector2 origin)
    {
        if (fountainLayer == null)
        {
            fountainLayer = new GameObject("Name Fireworks", typeof(RectTransform)).GetComponent<RectTransform>();
            fountainLayer.SetParent(canvasRect, false);
            fountainLayer.SetSiblingIndex(textRect.GetSiblingIndex());
            fountainLayer.anchorMin = textRect.anchorMin;
            fountainLayer.anchorMax = textRect.anchorMax;
            fountainLayer.pivot = textRect.pivot;
            fountainLayer.sizeDelta = textRect.sizeDelta;
            for (int i = 0; i < sparks.Length; i++)
            {
                var spark = new GameObject("Spark", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                spark.transform.SetParent(fountainLayer, false);
                spark.rectTransform.anchorMin = spark.rectTransform.anchorMax = textRect.pivot;
                spark.raycastTarget = false;
                spark.gameObject.SetActive(false);
                sparks[i] = spark;
            }
        }
        fountainOrigin = origin;
        fountainAge = 0f;
        fountainLayer.gameObject.SetActive(true);
        for (int i = 0; i < sparks.Length; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            sparkVelocity[i] = new Vector2(side * Random.Range(80f, 360f), Random.Range(320f, 620f));
            sparkDelay[i] = i / (float)sparks.Length * 0.9f;
            sparks[i].gameObject.SetActive(false);
        }
    }

    // 포물선 이동과 잔광, 크레딧 스크롤 위치 추적
    void UpdateFountain()
    {
        if (fountainLayer == null || !fountainLayer.gameObject.activeSelf) return;
        fountainLayer.anchoredPosition = textRect.anchoredPosition;
        fountainAge += Time.unscaledDeltaTime;
        for (int i = 0; i < sparks.Length; i++)
        {
            float age = fountainAge - sparkDelay[i];
            bool visible = age >= 0f && age < 1.5f;
            sparks[i].gameObject.SetActive(visible);
            if (!visible) continue;
            Vector2 velocity = sparkVelocity[i];
            var rect = sparks[i].rectTransform;
            rect.anchoredPosition = fountainOrigin + new Vector2(i % 2 == 0 ? -36f : 36f, 0f)
                + velocity * age + Vector2.down * (360f * age * age);
            Vector2 direction = velocity + Vector2.down * (720f * age);
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
            rect.sizeDelta = new Vector2(3f, Mathf.Lerp(17f, 4f, age / 1.5f));
            Color color = Color.Lerp(new Color(1f, 0.97f, 0.65f), new Color(1f, 0.5f, 0.08f), age / 1.5f);
            color.a = Mathf.Clamp01((1.5f - age) * 2f);
            sparks[i].color = color;
        }
        if (fountainAge >= 2.4f) fountainLayer.gameObject.SetActive(false);
    }
    // 화면 배경의 세 지점에서 원형 폭죽 생성
    void StartBackgroundFireworks()
    {
        if (backgroundFireworks == null)
        {
            backgroundFireworks = new GameObject("Background Fireworks", typeof(RectTransform)).GetComponent<RectTransform>();
            backgroundFireworks.SetParent(canvasRect, false);
            backgroundFireworks.SetSiblingIndex(1);
            backgroundFireworks.anchorMin = Vector2.zero;
            backgroundFireworks.anchorMax = Vector2.one;
            backgroundFireworks.offsetMin = backgroundFireworks.offsetMax = Vector2.zero;
            for (int i = 0; i < skySparks.Length; i++)
            {
                var spark = new GameObject("Sky Spark", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                spark.transform.SetParent(backgroundFireworks, false);
                spark.raycastTarget = false;
                spark.rectTransform.anchorMin = spark.rectTransform.anchorMax = burstPositions[i / 48];
                skySparks[i] = spark;
            }
        }
        skyAge = 0f;
        backgroundFireworks.gameObject.SetActive(true);
        for (int i = 0; i < skySparks.Length; i++)
        {
            float angle = (i % 48) * Mathf.PI * 2f / 48f + Random.Range(-0.035f, 0.035f);
            skyVelocity[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(170f, 320f);
            skySparks[i].gameObject.SetActive(false);
        }
    }

    // 시간차 폭발, 공기 저항과 중력에 따른 잔광
    void UpdateBackgroundFireworks()
    {
        if (backgroundFireworks == null || !backgroundFireworks.gameObject.activeSelf) return;
        skyAge += Time.unscaledDeltaTime;
        float scale = Mathf.Min(canvasRect.rect.width / 1920f, canvasRect.rect.height / 1080f);
        for (int i = 0; i < skySparks.Length; i++)
        {
            int burst = i / 48;
            float age = skyAge - burst * 0.5f;
            bool visible = age >= 0f && age < 2.3f;
            skySparks[i].gameObject.SetActive(visible);
            if (!visible) continue;
            Vector2 velocity = skyVelocity[i];
            Vector2 direction = velocity * Mathf.Exp(-age * 0.7f) + Vector2.down * (85f * age);
            var rect = skySparks[i].rectTransform;
            rect.anchoredPosition = (velocity * ((1f - Mathf.Exp(-age * 0.7f)) / 0.7f)
                + Vector2.down * (42.5f * age * age)) * scale;
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
            rect.sizeDelta = new Vector2(3.5f, Mathf.Lerp(22f, 3f, age / 2.3f)) * scale;
            Color color = Color.Lerp(Color.white, burstColors[burst], Mathf.Clamp01(age * 3f));
            color.a = Mathf.Clamp01((2.3f - age) / 1.5f) * (0.75f + 0.25f * Mathf.Sin(age * 16f + i));
            skySparks[i].color = color;
        }
        if (skyAge >= 3.3f) backgroundFireworks.gameObject.SetActive(false);
    }
    // 모든 이름의 최대 밝기 달성 시 한 번만 합체
    void StartCombination()
    {
        if (combineTank == null || robotArrival == null || robotHeroPose == null) return;
        combinationPlayed = combining = true;
        combinationAge = 0f;
        combinationLayer = new GameObject("Tank Combination", typeof(RectTransform)).GetComponent<RectTransform>();
        combinationLayer.SetParent(canvasRect, false);
        combinationLayer.SetSiblingIndex(1);
        combinationLayer.anchorMin = Vector2.zero;
        combinationLayer.anchorMax = Vector2.one;
        combinationLayer.offsetMin = combinationLayer.offsetMax = Vector2.zero;
        heroRays = new Image[16];
        for (int i = 0; i < heroRays.Length; i++)
        {
            heroRays[i] = CombinationImage("Hero Ray", null);
            heroRays[i].rectTransform.pivot = new Vector2(0.5f, 0f);
            heroRays[i].color = Color.clear;
        }
        flyingTanks = new Image[3];
        for (int i = 0; i < flyingTanks.Length; i++) flyingTanks[i] = CombinationImage("Flying Tank", combineTank);
        robotImage = CombinationImage("Combined Robot", robotArrival);
        robotImage.enabled = false;
        combinationFlash = CombinationImage("Assembly Flash", null);
        combinationFlash.rectTransform.anchorMin = Vector2.zero;
        combinationFlash.rectTransform.anchorMax = Vector2.one;
        combinationFlash.rectTransform.offsetMin = combinationFlash.rectTransform.offsetMax = Vector2.zero;
        combinationFlash.color = Color.clear;
        combinationAudio = combinationLayer.gameObject.AddComponent<AudioSource>();
        combinationAudio.playOnAwake = false;
        combinationAudio.spatialBlend = 0f;
        nameGlow.gameObject.SetActive(false);
    }

    Image CombinationImage(string objectName, Sprite sprite)
    {
        var image = new GameObject(objectName, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(combinationLayer, false);
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        image.sprite = sprite;
        image.preserveAspect = sprite != null;
        image.raycastTarget = false;
        return image;
    }

    // 탱크 집결 → 섬광 → 로봇 등장 → 영웅 포즈
    void UpdateCombination()
    {
        combinationAge += Time.unscaledDeltaTime;
        float t = combinationAge;
        float height = canvasRect.rect.height;
        float width = canvasRect.rect.width;
        float fade = 1f - Mathf.Clamp01(t - 6f);
        creditText.alpha = Mathf.Lerp(1f, 0.15f, Mathf.Clamp01(t * 3f)) * fade + (1f - fade);
        bool muted = PlayerPrefs.GetInt("Title.Sound.0.Muted", 0) == 1 || PlayerPrefs.GetInt("Title.Sound.2.Muted", 0) == 1;
        combinationAudio.volume = muted ? 0f : 0.65f * fade
            * Mathf.Clamp01(PlayerPrefs.GetFloat("Title.Sound.0.Volume", 1f))
            * Mathf.Clamp01(PlayerPrefs.GetFloat("Title.Sound.2.Volume", 0.7f));
        for (int i = 0; i < flyingTanks.Length; i++)
        {
            float p = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - i * 0.15f) / 2.1f));
            Vector2 start = i == 0 ? new Vector2(-width * 0.7f, height * 0.3f)
                : i == 1 ? new Vector2(width * 0.7f, height * 0.25f) : new Vector2(0f, -height * 0.8f);
            var rect = flyingTanks[i].rectTransform;
            rect.anchoredPosition = Vector2.Lerp(start, Vector2.zero, p);
            rect.sizeDelta = Vector2.one * height * Mathf.Lerp(0.3f, 0.24f, p);
            rect.localRotation = Quaternion.Euler(0f, 0f, (i - 1) * 180f * (1f - p));
            flyingTanks[i].enabled = t < 2.6f;
        }
        if (t >= 2.1f && !combineSoundPlayed)
        {
            combineSoundPlayed = true;
            if (combineClip != null) combinationAudio.PlayOneShot(combineClip);
        }
        float flash = Mathf.Clamp01(1f - Mathf.Abs(t - 2.6f) / 0.3f);
        combinationFlash.color = new Color(1f, 0.95f, 0.72f, flash * 0.9f);
        if (t >= 2.6f)
        {
            robotImage.enabled = true;
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 2.6f) / 0.65f));
            robotImage.rectTransform.sizeDelta = Vector2.one * height * Mathf.Lerp(0.45f, 0.76f, rise);
            robotImage.color = new Color(1f, 1f, 1f, fade);
            for (int i = 0; i < heroRays.Length; i++)
            {
                heroRays[i].rectTransform.sizeDelta = new Vector2(height * 0.035f, height * 0.6f * rise);
                heroRays[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 22.5f + t * 8f);
                heroRays[i].color = new Color(1f, 0.8f, 0.3f, 0.16f * fade * rise);
            }
        }
        if (t >= 3.4f && !revealed)
        {
            revealed = true;
            robotImage.sprite = robotHeroPose;
            if (revealClip != null) combinationAudio.PlayOneShot(revealClip);
            StartBackgroundFireworks();
        }
        if (t >= 7f) EndCombination();
    }

    // 종료 또는 ESC 스킵 시 정리
    void EndCombination()
    {
        combining = false;
        creditText.alpha = 1f;
        if (combinationLayer != null) Destroy(combinationLayer.gameObject);
    }
    void OnDestroy()
    {
        if (glowMaterial != null) Destroy(glowMaterial);
    }

    // 크레딧 종료 후 복귀 버튼 표시
    void BuildReturnButton()
    {
        returnButton = BuildEndButton("Return To Title", "타이틀로 돌아가기", 0.14f, 0.48f, "Title");
        retryButton = BuildEndButton("Retry", "다시하기", 0.52f, 0.86f, "Ingame");
    }

    Button BuildEndButton(string objectName, string caption, float left, float right, string scene)
    {
        var image = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Image>();
        image.transform.SetParent(canvasRect, false);
        image.sprite = returnButtonSprite;
        image.rectTransform.anchorMin = new Vector2(left, 0.42f);
        image.rectTransform.anchorMax = new Vector2(right, 0.56f);
        image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
        var button = image.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => LoadEndScene(scene));
        var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(image.transform, false);
        label.rectTransform.anchorMin = new Vector2(0.08f, 0.15f);
        label.rectTransform.anchorMax = new Vector2(0.92f, 0.85f);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.font = font;
        label.text = caption;
        label.enableAutoSizing = true;
        label.fontSizeMin = 18;
        label.fontSizeMax = 42;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.16f, 0.17f, 0.14f);
        label.raycastTarget = false;
        button.gameObject.SetActive(false);
        return button;
    }

    // 중복 클릭을 막고 선택한 씬으로 이동
    void LoadEndScene(string scene)
    {
        if (SceneFadeController.IsTransitioning) return;
        SceneFadeController.LoadScene($"Assets/00. Scenes/{scene}.unity", 0.4f);
        if (SceneFadeController.IsTransitioning) returnButton.interactable = retryButton.interactable = false;
    }

    // 저장된 음량과 음소거를 반영하고 씬 전환 때 페이드
    void UpdateMusic()
    {
        if (music == null) return;
        bool transitioning = SceneFadeController.IsTransitioning;
        musicFade = Mathf.MoveTowards(musicFade, transitioning ? 0f : 1f, Time.unscaledDeltaTime / (transitioning ? 0.35f : 1.5f));
        bool muted = PlayerPrefs.GetInt("Title.Sound.0.Muted", 0) == 1 || PlayerPrefs.GetInt("Title.Sound.1.Muted", 0) == 1;
        music.volume = muted ? 0f : bgmVolume * musicFade
            * Mathf.Clamp01(PlayerPrefs.GetFloat("Title.Sound.0.Volume", 1f))
            * Mathf.Clamp01(PlayerPrefs.GetFloat("Title.Sound.1.Volume", 0.7f));
    }

    // 모든 문구가 화면을 벗어날 때까지 스크롤
    void Update()
    {
        UpdateMusic();
        if (textRect == null || finished || SceneFadeController.IsTransitioning) return;
        if (!combining && skipSpeed == 0f) UpdateNameGlow();
        float end = canvasRect.rect.height + textHeight + 60f;
        // ESC 한 번으로 남은 크레딧을 약 0.5초 안에 스크롤
        if (Application.isFocused && Keyboard.current?.escapeKey.wasPressedThisFrame == true && skipSpeed == 0f)
        {
            if (combining) EndCombination();
            skipSpeed = Mathf.Max(scrollSpeed, (end - scrollPosition) / 0.5f);
        }
        if (combining)
        {
            UpdateCombination();
            UpdateFountain();
            UpdateBackgroundFireworks();
            return;
        }
        float speed = skipSpeed > 0f ? skipSpeed : scrollSpeed;
        scrollPosition = Mathf.Min(end, scrollPosition + speed * Time.unscaledDeltaTime);
        textRect.anchoredPosition = new Vector2(0f, scrollPosition);
        UpdateFountain();
        UpdateBackgroundFireworks();
        if (scrollPosition < end) return;
        finished = true;
        if (backgroundFireworks != null) backgroundFireworks.gameObject.SetActive(false);
        if (fountainLayer != null) fountainLayer.gameObject.SetActive(false);
        textRect.gameObject.SetActive(false);
        returnButton.gameObject.SetActive(true);
        retryButton.gameObject.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(returnButton.gameObject);
    }
}
