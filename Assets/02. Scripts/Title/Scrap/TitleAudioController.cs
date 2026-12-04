using UnityEngine;
using UnityEngine.UI;

public class TitleAudioController : MonoBehaviour
{
    [SerializeField] private AudioClip buttonClip;
    [SerializeField] private AudioClip panelOpenClip;
    [SerializeField] private AudioClip fileSelectedClip;
    [SerializeField] private AudioClip bgmClip;
    [SerializeField] private AudioClip engineClip;
    [SerializeField] private AudioClip sandClip;
    [SerializeField] private AudioClip tankFireClip;
    [SerializeField, Range(0f, 1f)] private float tankFireVolume = 0.5f;
    [SerializeField, Range(0f, 1f)] private float drivingVolume = 0.45f;
    [SerializeField, Range(0f, 1f)] private float bgmVolume = 0.55f;
    [SerializeField, Range(0f, 1f)] private float fileSelectedVolume = 0.35f;
    [SerializeField, Range(0f, 1f)] private float buttonVolume = 0.35f;
    [SerializeField, Range(0f, 1f)] private float panelVolume = 0.3f;
    [SerializeField] private GameObject[] panels;

    private const string SoundKey = "Title.Sound.";
    private AudioSource source;
    private AudioSource music;
    private AudioSource engine, sand;
    private float musicFade;
    private Button[] buttons;
    private bool[] panelStates;
    private bool clicked;
    private bool fileSelected;
    private AudioClip noticeClip;
    private AudioClip closeClip;
    private TitleBackgroundController background;

    // 완료·경고 알림은 같은 클릭의 일반 버튼음보다 우선
    public void PlayNotice(string resource) => noticeClip = Resources.Load<AudioClip>(resource);

    // 비활성 패널의 버튼까지 클릭음 연결
    private void Start()
    {
        closeClip = Resources.Load<AudioClip>("UI/Close");
        background = GetComponent<TitleBackgroundController>();
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        // 타이틀 BGM 반복 재생
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.spatialBlend = 0f;
        music.loop = true;
        music.volume = 0f;
        music.clip = bgmClip;
        if (bgmClip != null) music.Play();
        engine = DrivingSource(engineClip);
        sand = DrivingSource(sandClip);
        buttons = GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
            if (button.transform.parent == null || button.transform.parent.name != "Buttons")
                button.onClick.AddListener(QueueClick);

        panelStates = new bool[panels.Length];
        for (int i = 0; i < panels.Length; i++)
            panelStates[i] = panels[i] != null && panels[i].activeInHierarchy;
    }

    // 초기 생성 패널의 열림·닫힘 감지 등록
    public void RegisterPanel(GameObject panel)
    {
        System.Array.Resize(ref panels, panels.Length + 1);
        panels[panels.Length - 1] = panel;
    }

    private void QueueClick() => clicked = true;

    // 주행음 반복 재생
    private AudioSource DrivingSource(AudioClip clip)
    {
        var loop = gameObject.AddComponent<AudioSource>();
        loop.playOnAwake = false;
        loop.loop = true;
        loop.spatialBlend = 0f;
        loop.volume = 0f;
        loop.clip = clip;
        if (clip != null) loop.Play();
        return loop;
    }

    // 파일 선택 확정음 예약
    public void PlayFileSelected() => fileSelected = true;

    // 전체 음향과 효과음 설정을 반영한 발사음
    public void PlayTankFire()
    {
        if (!isActiveAndEnabled || source == null || tankFireClip == null) return;
        source.volume = ChannelVolume(2);
        source.PlayOneShot(tankFireClip, tankFireVolume);
    }

    // 같은 클릭의 패널 열림음과 버튼음 중복 방지
    private void LateUpdate()
    {
        source.volume = ChannelVolume(2);
        // 시작과 씬 전환 시 음악을 부드럽게 조절
        float target = ScrapSceneTransition.IsTransitioning || SceneFadeController.IsTransitioning ? 0f : 1f;
        musicFade = Mathf.MoveTowards(musicFade, target, Time.unscaledDeltaTime / 0.8f);
        music.volume = bgmVolume * ChannelVolume(1) * musicFade;
        engine.volume = sand.volume = background != null && background.IsCrashed ? 0f : drivingVolume * ChannelVolume(2) * musicFade;
        bool opened = false;
        bool closed = false;
        for (int i = 0; i < panels.Length; i++)
        {
            bool active = panels[i] != null && panels[i].activeInHierarchy;
            if (active && !panelStates[i]) opened = true;
            if (!active && panelStates[i]) closed = true;
            panelStates[i] = active;
        }

        AudioClip clip = noticeClip != null ? noticeClip : fileSelected ? fileSelectedClip : opened ? panelOpenClip : closed ? closeClip : clicked ? buttonClip : null;
        if (clip != null && source.volume > 0f)
            source.PlayOneShot(clip, noticeClip != null ? 0.4f : fileSelected ? fileSelectedVolume : opened ? panelVolume : buttonVolume);
        noticeClip = null;
        clicked = false;
        fileSelected = false;
    }

    // 전체 음향과 BGM·SFX 설정을 즉시 반영
    private static float ChannelVolume(int index)
    {
        if (PlayerPrefs.GetInt(SoundKey + "0.Muted", 0) == 1 ||
            PlayerPrefs.GetInt(SoundKey + index + ".Muted", 0) == 1) return 0f;

        return Mathf.Clamp01(PlayerPrefs.GetFloat(SoundKey + "0.Volume", 1f))
            * Mathf.Clamp01(PlayerPrefs.GetFloat(SoundKey + index + ".Volume", 0.7f));
    }

    // 패널 입력과 재생 자원 정리
    private void OnDisable()
    {
        noticeClip = null;
        clicked = false;
        fileSelected = false;
        if (source != null) source.Stop();
        if (music != null) music.Pause();
        if (engine != null) engine.Pause();
        if (sand != null) sand.Pause();
    }

    private void OnEnable()
    {
        musicFade = 0f;
        if (music != null) music.UnPause();
        if (engine != null) engine.UnPause();
        if (sand != null) sand.UnPause();
    }

    private void OnDestroy()
    {
        if (buttons != null)
            foreach (Button button in buttons)
                if (button != null) button.onClick.RemoveListener(QueueClick);
        if (source != null) Destroy(source);
        if (music != null) Destroy(music);
        if (engine != null) Destroy(engine);
        if (sand != null) Destroy(sand);
    }
}
