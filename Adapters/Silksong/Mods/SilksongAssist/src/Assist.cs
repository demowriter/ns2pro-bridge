using System;
using BepInEx;
using GlobalEnums;
using UnityEngine;

[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace SilkAssist
{
    [Flags]
    internal enum Feature { None = 0, Health = 1, Energy = 2, Jumps = 4, Travel = 8 }

    [BepInPlugin(Id, "Silksong Assist", "1.0.0")]
    public sealed partial class Assist : BaseUnityPlugin
    {
        public const string Id = "local.silksong.assist";
        private static Assist current;
        private Feature enabledFeatures;
        private bool panel, aiming, announced;
        private HeroController blockedHero;
        private PlayerData session;
        private InControl.HollowKnightInputModule mouseModule;
        private bool savedMouseInput;
        private string notice;
        private float noticeUntil;
        private static readonly KeyCode[] Hotkeys = { KeyCode.F10, KeyCode.F1, KeyCode.F2, KeyCode.F3,
            KeyCode.F4, KeyCode.F5, KeyCode.F6, KeyCode.F7, KeyCode.F8 };

        internal static bool NeedsMouse => current && (current.panel || current.aiming);
        private bool Has(Feature bit) => (enabledFeatures & bit) != 0;
        internal static bool Active(Feature bit)
        {
            if (!current || !current.Has(bit)) return false;
            var gm = GameManager.UnsafeInstance;
            return gm && gm.GameState == GameState.PLAYING && !gm.IsInSceneTransition;
        }

        private void Awake()
        {
            try
            {
                current = this;
                GameplayHooks.Install();
                Logger.LogInfo($"Ready on {Application.version}. F1 panel, F10 all off. All features off.");
            }
            catch (Exception ex)
            {
                Logger.LogError("Could not bind game methods. Disabling Silksong Assist.\n" + ex);
                current = null;
                GameplayHooks.Remove();
                enabled = false;
            }
        }

        private void OnDisable()
        {
            if (current != this) return;
            ResetSession();
            current = null;
        }

        private void OnEnable() { if (enabled) current = this; }

        private void OnDestroy()
        {
            GameplayHooks.Remove();
            if (uiFont) Destroy(uiFont);
        }

        private void ResetSession()
        {
            SetPanel(false);
            enabledFeatures = Feature.None;
            aiming = false;
            session = null;
            announced = false;
            notice = null;
            ClearTravel();
        }

        private void Say(string text, float seconds = 2.5f)
        {
            notice = text;
            noticeUntil = Time.unscaledTime + seconds;
        }

        private void SetPanel(bool open)
        {
            if (open == panel) return;
            panel = open;
            aiming = false;
            if (open)
            {
                blockedHero = HeroController.UnsafeInstance;
                if (blockedHero) blockedHero.AddInputBlocker(this);
                var ui = UIManager.instance;
                if (ui && ui.inputModule)
                {
                    mouseModule = ui.inputModule;
                    savedMouseInput = mouseModule.allowMouseInput;
                    mouseModule.allowMouseInput = false;
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                refreshFields = true;
            }
            else
            {
                if (blockedHero) blockedHero.RemoveInputBlocker(this);
                blockedHero = null;
                if (mouseModule) mouseModule.allowMouseInput = savedMouseInput;
                mouseModule = null;
                atlasOpen = false;
                // InputHandler restores the native cursor for the current scene next frame.
            }
        }

        private void Toggle(Feature feature, string name)
        {
            enabledFeatures ^= feature;
            if (feature == Feature.Travel && !Has(feature))
            {
                aiming = false;
                atlasOpen = false;
                pending = null;
            }
            Say(name + (Has(feature) ? "  ·  已开启" : "  ·  已关闭"));
        }

        private void HandleKey(KeyCode key)
        {
            if (key == KeyCode.F10)
            {
                enabledFeatures = Feature.None;
                pending = null;
                aiming = false;
                SetPanel(false);
                Say("辅助功能已全部关闭");
                return;
            }
            var gm = GameManager.UnsafeInstance;
            if (!gm || !HeroController.UnsafeInstance ||
                (gm.GameState != GameState.PLAYING && gm.GameState != GameState.PAUSED))
            {
                if (key == KeyCode.F1) Say("进入游戏后按 F1 打开辅助面板");
                return;
            }
            switch (key)
            {
                case KeyCode.F1: SetPanel(!panel); break;
                case KeyCode.F2: Toggle(Feature.Health, "锁血"); break;
                case KeyCode.F3: Toggle(Feature.Energy, "无限体力"); break;
                case KeyCode.F4: Toggle(Feature.Jumps, "无限二段跳"); break;
                case KeyCode.F5:
                    Toggle(Feature.Travel, "任意传送");
                    if (Has(Feature.Travel)) Say("传送已开启   ·   按住 Ctrl，右键选点   /   F1 选择房间", 4f);
                    break;
                case KeyCode.F6: if (ReadyToWarp()) SaveMark(); break;
                case KeyCode.F7: if (ReadyToWarp()) GoTo(mark, "先按 F6 标记位置"); break;
                case KeyCode.F8: if (ReadyToWarp()) GoTo(previous, "还没有上一个位置"); break;
            }
        }

        private void Update()
        {
            var gm = GameManager.UnsafeInstance;
            var hero = HeroController.UnsafeInstance;
            if (session != null && (!gm || gm.GameState == GameState.MAIN_MENU || gm.playerData != session))
                ResetSession();

            if (gm && hero && gm.GameState == GameState.PLAYING && hero.playerData != null)
            {
                session = hero.playerData;
                if (!announced && hero.CanTakeControl())
                {
                    announced = true;
                    Say("丝路助手    ·    F1 打开面板    /    F10 全部关闭", 4.5f);
                }
            }
            if (panel && (!gm || !hero || hero != blockedHero || gm.IsInSceneTransition ||
                (gm.GameState != GameState.PLAYING && gm.GameState != GameState.PAUSED))) SetPanel(false);

            if (pending != null) FinishTravel(gm, hero);
            if (!Application.isFocused)
            {
                aiming = false;
                return;
            }
            foreach (var key in Hotkeys)
            {
                if (!Input.GetKeyDown(key)) continue;
                HandleKey(key);
                if (key == KeyCode.F10) return;
            }

            aiming = !panel && Active(Feature.Travel) && hero && !gm.isPaused &&
                (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
            if (aiming && Input.GetMouseButtonDown(1)) WarpCursor(Input.mousePosition);
        }

        private void LateUpdate()
        {
            if (NeedsMouse && Application.isFocused)
            {
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;
            }
            if (!Active(Feature.Energy)) return;
            var h = HeroController.UnsafeInstance;
            if (!h || h.cState == null || h.cState.dead || h.cState.hazardDeath || !h.CanInput()) return;
            var data = h.playerData;
            if (data == null || data.disableSilkAbilities || data.UnlockSilkFinalCutscene || data.health <= 0) return;
            if (data.silk < data.CurrentSilkMax && GameCameras.SilentInstance && GameCameras.SilentInstance.silkSpool)
                h.RefillSilkToMaxSilent();
        }
    }
}
