using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

public class SettingPanelController : MonoBehaviour
{
    [SerializeField] private Button settingButton;
    [SerializeField] private GameObject settingPanel;
    [SerializeField] private Canvas titleCanvas;
    [SerializeField] private SaveFilePanelController saveFilePanel;

    [SerializeField] private Button characterButton;
    [SerializeField] private Sprite[] characterSprites;
    [SerializeField] private Sprite characterWindow, characterHeader, characterConfirm;
    [SerializeField] private TMP_FontAsset characterFont;
    private GameObject characterPanel;
    private Button characterConfirmButton;
    private ScrollRect characterScroll;
    private Button paymentButton, paymentCloseButton;
    private GameObject paymentPanel;
    private CanvasGroup characterWindowGroup;
    private readonly List<Image> characterCards = new();
    public bool IsCharacterPanelOpen => characterPanel != null && characterPanel.activeSelf;

    private readonly List<Selectable> blockedButtons = new();

    // 초기 상태와 버튼 연결
    private void Awake()
    {
        settingPanel.SetActive(false);
        settingButton.onClick.AddListener(Open);
        if (characterButton != null)
        {
            BuildCharacterPanel();
            characterButton.onClick.AddListener(OpenCharacter);
        }
    }

    // ESC로 닫기
    private void Update()
    {
        if (IsCharacterPanelOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (paymentPanel.activeSelf) ClosePayment();
            else CloseCharacter();
            return;
        }
        if (settingPanel.activeSelf && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (saveFilePanel != null && saveFilePanel.TryCloseConfirmation()) return;
            Close();
        }
    }

    // 패널 열기와 배경 입력 차단
    public void Open()
    {
        if (settingPanel.activeSelf || IsCharacterPanelOpen) return;

        blockedButtons.Clear();
        foreach (Selectable button in titleCanvas.GetComponentsInChildren<Selectable>(true))
        {
            if (!button.interactable || button.transform.IsChildOf(settingPanel.transform)) continue;
            blockedButtons.Add(button);
            button.interactable = false;
        }

        EventSystem.current?.SetSelectedGameObject(null);
        settingPanel.transform.SetAsLastSibling();
        settingPanel.SetActive(true);
    }

    // 패널 닫기와 배경 입력 복구
    public void Close()
    {
        settingPanel.SetActive(false);
        foreach (Selectable button in blockedButtons)
            if (button != null) button.interactable = true;

        blockedButtons.Clear();
        EventSystem.current?.SetSelectedGameObject(settingButton.gameObject);
    }

