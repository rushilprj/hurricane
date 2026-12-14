using UnityEngine;
using UnityEngine.EventSystems;

public class Button3DEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("3D Scale Settings")]
    public Vector3 hoverScale = new Vector3(1.05f, 1.05f, 1.05f); // Hover par thoda bada
    public Vector3 pressScale = new Vector3(0.95f, 0.95f, 0.95f); // Click par thoda chota (Press)
    public float transitionSpeed = 12f; // Smoothness speed

    private Vector3 startScale;
    private Vector3 targetScale;

    void Start()
    {
        // Button ka original size save kar lo
        startScale = transform.localScale;
        targetScale = startScale;
    }

    void Update()
    {
        // Har frame scale ko smoothly target scale par le jayega (Lerp Effect)
        transform.localScale = Vector3.Lerp(transform.localScale, targetScale, Time.deltaTime * transitionSpeed);
    }

    // Jab mouse button ke upar aayega
    public void OnPointerEnter(PointerEventData eventData)
    {
        targetScale = hoverScale;
    }

    // Jab mouse button se bahar jayega
    public void OnPointerExit(PointerEventData eventData)
    {
        targetScale = startScale;
    }

    // Jab button par click (Press) karenge
    public void OnPointerDown(PointerEventData eventData)
    {
        targetScale = pressScale;
    }

    // Jab click chhodenge
    public void OnPointerUp(PointerEventData eventData)
    {
        targetScale = hoverScale;
    }
}