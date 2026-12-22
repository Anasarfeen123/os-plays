using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    public float walkSpeed = 5f;
    public float lookSensitivity = 2f;
    public float gravity = -9.81f;
    public float jumpHeight = 1.2f;

    [SerializeField] private Transform cameraTransform;
    
    private CharacterController controller;
    private Vector3 velocity;
    private float cameraPitch = 0f;
    private bool controlActive = true;

    /// <summary>Walk input from touch controls this frame (x strafe, y forward), added to the keys.</summary>
    [System.NonSerialized] public Vector2 ExternalMove;

    /// <summary>Turn the view by degrees (touch drag): yaw turns the body, pitch tilts the camera.</summary>
    public void AddLook(float yawDegrees, float pitchDegrees)
    {
        // GRIDLOCK: the menu's LOOK SPEED and INVERT LOOK.
        float speed = Gridlock.Core.GameSettings.LookMultiplier;
        cameraPitch = Mathf.Clamp(cameraPitch - pitchDegrees * speed * Gridlock.Core.GameSettings.LookInvert, -89f, 89f);
        transform.Rotate(Vector3.up * yawDegrees * speed);
    }

    void Start()
    {
        controller = GetComponent<CharacterController>();
        SetControlActive(true);
        
        if (cameraTransform == null)
        {
            Camera cam = GetComponentInChildren<Camera>();
            if (cam != null) cameraTransform = cam.transform;
        }
    }

    void Update()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        bool canLook = WebPointer();
#else
        const bool canLook = true;
#endif
        if (!controlActive) return;

        if (canLook) Look();
        Move();
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    // GRIDLOCK: in a browser the page, not the game, decides who has the mouse. It is only captured on a click, Esc always
    // releases it (often without telling the game), and the first movement after a capture can be a jump across the screen.
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern int OSPlaysPointerLocked();
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void OSPlaysLookHint(int show);
    const int SettleFrames = 4;
    const float CaptureTimeout = 1f; // seconds the browser gets to answer a capture request
    float captureAskedAt = float.NegativeInfinity;
    bool pointerWasLocked;
    int hintShown = -1, lockedFrames;

    /// <summary>Keeps the mouse capture and the pause menu in step with the browser; true when the mouse may turn the view.</summary>
    bool WebPointer()
    {
        WebGLInput.stickyCursorLock = false;
        bool locked = OSPlaysPointerLocked() != 0;
        lockedFrames = locked ? lockedFrames + 1 : 0;
        if (pointerWasLocked && !locked && controlActive)
        {
            var menu = Gridlock.UI.SystemMenu.Instance; // the player pressed Esc: open the menu, as on the desktop
            if (menu != null && !menu.IsOpen) menu.Open();
        }
        else if (controlActive && !locked)
        {
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !OverScreenButton(Mouse.current.position.ReadValue()))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.lockState = CursorLockMode.Locked;
                captureAskedAt = Time.unscaledTime;
            }
            else if (Cursor.lockState == CursorLockMode.Locked && Time.unscaledTime - captureAskedAt > CaptureTimeout)
            {
                // Asked for but never given: hand the pointer back, so the tour and menu buttons can be clicked.
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
        pointerWasLocked = locked;

        int hint = controlActive && !locked && Time.timeScale > 0f && !Application.isMobilePlatform ? 1 : 0;
        if (hint != hintShown) OSPlaysLookHint(hintShown = hint);
        return lockedFrames > SettleFrames;
    }

    readonly System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> hits = new();

    /// <summary>Is a tour or menu button under the pointer? The crosshair and signs in the room don't count.</summary>
    bool OverScreenButton(Vector2 point)
    {
        var events = UnityEngine.EventSystems.EventSystem.current;
        if (events == null) return false;
        hits.Clear();
        events.RaycastAll(new UnityEngine.EventSystems.PointerEventData(events) { position = point }, hits);
        foreach (var hit in hits)
        {
            var button = hit.gameObject.GetComponentInParent<UnityEngine.UI.Selectable>();
            if (button == null) continue;
            var canvas = button.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.rootCanvas.renderMode != RenderMode.WorldSpace) return true;
        }
        return false;
    }

    void OnDestroy() => OSPlaysLookHint(0);
#endif

    public void SetControlActive(bool active)
    {
        controlActive = active;
        if (active)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void Look()
    {
        if (cameraTransform == null) return;

        float mouseX = 0f;
        float mouseY = 0f;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            // GRIDLOCK: the menu's LOOK SPEED and INVERT LOOK.
            Vector2 moved = Mouse.current.delta.ReadValue();
#if UNITY_WEBGL && !UNITY_EDITOR
            // GRIDLOCK: browsers sometimes report one false jump across the screen while the mouse is captured.
            if (moved.magnitude > Screen.width * 0.25f) moved = Vector2.zero;
#endif
            Vector2 delta = moved * (lookSensitivity * 0.1f * Gridlock.Core.GameSettings.LookMultiplier);
            delta.y *= Gridlock.Core.GameSettings.LookInvert;
            mouseX = delta.x;
            mouseY = delta.y;
        }
#else
        mouseX = Input.GetAxis("Mouse X") * lookSensitivity;
        mouseY = Input.GetAxis("Mouse Y") * lookSensitivity;
#endif

        cameraPitch -= mouseY;
        cameraPitch = Mathf.Clamp(cameraPitch, -89f, 89f);

        cameraTransform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
        transform.Rotate(Vector3.up * mouseX);
    }

    private void Move()
    {
        bool isGrounded = controller.isGrounded;
        
        if (isGrounded && velocity.y < 0)
        {
            velocity.y = -2f;
        }

        float moveX = 0f;
        float moveZ = 0f;
        bool jumpPressed = false;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) moveZ += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) moveZ -= 1f;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) moveX += 1f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) moveX -= 1f;
            jumpPressed = Keyboard.current.spaceKey.wasPressedThisFrame;
        }
#else
        moveX = Input.GetAxis("Horizontal");
        moveZ = Input.GetAxis("Vertical");
        jumpPressed = Input.GetButtonDown("Jump");
#endif

        moveX += ExternalMove.x;
        moveZ += ExternalMove.y;
        Vector3 move = transform.right * moveX + transform.forward * moveZ;
        if (move.sqrMagnitude > 1f) move.Normalize();
        controller.Move(move * walkSpeed * Time.deltaTime);

        if (jumpPressed && isGrounded)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}