    // 전시용 선택창 구성
    private void BuildCharacterPanel()
    {
        var root = Box("Character Select Panel", titleCanvas.transform, null, Vector2.zero, Vector2.one);
        root.color = new Color(0f, 0f, 0f, 0.65f);
        characterPanel = root.gameObject;
        var window = Box("Window", root.transform, characterWindow, new Vector2(0.18f, 0.12f), new Vector2(0.82f, 0.88f));
        characterWindowGroup = window.gameObject.AddComponent<CanvasGroup>();
        var header = Box("Header", window.transform, characterHeader, new Vector2(0.05f, 0.83f), new Vector2(0.95f, 0.96f));
        Label("Title", header.transform, "캐릭터 선택", new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.9f), true);
        int characterCount = characterSprites.Length;
        // 가로 드래그와 휠 스크롤
        var viewport = Box("Tank Viewport", window.transform, null, new Vector2(0.07f, 0.29f), new Vector2(0.93f, 0.79f));
        viewport.color = Color.clear;
        viewport.gameObject.AddComponent<RectMask2D>();
        var content = Box("Tank List", viewport.transform, null, Vector2.zero, new Vector2(Mathf.Max(1f, characterCount * 0.5f), 1f));
        content.color = Color.clear;
        content.raycastTarget = false;
        content.rectTransform.pivot = new Vector2(0f, 0.5f);
        content.rectTransform.offsetMin = content.rectTransform.offsetMax = Vector2.zero;
        characterScroll = viewport.gameObject.AddComponent<ScrollRect>();
        characterScroll.viewport = viewport.rectTransform;
        characterScroll.content = content.rectTransform;
        characterScroll.horizontal = true;
        characterScroll.vertical = false;
        characterScroll.movementType = ScrollRect.MovementType.Clamped;
        characterScroll.scrollSensitivity = 45f;
        characterScroll.decelerationRate = 0.12f;
        var track = Box("Scroll Track", window.transform, null, new Vector2(0.1f, 0.23f), new Vector2(0.9f, 0.25f));
        track.color = new Color(0.13f, 0.23f, 0.21f);
        var handle = Box("Handle", track.transform, null, Vector2.zero, Vector2.one);
        handle.color = new Color(0.96f, 0.85f, 0.52f);
        var scrollbar = track.gameObject.AddComponent<Scrollbar>();
        scrollbar.handleRect = handle.rectTransform;
        scrollbar.targetGraphic = handle;
        scrollbar.direction = Scrollbar.Direction.LeftToRight;
        characterScroll.horizontalScrollbar = scrollbar;
        for (int i = 0; i < characterCount; i++)
        {
            float x = (float)i / characterCount;
            float gap = 0.03f / characterCount;
            var card = Box("Tank Card " + (i + 1), content.transform, null, new Vector2(x + gap, 0f), new Vector2(x + 1f / characterCount - gap, 1f));
            card.color = i == 0 ? new Color(0.96f, 0.91f, 0.73f) : new Color(0.42f, 0.52f, 0.46f);
            characterCards.Add(card);
            int index = i;
            var select = card.gameObject.AddComponent<Button>();
            select.targetGraphic = card;
            select.onClick.AddListener(() => SelectCharacterCard(index));
            var tank = Box("Tank Preview", card.transform, characterSprites[i], new Vector2(0.12f, 0.25f), new Vector2(0.88f, 0.82f));
            tank.preserveAspect = true;
            tank.raycastTarget = false;
            Label("Tank Name", card.transform, i == 0 ? "기본 탱크" : "잠김", new Vector2(0.06f, 0.84f), new Vector2(0.94f, 0.96f), true);
            Label("Status", card.transform, i == 0 ? "선택됨" : "758,000원", new Vector2(0.08f, 0.05f), new Vector2(0.92f, 0.2f), true);
        }
        characterConfirmButton = PanelButton("Confirm", window.transform, "확인", new Vector2(0.24f, 0.06f), new Vector2(0.47f, 0.19f));
        PanelButton("Close", window.transform, "닫기", new Vector2(0.79f, 0.06f), new Vector2(0.94f, 0.19f));
        characterPanel.SetActive(false);
        paymentButton = PanelButton("Payment", window.transform, "결제", new Vector2(0.49f, 0.06f), new Vector2(0.72f, 0.19f));
        paymentButton.onClick.RemoveListener(CloseCharacter);
        paymentButton.onClick.AddListener(OpenPayment);
        paymentButton.gameObject.SetActive(false);
        var overlay = Box("Payment Panel", root.transform, null, Vector2.zero, Vector2.one);
        overlay.color = new Color(0f, 0f, 0f, 0.7f);
        paymentPanel = overlay.gameObject;
        var paymentWindow = Box("Payment Window", overlay.transform, characterWindow, new Vector2(0.3f, 0.3f), new Vector2(0.7f, 0.7f));
        Label("Payment Title", paymentWindow.transform, "결제 안내", new Vector2(0.1f, 0.72f), new Vector2(0.9f, 0.9f), false);
        Label("Account", paymentWindow.transform, "농협 3521981123733", new Vector2(0.08f, 0.38f), new Vector2(0.92f, 0.68f), false);
        paymentCloseButton = PanelButton("Payment Close", paymentWindow.transform, "닫기", new Vector2(0.32f, 0.1f), new Vector2(0.68f, 0.29f));
        paymentCloseButton.onClick.RemoveListener(CloseCharacter);
        paymentCloseButton.onClick.AddListener(ClosePayment);
        paymentPanel.SetActive(false);
        GetComponent<TitleAudioController>()?.RegisterPanel(characterPanel);
        GetComponent<TitleAudioController>()?.RegisterPanel(paymentPanel);
    }

    // 잠긴 카드 선택은 결제 안내만 표시
    private void SelectCharacterCard(int index)
    {
        if (paymentPanel != null && paymentPanel.activeSelf) return;
        for (int i = 0; i < characterCards.Count; i++)
            characterCards[i].color = i == index ? new Color(1f, 0.85f, 0.45f)
                : i == 0 ? new Color(0.96f, 0.91f, 0.73f) : new Color(0.42f, 0.52f, 0.46f);
        paymentButton.gameObject.SetActive(index > 0);
    }

    // 안내창 뒤의 입력 차단
    private void OpenPayment()
    {
        characterScroll.StopMovement();
        characterWindowGroup.interactable = false;
        characterWindowGroup.blocksRaycasts = false;
        paymentPanel.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(paymentCloseButton.gameObject);
    }

    private void ClosePayment()
    {
        paymentPanel.SetActive(false);
        characterWindowGroup.interactable = true;
        characterWindowGroup.blocksRaycasts = true;
        EventSystem.current?.SetSelectedGameObject(paymentButton.gameObject);
    }
    // 이미지와 글자 배치
    private Image Box(string objectName, Transform parent, Sprite sprite, Vector2 min, Vector2 max)
    {
        var image = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.anchorMin = min;
        image.rectTransform.anchorMax = max;
        image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
        image.sprite = sprite;
        return image;
    }

    private void Label(string objectName, Transform parent, string value, Vector2 min, Vector2 max, bool dark)
    {
        var text = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        text.rectTransform.anchorMin = min;
        text.rectTransform.anchorMax = max;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        text.font = characterFont;
        text.text = value;
        text.fontSize = 36;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14;
        text.fontSizeMax = 36;
        text.alignment = TextAlignmentOptions.Center;
        text.color = dark ? new Color(0.16f, 0.17f, 0.14f) : Color.white;
        text.raycastTarget = false;
    }

    private Button PanelButton(string objectName, Transform parent, string label, Vector2 min, Vector2 max)
    {
        var image = Box(objectName, parent, characterConfirm, min, max);
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(CloseCharacter);
        Label("Label", image.transform, label, new Vector2(0.12f, 0.2f), new Vector2(0.88f, 0.8f), true);
        return button;
    }

    // 기본 탱크만 표시하며 해금과 게임 데이터는 변경하지 않음
    private void OpenCharacter()
    {
        if (settingPanel.activeSelf || IsCharacterPanelOpen) return;
        blockedButtons.Clear();
        foreach (Selectable button in titleCanvas.GetComponentsInChildren<Selectable>(true))
        {
            if (!button.interactable || button.transform.IsChildOf(characterPanel.transform)) continue;
            blockedButtons.Add(button);
            button.interactable = false;
        }
        characterPanel.transform.SetAsLastSibling();
        SelectCharacterCard(0);
        characterPanel.SetActive(true);
        Canvas.ForceUpdateCanvases();
        characterScroll.StopMovement();
        characterScroll.horizontalNormalizedPosition = 0f;
        EventSystem.current?.SetSelectedGameObject(characterConfirmButton.gameObject);
    }

    private void CloseCharacter()
    {
        if (paymentPanel.activeSelf) ClosePayment();
        characterPanel.SetActive(false);
        foreach (Selectable button in blockedButtons)
            if (button != null) button.interactable = true;
        blockedButtons.Clear();
        EventSystem.current?.SetSelectedGameObject(characterButton.gameObject);
    }
}
