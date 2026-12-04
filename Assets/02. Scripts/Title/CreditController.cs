using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

public sealed class CreditController : MonoBehaviour
{
    [SerializeField] TMP_FontAsset font;
    [SerializeField] Sprite returnButtonSprite;
    [SerializeField, Min(1f)] float scrollSpeed = 75f;
    [SerializeField, TextArea(10, 30)] string credits;
    RectTransform canvasRect, textRect;
    float textHeight, scrollPosition;
    Button returnButton;
    bool finished;

    // 크레딧 화면 구성
    void Start()
    {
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
        text.text = credits;
        text.raycastTarget = false;
        textRect = text.rectTransform;
        textRect.anchorMin = new Vector2(0.08f, 0f);
        textRect.anchorMax = new Vector2(0.92f, 0f);
        textRect.pivot = new Vector2(0.5f, 1f);
        Canvas.ForceUpdateCanvases();
        textHeight = text.GetPreferredValues(credits, textRect.rect.width, Mathf.Infinity).y;
        textRect.sizeDelta = new Vector2(0f, textHeight);
        BuildReturnButton();
        scrollPosition = -60f;
        textRect.anchoredPosition = new Vector2(0f, scrollPosition);
    }

    // 크레딧 종료 후 복귀 버튼 표시
    void BuildReturnButton()
    {
        var image = new GameObject("Return To Title", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Image>();
        image.transform.SetParent(canvasRect, false);
        image.sprite = returnButtonSprite;
        image.rectTransform.anchorMin = new Vector2(0.33f, 0.42f);
        image.rectTransform.anchorMax = new Vector2(0.67f, 0.56f);
        image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
        returnButton = image.GetComponent<Button>();
        returnButton.targetGraphic = image;
        returnButton.onClick.AddListener(ReturnToTitle);
        var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(image.transform, false);
        label.rectTransform.anchorMin = new Vector2(0.08f, 0.15f);
        label.rectTransform.anchorMax = new Vector2(0.92f, 0.85f);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.font = font;
        label.text = "타이틀로 돌아가기";
        label.enableAutoSizing = true;
        label.fontSizeMin = 18;
        label.fontSizeMax = 42;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.16f, 0.17f, 0.14f);
        label.raycastTarget = false;
        returnButton.gameObject.SetActive(false);
    }

    // 중복 클릭을 막고 타이틀로 복귀
    void ReturnToTitle()
    {
        if (SceneFadeController.IsTransitioning) return;
        SceneFadeController.LoadScene("Assets/00. Scenes/Title.unity", 0.4f);
        if (SceneFadeController.IsTransitioning) returnButton.interactable = false;
    }

    // 모든 문구가 화면을 벗어날 때까지 스크롤
    void Update()
    {
        if (textRect == null || finished || SceneFadeController.IsTransitioning) return;
        float end = canvasRect.rect.height + textHeight + 60f;
        scrollPosition = Mathf.Min(end, scrollPosition + scrollSpeed * Time.unscaledDeltaTime);
        textRect.anchoredPosition = new Vector2(0f, scrollPosition);
        if (scrollPosition < end) return;
        finished = true;
        textRect.gameObject.SetActive(false);
        returnButton.gameObject.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(returnButton.gameObject);
    }
}
