using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class ButtonColorEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    private Image buttonImage;

    [Header("Premium Color Settings")]
    [Tooltip("Normal state: Transparent Glass look")]
    public Color normalColor = new Color(1f, 1f, 1f, 0.08f); 

    [Tooltip("Hover state: Premium Neon Cyan Glow")]
    public Color hoverColor = new Color(0.0f, 0.95f, 1f, 0.25f); 

    [Tooltip("Press state: Solid Neon Blue on click")]
    public Color pressColor = new Color(0.0f, 0.6f, 1f, 0.5f); 

    [Header("Smoothness Speed")]
    public float colorTransitionSpeed = 10f;

    private Color targetColor;

    void Start()
    {
        // Button ki Image component ka reference lete hain
        buttonImage = GetComponent<Image>();
        
        if (buttonImage != null)
        {
            buttonImage.color = normalColor;
        }
        targetColor = normalColor;
    }

    void Update()
    {
        // Har frame par color ko smoothly target color par blend karega
        if (buttonImage != null)
        {
            buttonImage.color = Color.Lerp(buttonImage.color, targetColor, Time.deltaTime * colorTransitionSpeed);
        }
    }

    // Mouse upar aane par (Hover)
    public void OnPointerEnter(PointerEventData eventData)
    {
        targetColor = hoverColor;
    }

    // Mouse bahar jaane par (Normal)
    public void OnPointerExit(PointerEventData eventData)
    {
        targetColor = normalColor;
    }

    // Click dabane par (Press)
    public void OnPointerDown(PointerEventData eventData)
    {
        targetColor = pressColor;
    }

    // Click chhodne par
    public void OnPointerUp(PointerEventData eventData)
    {
        targetColor = hoverColor;
    }
}