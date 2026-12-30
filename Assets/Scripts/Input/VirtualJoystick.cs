using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Reusable on-screen virtual joystick for mobile touch and mouse drag input.
/// Supports both fixed and floating (dynamic origin) modes.
/// </summary>
public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [Header("References")]
    [SerializeField] private RectTransform background;
    [SerializeField] private RectTransform handle;

    [Header("Settings")]
    [SerializeField, Range(0f, 1f)] private float deadZone = 0.08f;
    [SerializeField] private float handleRange = 1f;
    [SerializeField] private bool isFloating = false;

    private Vector2 _inputVector;
    private Vector2 _defaultBackgroundPos;
    private Camera _uiCamera;
    private Canvas _parentCanvas;

    /// <summary>Normalized joystick direction in [-1, 1] on X and Y.</summary>
    public Vector2 InputVector => _inputVector;
    public float Horizontal => _inputVector.x;
    public float Vertical => _inputVector.y;
    public bool IsPressed { get; private set; }

    private void Awake()
    {
        if (background == null)
            background = GetComponent<RectTransform>();

        if (background != null)
            _defaultBackgroundPos = background.anchoredPosition;

        _parentCanvas = GetComponentInParent<Canvas>();
        if (_parentCanvas != null && _parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            _uiCamera = _parentCanvas.worldCamera;
    }

    private void OnDisable()
    {
        ResetJoystick();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        IsPressed = true;

        if (isFloating && background != null && background.parent is RectTransform parentRect)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRect,
                    eventData.position,
                    eventData.pressEventCamera ?? _uiCamera,
                    out Vector2 localPoint))
            {
                background.anchoredPosition = localPoint;
            }
        }

        OnDrag(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (background == null) return;

        Camera cam = eventData.pressEventCamera ?? _uiCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(background, eventData.position, cam, out Vector2 localPoint))
            return;

        Vector2 radius = background.sizeDelta * 0.5f;
        if (radius.x <= 0.001f || radius.y <= 0.001f)
            return;

        Vector2 normalized = new Vector2(localPoint.x / radius.x, localPoint.y / radius.y);
        if (normalized.magnitude > 1f)
            normalized.Normalize();

        _inputVector = normalized.magnitude < deadZone ? Vector2.zero : normalized;

        if (handle != null)
            handle.anchoredPosition = _inputVector * (radius * handleRange);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        ResetJoystick();
    }

    public void ResetJoystick()
    {
        IsPressed = false;
        _inputVector = Vector2.zero;

        if (handle != null)
            handle.anchoredPosition = Vector2.zero;

        if (isFloating && background != null)
            background.anchoredPosition = _defaultBackgroundPos;
    }
}
