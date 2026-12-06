using UnityEngine;
#if ROOTVIEW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RootView.Player
{
    /// <summary>
    /// What the player is asking for this frame, read from whichever input handling the project has
    /// switched on. Nothing else in RootView touches a keyboard or a mouse in play mode.
    ///
    /// The keys are the ones a first-person game leads one to expect: W A S D to move, Space up and
    /// Shift down, Ctrl to go fast; the mouse looks around while a button is held. Tab shows and
    /// hides what is drawn over the game.
    /// </summary>
    public struct PlayInput
    {
        /// <summary>Right and forward, each -1 to 1.</summary>
        public Vector2 Move;
        /// <summary>Up (+1) or down (-1).</summary>
        public float Rise;
        public bool Fast;
        /// <summary>How far the pointer moved this frame, in pixels, whether or not a button is held.</summary>
        public Vector2 PointerDelta;
        /// <summary>The left button went down this frame; the left or the right button is down.</summary>
        public bool LeftPressed, LeftHeld, RightHeld;
        /// <summary>The wheel, in notches (a trackpad's glide in fractions of one), positive away from the user.</summary>
        public float Zoom;

        /// <summary>How much nearer (or further) a notch of the wheel takes a camera: a sixth of the distance.</summary>
        public const float ZoomPerNotch = 0.18f;

        /// <summary>A distance after the wheel's turn this frame: nearer for a turn away from the user.</summary>
        public float Zoomed(float distance, float nearest, float furthest) =>
            Mathf.Clamp(distance * Mathf.Exp(-Zoom * ZoomPerNotch), nearest, furthest);
        public bool TogglePerspective, TogglePanel, Release, Home;
        /// <summary>The camera's next mode (C), the parts' names (N) and the magnetic field (F) shown or hidden.</summary>
        public bool NextCamera, ToggleNames, ToggleField;
        /// <summary>The event player: play or pause (P), the event after (] or Page Down) and before ([ or Page Up).</summary>
        public bool PlayPause, NextEvent, PreviousEvent;
        public Vector2 Pointer;
        public bool Available;

        public static PlayInput Read()
        {
            var input = new PlayInput();
#if ROOTVIEW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            Keyboard keys = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keys != null)
            {
                input.Available = true;
                float x = (keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1f : 0f);
                float y = (keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1f : 0f);
                input.Move = new Vector2(x, y);
                input.Rise = (keys.spaceKey.isPressed || keys.eKey.isPressed ? 1f : 0f) - (keys.leftShiftKey.isPressed || keys.qKey.isPressed ? 1f : 0f);
                input.Fast = keys.leftCtrlKey.isPressed || keys.rightCtrlKey.isPressed || keys.rightShiftKey.isPressed;
                input.TogglePerspective = keys.vKey.wasPressedThisFrame || keys.f5Key.wasPressedThisFrame;
                input.TogglePanel = keys.tabKey.wasPressedThisFrame || keys.f1Key.wasPressedThisFrame;
                input.Release = keys.escapeKey.wasPressedThisFrame;
                input.Home = keys.hKey.wasPressedThisFrame;
                input.NextCamera = keys.cKey.wasPressedThisFrame;
                input.ToggleNames = keys.nKey.wasPressedThisFrame;
                input.ToggleField = keys.fKey.wasPressedThisFrame;
                input.PlayPause = keys.pKey.wasPressedThisFrame;
                input.NextEvent = keys.rightBracketKey.wasPressedThisFrame || keys.pageDownKey.wasPressedThisFrame;
                input.PreviousEvent = keys.leftBracketKey.wasPressedThisFrame || keys.pageUpKey.wasPressedThisFrame;
            }
            if (mouse != null)
            {
                input.Available = true;
                input.Pointer = mouse.position.ReadValue();
                input.PointerDelta = mouse.delta.ReadValue();
                input.LeftPressed = mouse.leftButton.wasPressedThisFrame;
                input.LeftHeld = mouse.leftButton.isPressed;
                input.RightHeld = mouse.rightButton.isPressed;
                // a notch is 1 where the Input System makes the wheel the same on every platform (its
                // default), else the platform's own range: 120 a notch
                float scroll = mouse.scroll.ReadValue().y;
                input.Zoom = InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.UniformAcrossAllPlatforms ? scroll : scroll / 120f;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            input.Available = true;
            input.Move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            input.Rise = (Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.Q) ? 1f : 0f);
            input.Fast = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.RightShift);
            input.TogglePerspective = Input.GetKeyDown(KeyCode.V) || Input.GetKeyDown(KeyCode.F5);
            input.TogglePanel = Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.F1);
            input.Release = Input.GetKeyDown(KeyCode.Escape);
            input.Home = Input.GetKeyDown(KeyCode.H);
            input.NextCamera = Input.GetKeyDown(KeyCode.C);
            input.ToggleNames = Input.GetKeyDown(KeyCode.N);
            input.ToggleField = Input.GetKeyDown(KeyCode.F);
            input.PlayPause = Input.GetKeyDown(KeyCode.P);
            input.NextEvent = Input.GetKeyDown(KeyCode.RightBracket) || Input.GetKeyDown(KeyCode.PageDown);
            input.PreviousEvent = Input.GetKeyDown(KeyCode.LeftBracket) || Input.GetKeyDown(KeyCode.PageUp);
            input.Pointer = Input.mousePosition;
            input.PointerDelta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 12f;
            input.LeftPressed = Input.GetMouseButtonDown(0);
            input.LeftHeld = Input.GetMouseButton(0);
            input.RightHeld = Input.GetMouseButton(1);
            input.Zoom = Input.mouseScrollDelta.y; // a notch is about 1
#endif
            return input;
        }
    }
}
