using System;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PotionCraftTouchFix
{
    /// <summary>
    /// Potion Craft używa wyłącznie nowego Input System, który nie zamienia dotyku
    /// na kliknięcie myszy. Plugin czyta Touchscreen.current i wstrzykuje
    /// odpowiadający mu stan do wirtualnej myszy (Mouse.current).
    /// Nie używa klasy UnityEngine.Input (rzuca wyjątek w tej grze).
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class TouchFixPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "pl.potioncraft.touchfix";
        public const string PluginName = "Potion Craft Touch Fix";
        public const string PluginVersion = "0.4.0";

        private const int MinHoldFrames = 2;

        private ConfigEntry<bool> _enabled;
        private ConfigEntry<bool> _verbose;
        private ConfigEntry<bool> _disablePressAndHold;
        private ConfigEntry<bool> _blockSystemMouse;

        private bool _buttonDown;
        private int _pressFrame;
        private float _pressTime;
        private Vector2 _lastPos;
        private UnityEngine.InputSystem.TouchPhase _lastPhase;
        private bool _loggedDevices;
        private bool _warnedExternalReset;
        private float _nextWindowSetup;
        private int _blockedThisTouch;
        private int _blockedLogged;

        #region Windows: wyłączenie gestu "przytrzymaj = prawy klik"

        // Przytrzymanie palca w miejscu uruchamia w Windows gest prawego kliknięcia,
        // który potrafi anulować dotyk (gra widzi to jako puszczenie przedmiotu).
        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetProp(IntPtr hWnd, string lpString, IntPtr hData);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowFeedbackSetting(IntPtr hwnd, int feedback, uint flags, uint size, ref int config);

        private const int FEEDBACK_TOUCH_PRESSANDHOLD = 9;
        private const int FEEDBACK_TOUCH_RIGHTTAP = 10;
        private const int FEEDBACK_PEN_PRESSANDHOLD = 5;
        private const int FEEDBACK_PEN_RIGHTTAP = 6;
        private static readonly IntPtr TABLET_DISABLE_PRESSANDHOLD = new IntPtr(0x00000001);

        private void ApplyWindowSettings()
        {
            try
            {
                IntPtr hwnd = GetActiveWindow();
                if (hwnd == IntPtr.Zero)
                    hwnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                if (hwnd == IntPtr.Zero)
                    return;

                int off = 0;
                bool a = SetWindowFeedbackSetting(hwnd, FEEDBACK_TOUCH_PRESSANDHOLD, 0, 4, ref off);
                bool b = SetWindowFeedbackSetting(hwnd, FEEDBACK_TOUCH_RIGHTTAP, 0, 4, ref off);
                SetWindowFeedbackSetting(hwnd, FEEDBACK_PEN_PRESSANDHOLD, 0, 4, ref off);
                SetWindowFeedbackSetting(hwnd, FEEDBACK_PEN_RIGHTTAP, 0, 4, ref off);
                bool c = SetProp(hwnd, "MicrosoftTabletPenServiceProperty", TABLET_DISABLE_PRESSANDHOLD);

                if (_verbose.Value)
                    Logger.LogInfo($"Press-and-hold wyłączone (hwnd={hwnd}, feedback: {a}/{b}, prop: {c}).");
            }
            catch (Exception e)
            {
                if (_verbose.Value)
                    Logger.LogWarning("Nie udało się wyłączyć press-and-hold: " + e.Message);
            }
        }

        #endregion

        private void Awake()
        {
            _enabled = Config.Bind("General", "Enabled", true,
                "Włącza zamianę dotyku na kliknięcie myszy.");
            _verbose = Config.Bind("General", "VerboseLogging", false,
                "Loguje każde wciśnięcie i zwolnienie wraz z przyczyną (do diagnostyki).");
            _disablePressAndHold = Config.Bind("General", "DisableWindowsPressAndHold", true,
                "Wyłącza w oknie gry gest Windows 'przytrzymaj = prawy klik', który może przerywać przeciąganie.");

            _blockSystemMouse = Config.Bind("General", "BlockSystemMouseWhileTouching", true,
                "Podczas dotyku odrzuca zdarzenia systemowej myszy z wyzerowanym przyciskiem (emulacja myszy z dotyku), " +
                "które przy przesuwaniu palca puszczały przeciągany przedmiot.");

            InputSystem.onEvent += OnInputEvent;

            Logger.LogInfo($"{PluginName} {PluginVersion} starting (Input System mode).");
        }

        private void OnDestroy()
        {
            InputSystem.onEvent -= OnInputEvent;
        }

        // Przy ruchu palca system wysyła własne zdarzenia myszy (pozycja, przycisk NIE wciśnięty).
        // Nadpisywały one nasz wstrzyknięty przycisk, więc gra widziała puszczenie przedmiotu.
        // Odrzucamy je, dopóki trwa dotyk. Nasze zdarzenia mają wciśnięty lewy przycisk i przechodzą.
        private void OnInputEvent(InputEventPtr eventPtr, InputDevice device)
        {
            if (!_enabled.Value || !_blockSystemMouse.Value || !_buttonDown)
                return;

            var mouse = device as Mouse;
            if (mouse == null || !eventPtr.IsA<StateEvent>())
                return;

            float value;
            if (!mouse.leftButton.ReadValueFromEvent(eventPtr, out value))
                return; // zdarzenie nie dotyczy przycisków

            if (value >= 0.5f)
                return; // nasze zdarzenie (przycisk wciśnięty)

            eventPtr.handled = true;
            _blockedThisTouch++;

            if (_verbose.Value && _blockedLogged < 10)
            {
                _blockedLogged++;
                Logger.LogInfo($"Zablokowano zdarzenie systemowej myszy (przycisk=0) podczas dotyku [{_blockedLogged}/10].");
            }
        }

        private void Update()
        {
            if (!_enabled.Value)
                return;

            if (_disablePressAndHold.Value && Time.unscaledTime >= _nextWindowSetup)
            {
                _nextWindowSetup = Time.unscaledTime + 5f; // okno może zostać odtworzone (np. zmiana trybu ekranu)
                ApplyWindowSettings();
            }

            var mouse = Mouse.current;
            var touchscreen = Touchscreen.current;

            if (!_loggedDevices && (mouse != null || touchscreen != null))
            {
                _loggedDevices = true;
                Logger.LogInfo($"Mouse.current: {(mouse != null ? mouse.displayName : "brak")}, " +
                               $"Touchscreen.current: {(touchscreen != null ? touchscreen.displayName : "brak")}");
            }

            if (mouse == null || touchscreen == null)
                return;

            var primary = touchscreen.primaryTouch;
            bool touching = primary.press.isPressed;
            Vector2 pos = primary.position.ReadValue();

            if (touching)
            {
                _lastPhase = primary.phase.ReadValue();

                if (!_buttonDown)
                {
                    _buttonDown = true;
                    _pressFrame = Time.frameCount;
                    _pressTime = Time.unscaledTime;
                    _warnedExternalReset = false;
                    _blockedThisTouch = 0;
                    if (_verbose.Value) Logger.LogInfo($"Touch DOWN at {pos}");
                }
                else if (!mouse.leftButton.isPressed && !_warnedExternalReset)
                {
                    // Coś innego (np. system) wyzerowało przycisk myszy mimo trwającego dotyku.
                    _warnedExternalReset = true;
                    if (_verbose.Value)
                        Logger.LogWarning($"Przycisk myszy zresetowany z zewnątrz po {Time.unscaledTime - _pressTime:F2}s, przywracam.");
                }

                // Co klatkę potwierdzamy stan "przycisk wciśnięty", żeby przeciąganie
                // nie zostało przerwane przez żadne inne zdarzenia myszy.
                SendMouse(mouse, pos, true);
                _lastPos = pos;
            }
            else if (_buttonDown && Time.frameCount - _pressFrame >= MinHoldFrames)
            {
                SendMouse(mouse, _lastPos, false);
                _buttonDown = false;
                if (_verbose.Value)
                    Logger.LogInfo($"Touch UP at {_lastPos} po {Time.unscaledTime - _pressTime:F2}s, ostatnia faza: {_lastPhase}, zablokowanych zdarzeń myszy: {_blockedThisTouch}");
            }
        }

        private void OnDisable()
        {
            var mouse = Mouse.current;
            if (_buttonDown && mouse != null)
            {
                SendMouse(mouse, _lastPos, false);
                _buttonDown = false;
            }
        }

        private static void SendMouse(Mouse mouse, Vector2 pos, bool leftPressed)
        {
            var state = new MouseState
            {
                position = pos,
                delta = pos - mouse.position.ReadValue(),
                buttons = leftPressed ? (ushort)(1 << (int)MouseButton.Left) : (ushort)0
            };
            InputSystem.QueueStateEvent(mouse, state);
        }
    }
}
