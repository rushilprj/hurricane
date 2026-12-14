using UnityEngine;
using UnityEngine.Video;

public class SplashController : MonoBehaviour
{
    public VideoPlayer videoPlayer;
    public GameObject splashPanel;
    public GameObject loginPanel;

    void Start()
    {
        // Game shuru hote hi check karega ki video kab khatam ho rahi hai
        if (videoPlayer != null)
        {
            videoPlayer.loopPointReached += OnVideoFinished;
        }
    }

    void OnVideoFinished(VideoPlayer vp)
    {
        // Jaise hi 9 sec ki video khatam hogi, ye chalega:
        splashPanel.SetActive(false); // Splash screen chhup jayegi
        loginPanel.SetActive(true);   // Login screen aa jayegi
    }
}