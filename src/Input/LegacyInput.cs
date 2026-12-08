using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UniverseLib.Runtime;
using UniverseLib.UI;
using UniverseLib.Utility;
#if INTEROP
using IL2CPPUtils = Il2CppInterop.Common.Il2CppInteropUtils;
#endif
#if UNHOLLOWER
using IL2CPPUtils = UnhollowerBaseLib.UnhollowerUtils;
#endif

namespace UniverseLib.Input
{
    public class LegacyInput : IHandleInput
    {
#if MONO
        // ILRepack-friendly access to BaseInputModule's private m_EventSystem field.
        static readonly AmbiguousMemberHandler<BaseInputModule, EventSystem> m_EventSystem_handler
            = new(true, true, "m_EventSystem");
#endif

        public LegacyInput()
        {
            p_mousePosition = TInput.GetProperty("mousePosition");
            p_mouseDelta = TInput.GetProperty("mouseScrollDelta");
            m_getKey = TInput.GetMethod("GetKey", new Type[] { typeof(KeyCode) });
            m_getKeyDown = TInput.GetMethod("GetKeyDown", new Type[] { typeof(KeyCode) });
            m_getKeyUp = TInput.GetMethod("GetKeyUp", new Type[] { typeof(KeyCode) });
            m_getMouseButton = TInput.GetMethod("GetMouseButton", new Type[] { typeof(int) });
            m_getMouseButtonDown = TInput.GetMethod("GetMouseButtonDown", new Type[] { typeof(int) });
            m_getMouseButtonUp = TInput.GetMethod("GetMouseButtonUp", new Type[] { typeof(int) });
            m_resetInputAxes = TInput.GetMethod("ResetInputAxes", ArgumentUtility.EmptyTypes);
        }

        public static Type TInput => t_Input ??= ReflectionUtility.GetTypeByName("UnityEngine.Input");
        private static Type t_Input;

        private static PropertyInfo p_mousePosition;
        private static PropertyInfo p_mouseDelta;
        private static MethodInfo m_getKey;
        private static MethodInfo m_getKeyDown;
        private static MethodInfo m_getKeyUp;
        private static MethodInfo m_getMouseButton;
        private static MethodInfo m_getMouseButtonDown;
        private static MethodInfo m_getMouseButtonUp;
        private static MethodInfo m_resetInputAxes;

        public Vector2 MousePosition => (Vector3)p_mousePosition.GetValue(null, null);
        public Vector2 MouseScrollDelta => (Vector2)p_mouseDelta.GetValue(null, null);

        // Every read below goes through UnityEngine.Input, which InputCapture may be patching to
        // answer "nothing pressed" for the game. These reads are NOT the game's: they are how the
        // consumer's own hotkeys are detected — including the one that closes the menu. Reading
        // them under Bypass is what keeps that key working while the game's copy of it is taken.
        static T Own<T>(Func<T> read)
        {
            bool previous = InputCapture.Bypass;
            InputCapture.Bypass = true;
            try { return read(); }
            finally { InputCapture.Bypass = previous; }
        }

        public bool GetKey(KeyCode key) => Own(() => (bool)m_getKey.Invoke(null, new object[] { key }));
        public bool GetKeyDown(KeyCode key) => Own(() => (bool)m_getKeyDown.Invoke(null, new object[] { key }));
        public bool GetKeyUp(KeyCode key) => Own(() => (bool)m_getKeyUp.Invoke(null, new object[] { key }));

        public bool GetMouseButton(int btn) => Own(() => (bool)m_getMouseButton.Invoke(null, new object[] { btn }));
        public bool GetMouseButtonDown(int btn) => Own(() => (bool)m_getMouseButtonDown.Invoke(null, new object[] { btn }));
        public bool GetMouseButtonUp(int btn) => Own(() => (bool)m_getMouseButtonUp.Invoke(null, new object[] { btn }));

        /// <summary>
        /// Whether legacy Input answers in this game: with the Input System package as its only active input handling,
        /// every Input call throws. Null when no question can be asked without risking the process.
        /// </summary>
        internal bool? Answers()
        {
            MethodInfo probe = m_getKeyDown;
#if CPP
            // A method the game's build still holds is called through il2cpp_runtime_invoke, which hands a throw back
            // as an exception. One the game never used was stripped, and the interop layer calls its internal call
            // straight into the engine: a throw there is a C++ exception crossing .NET frames, which Windows turns into
            // an exception and macOS and Linux answer by ending the process.
            MethodInfo kept = new[] { m_getKey, m_getKeyDown, m_getKeyUp }
                .FirstOrDefault(m => m != null && IL2CPPUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m) != null);
            if (kept != null)
                probe = kept;
            else if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return null;
#endif
            try
            {
                Own(() => probe.Invoke(null, new object[] { KeyCode.F5 }));
                return true;
            }
            catch (TargetInvocationException refused)
            {
                Universe.Log($"Legacy Input does not answer in this game: {refused.InnerException?.Message}");
                return false;
            }
        }

        public void ResetInputAxes() => m_resetInputAxes.Invoke(null, ArgumentUtility.EmptyArgs);

        // UI Input module

        public BaseInputModule UIInputModule => inputModule;
        internal StandaloneInputModule inputModule;

        public void AddUIInputModule()
        {
            inputModule = UniversalUI.CanvasRoot.gameObject.AddComponent<StandaloneInputModule>();
#if MONO
            m_EventSystem_handler.SetValue(inputModule, UniversalUI.EventSys);
#else
            inputModule.m_EventSystem = UniversalUI.EventSys;
#endif
        }

        public void ActivateModule()
        {
            try
            {
                inputModule.ActivateModule();
            }
            catch (Exception ex)
            {
                Universe.LogWarning($"Exception enabling StandaloneInputModule: {ex}");
            }
        }
    }
}