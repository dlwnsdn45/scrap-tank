using UnityEngine;

public class StartGameController : MonoBehaviour
{
    [SerializeField] private SaveFilePanelController saveFiles;

    [SerializeField, Min(0f)] private float fadeDuration = 0.4f;
    [SerializeField] private ScrapSceneTransition.Assets transitionAssets = new ScrapSceneTransition.Assets();
    [SerializeField] private string sceneName = "Ingame";

    // 미선택 시 파일 1로 바로 시작
    public void StartGame()
    {
        if (SceneFadeController.IsTransitioning || ScrapSceneTransition.IsTransitioning || KonamiExplosionController.IsPlaying || TitleMagnetController.IsPlaying) return;
        saveFiles.EnsureDefaultSelection();

        ScrapSceneTransition.LoadScene(sceneName, transitionAssets, fadeDuration);
    }
}
