using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.GauntletUI.GamepadNavigation;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ScreenSystem;

namespace BannerlordRadio
{
    public sealed class SubModule : MBSubModuleBase
    {
        private const int F10VirtualKey = 0x79;
        private bool _f10Down;
        private long _lastToggleAt;
        private readonly RadioGamePause _pause = new RadioGamePause();
        private RadioStorage _storage;
        private RadioArt _art;
        private RadioVM _vm;
        private RadioLayer _layer;
        private long _nextPoll;
        private ScreenBase _screen;
        private Mission _mission;
        private bool _ready;
        private bool _faulted;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            string bin = Path.GetDirectoryName(typeof(SubModule).Assembly.Location);
            string module = Path.GetFullPath(Path.Combine(bin, "..", ".."));
            _storage = new RadioStorage(module);
            _art = new RadioArt(Path.Combine(module, "GUI", "RadioArt"));
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            _ready = true;
            UpdateRadio();
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (_ready && !_faulted)
                UpdateRadio();
        }

        protected override void OnSubModuleUnloaded()
        {
            ShutDown(unloading: true);
            _art?.Release();
            base.OnSubModuleUnloaded();
        }

        private void UpdateRadio()
        {
            try
            {
                if (GameNetwork.IsSessionActive)
                {
                    if (_layer != null)
                        ShutDown();
                    return;
                }

                if (_vm == null)
                {
                    _storage.Load();
                    _vm = new RadioVM(_storage, new RadioAudio(_storage), UpdateInput);
                }

                if (_layer == null)
                {
                    _art.Register();
                    _layer = new RadioLayer();
                    ScreenManager.AddGlobalLayer(_layer, false);
                    _layer.Gauntlet.LoadMovie("RadioBox", _vm);
                    UpdateInput();
                    _storage.Log("Küresel radyo katmanı eklendi.");
                }

                var screen = ScreenManager.TopScreen;
                var mission = Mission.Current;
                bool transition = screen != _screen || mission != _mission;
                if (transition)
                {
                    _screen = screen;
                    _mission = mission;
                    _storage.Log($"Ekran: {screen?.GetType().Name ?? "-"}, sahne: {mission?.SceneName ?? "-"}.");
                }

                if (WasTogglePressed())
                    _vm.ExecuteToggle();

                _vm.SetGameplayPaused(_pause.Update(_vm.Expanded));
                long now = Stopwatch.GetTimestamp();
                bool poll = now >= _nextPoll;
                if (poll)
                    _nextPoll = now + Stopwatch.Frequency / 4;
                _vm.Tick(poll || transition);
            }
            catch (Exception ex)
            {
                _storage?.Log("Radyo devre dışı bırakıldı: " + ex);
                _faulted = true;
                ShutDown();
            }
        }

        private bool WasTogglePressed()
        {
            // A Win32 tap can fall between engine frames (F10 is also a system key).
            int keyState = GetAsyncKeyState(F10VirtualKey);
            bool down = (keyState & 0x8000) != 0;
            bool pressed = !_f10Down && (down || (keyState & 1) != 0 || Input.IsKeyPressed(InputKey.F10));
            _f10Down = down;
            long now = Stopwatch.GetTimestamp();
            if (!GameFocused() || !pressed || now - _lastToggleAt < Stopwatch.Frequency / 8)
                return false;

            _lastToggleAt = now;
            return true;
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);
        // Game window has focus (GameFocused() does not exist before v1.5).
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        private static bool GameFocused()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            return pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        private void UpdateInput()
        {
            if (_layer == null)
                return;

            var layer = _layer.Gauntlet;
            layer.InputRestrictions.SetInputRestrictions(
                _vm.Expanded, _vm.Expanded ? InputUsageMask.All : InputUsageMask.MouseButtons);
            layer.IsFocusLayer = _vm.Expanded;
            if (_vm.Expanded)
            {
                if (!_vm.IsDialogOpen)
                    layer.UIContext.EventManager.ClearFocus();
                ScreenManager.TrySetFocus(layer);
            }
            else
            {
                ScreenManager.TryLoseFocus(layer);
            }
        }

        private void ShutDown(bool unloading = false)
        {
            try
            {
                _pause.Release();
                _vm?.Stop();
            }
            catch (Exception ex)
            {
                _storage?.Log("Radyo durdurulamadı: " + ex);
            }

            if (_layer == null)
                return;

            try
            {
                if (unloading && ScreenManager.TopScreen == null)
                    _layer.Gauntlet.ReleaseAtGameExit();
                else
                    ScreenManager.RemoveGlobalLayer(_layer);
                _storage.Log("Küresel radyo katmanı kaldırıldı.");
            }
            catch (Exception ex)
            {
                _storage.Log("Radyo katmanı kaldırılamadı: " + ex);
            }
            finally
            {
                _layer = null;
            }
        }

        private sealed class RadioLayer : GlobalLayer
        {
            internal RadioLayer() => Layer = Gauntlet = new RadioGauntletLayer();

            internal RadioGauntletLayer Gauntlet { get; }
        }

        private sealed class RadioGauntletLayer : GauntletLayer
        {
            internal RadioGauntletLayer() : base("Bannerlord Radio", 550) { }

            internal void ReleaseAtGameExit()
            {
                // This engine frees its global-layer list before unloading submodules.
                if (IsActive)
                    OnDeactivate();
                if (IsFinalized)
                    return;
                if (GauntletGamepadNavigationManager.Instance != null)
                    OnFinalize();
                else
                    TwoDimensionView.ManualInvalidate();
            }
        }
    }
}