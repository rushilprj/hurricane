using UnityEngine;

public class LinkOpener : MonoBehaviour
{
    public string privacyPolicyURL = "https://www.google.com"; // Yahan apna link daal sakte ho

    public void OpenPrivacyPolicy()
    {
        Application.OpenURL(privacyPolicyURL);
        Debug.Log("Webpage Opened!");
    }
}