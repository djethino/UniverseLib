using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UniverseLib.UI;

namespace UniverseLib.Input
{
    /// <summary>
    /// A universal Input handler which works with both legacy Input and the new InputSystem.
    /// </summary>
    public static class InputManager
    {
        /// <summary>
        /// The current Input package which is being used by the game.
        /// </summary>
        public static InputType CurrentType { get; private set; }

        internal static IHandleInput inputHandler;

        #region Internal Init

        internal static void Init()
        {
            InitHandler();
            InitKeycodes();
            CursorUnlocker.Init();
            EventSystemHelper.Init();
            // After InitHandler: it is what establishes whether legacy Input is even present.
            // Patches only — nothing is captured until a consumer sets InputCapture.ShouldCapture.
            InputCapture.Init();
        }

        private static void InitHandler()
        {
            // First, just try to use the legacy input, see if its working.
            // The InputSystem package may be present but not actually activated, so we can find out this way.

            // With BepInEx Il2CppInterop, for some reason InputLegacyModule may be loaded but our ReflectionUtility doesn't cache it?
            // No idea why or what is happening but this solves it for now.
            if (ReflectionUtility.GetTypeByName("UnityEngine.Input") == null)
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm.FullName.Contains("UnityEngine.InputLegacyModule"))
                    {
                        ReflectionUtility.CacheTypes(asm);
                        break;
                    }
                } 
            }

            if (LegacyInput.TInput != null)
            {
                try
                {
                    LegacyInput legacy = new();

                    // make sure its working. When it cannot be asked safely and there is no InputSystem to fall
                    // back to, legacy Input is all this game has: the Input System package is what turns it off.
                    bool? answers = legacy.Answers();
                    if (answers == true || (answers == null && InputSystem.TKeyboard == null))
                    {
                        inputHandler = legacy;
                        CurrentType = InputType.Legacy;
                        Universe.Log("Initialized Legacy Input support");
                        return;
                    }
                }
                catch 
                {
                    // It's not working, we'll fall back to InputSystem.
                }
            }

            if (InputSystem.TKeyboard != null)
            {
                try
                {
                    inputHandler = new InputSystem();
                    CurrentType = InputType.InputSystem;
                    Universe.Log("Initialized new InputSystem support.");
                    return;
                }
                catch (Exception ex)
                {
                    Universe.Log(ex);
                }
            }

            Universe.LogWarning("Could not find any Input Module Type!");
            inputHandler = new NoInput();
            CurrentType = InputType.None;
        }

        private static void InitKeycodes()
        {
            // Cache keycodes for rebinding

            Array keycodes = Enum.GetValues(typeof(KeyCode));
            List<KeyCode> list = new();
            foreach (KeyCode kc in keycodes)
            {
                string s = kc.ToString();
                if (!s.Contains("Mouse") && !s.Contains("Joystick"))
                    list.Add(kc);
            }
            allKeycodes = list.ToArray();
        }

        #endregion

        // ~~~~~~ Main Input API ~~~~~~

        /// <summary>
        /// The current user Cursor position, with (0,0) being the bottom-left of the game display window.
        /// </summary>
        public static Vector3 MousePosition
        {
            get
            {
                if (Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                    return Vector2.zero;

                return inputHandler.MousePosition;
            }
        }

        /// <summary>
        /// The current mouse scroll delta from this frame. x is horizontal, y is vertical.
        /// </summary>
        public static Vector2 MouseScrollDelta
        {
            get
            {
                if (Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                    return Vector2.zero;

                return inputHandler.MouseScrollDelta;
            }
        }

        /// <summary>
        /// This frame's wheel as it was BEFORE <see cref="UniversalUI"/> reset the axes against
        /// click-through — for a consumer that reads it later in the frame.
        /// </summary>
        /// <remarks>
        /// ⚠ UniversalUI.Update resets every axis when the wheel turns over a menu, so the game
        /// underneath does not zoom or scroll too. Anything reading <see cref="MouseScrollDelta"/>
        /// after that sees zero: the EventSystem got its turn first and scrolled the page, while a
        /// mod's own per-frame read of the wheel (a slider under the pointer) never saw a single
        /// turn. The value is noted just before the reset and served for the rest of that frame.
        /// </remarks>
        public static Vector2 FrameScrollDelta
            => frameWheelAt == Time.frameCount ? frameWheel : MouseScrollDelta;

        static Vector2 frameWheel;
        static int frameWheelAt = -1;

        /// <summary>Noted by UniversalUI.Update before it resets the axes.</summary>
        internal static void NoteFrameWheel(Vector2 wheel)
        {
            frameWheel = wheel;
            frameWheelAt = Time.frameCount;
        }

        /// <summary>
        /// Returns true if the provided KeyCode was pressed this frame. 
        /// Translates KeyCodes into Key if InputSystem is being used.
        /// </summary>
        public static bool GetKeyDown(KeyCode key)
        {
            if (Rebinding || Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                return false;

            if (key == KeyCode.None)
                return false;
            return inputHandler.GetKeyDown(key);
        }

        /// <summary>
        /// Returns true if the provided KeyCode is being held down (not necessarily just pressed). 
        /// Translates KeyCodes into Key if InputSystem is being used.
        /// </summary>
        public static bool GetKey(KeyCode key)
        {
            if (Rebinding || Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                return false;

            if (key == KeyCode.None)
                return false;
            return inputHandler.GetKey(key);
        }

        /// <summary>
        /// Returns true if the provided KeyCode was released this frame.
        /// Translates KeyCodes into Key if InputSystem is being used.
        /// </summary>
        public static bool GetKeyUp(KeyCode key)
        {
            if (Rebinding || Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                return false;

            if (key == KeyCode.None)
                return false;
            return inputHandler.GetKeyUp(key);
        }

        /// <summary>
        /// Returns true if the provided mouse button was pressed this frame.
        /// <br/>0 = left, 1 = right, 2 = middle, 3 = back, 4 = forward.
        /// </summary>
        public static bool GetMouseButtonDown(int btn)
        {
            if (Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                return false;

            return inputHandler.GetMouseButtonDown(btn);
        }

        /// <summary>
        /// Returns true if the provided mouse button is being held down (not necessarily just pressed).
        /// <br/>0 = left, 1 = right, 2 = middle, 3 = back, 4 = forward.
        /// </summary>
        public static bool GetMouseButton(int btn)
        {
            if (Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                return false;

            return inputHandler.GetMouseButton(btn);
        }

        /// <summary>
        /// Returns true if the provided mouse button was released this frame. 
        /// <br/>0 = left, 1 = right, 2 = middle, 3 = back, 4 = forward.
        /// </summary>
        public static bool GetMouseButtonUp(int btn)
        {
            if (Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                return false;

            return inputHandler.GetMouseButtonUp(btn);
        }

        /// <summary>
        /// Calls the equivalent method for the current <see cref="InputType"/> to reset the Input axes.
        /// </summary>
        public static void ResetInputAxes()
        {
            if (Universe.CurrentGlobalState != Universe.GlobalState.SetupCompleted)
                return;

            inputHandler.ResetInputAxes();
        }

        // ~~~~~~ Rebinding ~~~~~~

        /// <summary>
        /// Whether anything is currently using the Rebinding feature. If no UI is showing, this will return false.
        /// </summary>
        public static bool Rebinding 
        {
            get => isRebinding && UniversalUI.AnyUIShowing;
            set => isRebinding = value;
        }
        static bool isRebinding;

        /// <summary>
        /// The last pressed Key during rebinding.
        /// </summary>
        public static KeyCode? LastRebindKey { get; set; }

        internal static IEnumerable<KeyCode> allKeycodes;
        internal static Action<KeyCode> onRebindPressed;
        internal static Action<KeyCode?> onRebindFinished;

        internal static void Update()
        {
            InputCapture.Tick();

            if (Rebinding)
            {
                KeyCode? kc = GetCurrentKeyDown();
                if (kc != null)
                {
                    LastRebindKey = kc;
                    onRebindPressed?.Invoke((KeyCode)kc);
                }
            }
        }

        internal static KeyCode? GetCurrentKeyDown()
        {
            foreach (KeyCode kc in allKeycodes)
            {
                if (inputHandler.GetKeyDown(kc))
                    return kc;
            }

            return null;
        }

        /// <summary>
        /// Begins the Rebinding process, keys pressed will be recorded. Call <see cref="EndRebind"/> to finish rebinding.
        /// </summary>
        /// <param name="onSelection">Will be invoked whenever any key is pressed, even if rebinding has not finished yet.</param>
        /// <param name="onFinished">Invoked when EndRebind is called.</param>
        public static void BeginRebind(Action<KeyCode> onSelection, Action<KeyCode?> onFinished)
        {
            if (Rebinding)
                return;

            onRebindPressed = onSelection;
            onRebindFinished = onFinished;

            Rebinding = true;
            LastRebindKey = null;
        }

        /// <summary>
        /// Call this to finish Rebinding. The onFinished Action supplied to <see cref="BeginRebind"/> will be invoked if we are currently Rebinding.
        /// </summary>
        public static void EndRebind()
        {
            if (!Rebinding)
                return;

            Rebinding = false;
            onRebindFinished?.Invoke(LastRebindKey);

            onRebindFinished = null;
            onRebindPressed = null;
        }
    }
}