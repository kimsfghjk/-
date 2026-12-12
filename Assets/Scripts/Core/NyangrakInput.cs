using UnityEngine;
using UnityEngine.InputSystem;

namespace Nyangrak
{
    /// <summary>
    /// Unity 6 InputActionAsset(Resources/Data/NyangrakInput.inputactions) 기반 중앙 입력 매니저.
    /// 코드 내 Keyboard.current/Mouse.current 직접 하드코딩을 제거하고,
    /// 런타임 리바인딩·게임패드 지원·UI 단축키 라벨 자동 동기화를 제공한다.
    /// </summary>
    public static class NyangrakInput
    {
        private static InputActionAsset _asset;
        private static InputActionMap _playerMap;
        private static InputActionMap _shopMap;

        private static InputAction _move;
        private static InputAction _look;
        private static InputAction _jump;
        private static InputAction _dodge;
        private static InputAction _useTuna;
        private static InputAction _attack;
        private static InputAction _heavyKick;
        private static InputAction _skillFlurry;
        private static InputAction _skillLaser;
        private static InputAction _skillSlam;
        private static InputAction _skillParry;
        private static InputAction _skillHurricane;
        private static InputAction _skillUltimate;
        private static InputAction _interact;
        private static InputAction _pause;

        private static InputAction _shopClose;
        private static InputAction _shopNavigateUp;
        private static InputAction _shopNavigateDown;
        private static InputAction _shopConfirm;
        private static InputAction[] _shopQuickBuy;

        private static bool _initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            if (_asset != null)
            {
                _asset.Disable();
            }

            _asset = null;
            _playerMap = null;
            _shopMap = null;
            _move = null;
            _look = null;
            _jump = null;
            _dodge = null;
            _useTuna = null;
            _attack = null;
            _heavyKick = null;
            _skillFlurry = null;
            _skillLaser = null;
            _skillSlam = null;
            _skillParry = null;
            _skillHurricane = null;
            _skillUltimate = null;
            _interact = null;
            _pause = null;
            _shopClose = null;
            _shopNavigateUp = null;
            _shopNavigateDown = null;
            _shopConfirm = null;
            _shopQuickBuy = null;
            _initialized = false;
        }

        private static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            InputActionAsset loaded = Resources.Load<InputActionAsset>(NyangrakResourcePaths.InputActionsAssetPath);
            if (loaded != null)
            {
                _asset = Object.Instantiate(loaded);
            }
            else
            {
                Debug.LogWarning($"[NyangrakInput] Missing InputActionAsset at Resources/{NyangrakResourcePaths.InputActionsAssetPath}; creating runtime fallback map.");
                _asset = BuildFallbackAsset();
            }

            _playerMap = _asset.FindActionMap("Player", false);
            _shopMap = _asset.FindActionMap("Shop", false);

            if (_playerMap != null)
            {
                _move = _playerMap.FindAction("Move", false);
                _look = _playerMap.FindAction("Look", false);
                _jump = _playerMap.FindAction("Jump", false);
                _dodge = _playerMap.FindAction("Dodge", false);
                _useTuna = _playerMap.FindAction("UseTuna", false);
                _attack = _playerMap.FindAction("Attack", false);
                _heavyKick = _playerMap.FindAction("HeavyKick", false);
                _skillFlurry = _playerMap.FindAction("SkillFlurry", false);
                _skillLaser = _playerMap.FindAction("SkillLaser", false);
                _skillSlam = _playerMap.FindAction("SkillSlam", false);
                _skillParry = _playerMap.FindAction("SkillParry", false);
                _skillHurricane = _playerMap.FindAction("SkillHurricane", false);
                _skillUltimate = _playerMap.FindAction("SkillUltimate", false);
                _interact = _playerMap.FindAction("Interact", false);
                _pause = _playerMap.FindAction("Pause", false);
            }

            if (_shopMap != null)
            {
                _shopClose = _shopMap.FindAction("Close", false);
                _shopNavigateUp = _shopMap.FindAction("NavigateUp", false);
                _shopNavigateDown = _shopMap.FindAction("NavigateDown", false);
                _shopConfirm = _shopMap.FindAction("Confirm", false);
                _shopQuickBuy = new[]
                {
                    _shopMap.FindAction("QuickBuy1", false),
                    _shopMap.FindAction("QuickBuy2", false),
                    _shopMap.FindAction("QuickBuy3", false),
                    _shopMap.FindAction("QuickBuy4", false)
                };
            }

            _asset.Enable();
        }

        // ── Player Actions ──
        public static Vector2 Move => ReadVector2(_move);
        public static Vector2 Look => ReadVector2(_look);
        public static bool JumpPressed => WasPressed(_jump);
        public static bool JumpReleased => WasReleased(_jump);
        public static bool JumpHeld => IsHeld(_jump);
        public static bool DodgePressed => WasPressed(_dodge);
        public static bool UseTunaPressed => WasPressed(_useTuna);
        public static bool AttackPressed => WasPressed(_attack);
        public static bool HeavyKickPressed => WasPressed(_heavyKick);
        public static bool FlurryPressed => WasPressed(_skillFlurry);
        public static bool LaserPressed => WasPressed(_skillLaser);
        public static bool SlamPressed => WasPressed(_skillSlam);
        public static bool ParryPressed => WasPressed(_skillParry);
        public static bool HurricanePressed => WasPressed(_skillHurricane);
        public static bool UltimatePressed => WasPressed(_skillUltimate);
        public static bool InteractPressed => WasPressed(_interact);
        public static bool PausePressed => WasPressed(_pause);

        // ── Shop Actions ──
        public static bool ShopClosePressed => WasPressed(_shopClose);
        public static bool ShopNavigateUpPressed => WasPressed(_shopNavigateUp);
        public static bool ShopNavigateDownPressed => WasPressed(_shopNavigateDown);
        public static bool ShopConfirmPressed => WasPressed(_shopConfirm);

        public static bool ShopQuickBuyPressed(int slotIndex)
        {
            EnsureInitialized();
            if (_shopQuickBuy == null || slotIndex < 0 || slotIndex >= _shopQuickBuy.Length) return false;
            return _shopQuickBuy[slotIndex] != null && _shopQuickBuy[slotIndex].WasPressedThisFrame();
        }

        /// <summary>
        /// UI 안내 문구용 현재 바인딩 표시 문자열을 InputActionAsset에서 직접 조회한다.
        /// </summary>
        public static string GetDisplayLabel(string actionName, string fallback)
        {
            EnsureInitialized();
            InputAction action = _playerMap != null ? _playerMap.FindAction(actionName, false) : null;
            if (action == null && _shopMap != null) action = _shopMap.FindAction(actionName, false);
            if (action == null) return fallback;

            string display = action.GetBindingDisplayString(
                InputBinding.DisplayStringOptions.DontIncludeInteractions,
                group: "Keyboard&Mouse");

            if (string.IsNullOrWhiteSpace(display)) return fallback;

            int sep = display.IndexOf('|');
            if (sep > 0) display = display.Substring(0, sep).Trim();
            if (display.Equals("Left Shift", System.StringComparison.OrdinalIgnoreCase)) return "Shift";
            if (display.Equals("Left Button", System.StringComparison.OrdinalIgnoreCase)) return "LMB";
            if (display.Equals("Right Button", System.StringComparison.OrdinalIgnoreCase)) return "RMB";
            if (display.Equals("Escape", System.StringComparison.OrdinalIgnoreCase)
                || display.Equals("Esc", System.StringComparison.OrdinalIgnoreCase)) return "ESC";
            return display;
        }

        public static InputActionAsset Asset
        {
            get
            {
                EnsureInitialized();
                return _asset;
            }
        }

        private static Vector2 ReadVector2(InputAction action)
        {
            EnsureInitialized();
            return action != null ? action.ReadValue<Vector2>() : Vector2.zero;
        }

        private static bool WasPressed(InputAction action)
        {
            EnsureInitialized();
            return action != null && action.WasPressedThisFrame();
        }

        private static bool WasReleased(InputAction action)
        {
            EnsureInitialized();
            return action != null && action.WasReleasedThisFrame();
        }

        private static bool IsHeld(InputAction action)
        {
            EnsureInitialized();
            return action != null && action.IsPressed();
        }

        private static InputActionAsset BuildFallbackAsset()
        {
            InputActionAsset asset = ScriptableObject.CreateInstance<InputActionAsset>();
            InputActionMap player = asset.AddActionMap("Player");

            InputAction move = player.AddAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");

            InputAction look = player.AddAction("Look", InputActionType.Value);
            look.AddBinding("<Pointer>/delta");
            look.AddBinding("<Gamepad>/rightStick");

            player.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            player.AddAction("Dodge", InputActionType.Button, "<Keyboard>/leftShift");
            player.AddAction("UseTuna", InputActionType.Button, "<Keyboard>/1");
            player.AddAction("Attack", InputActionType.Button, "<Mouse>/leftButton");
            player.AddAction("HeavyKick", InputActionType.Button, "<Mouse>/rightButton");
            player.AddAction("SkillFlurry", InputActionType.Button, "<Keyboard>/q");
            player.AddAction("SkillLaser", InputActionType.Button, "<Keyboard>/e");
            player.AddAction("SkillSlam", InputActionType.Button, "<Keyboard>/r");
            player.AddAction("SkillParry", InputActionType.Button, "<Keyboard>/c");
            player.AddAction("SkillHurricane", InputActionType.Button, "<Keyboard>/v");
            player.AddAction("SkillUltimate", InputActionType.Button, "<Keyboard>/f");
            player.AddAction("Interact", InputActionType.Button, "<Keyboard>/g");
            InputAction pause = player.AddAction("Pause", InputActionType.Button, "<Keyboard>/escape");
            pause.AddBinding("<Gamepad>/start");

            InputActionMap shop = asset.AddActionMap("Shop");
            InputAction close = shop.AddAction("Close", InputActionType.Button, "<Keyboard>/g");
            close.AddBinding("<Keyboard>/escape");
            InputAction navUp = shop.AddAction("NavigateUp", InputActionType.Button, "<Keyboard>/w");
            navUp.AddBinding("<Keyboard>/upArrow");
            InputAction navDown = shop.AddAction("NavigateDown", InputActionType.Button, "<Keyboard>/s");
            navDown.AddBinding("<Keyboard>/downArrow");
            InputAction confirm = shop.AddAction("Confirm", InputActionType.Button, "<Keyboard>/enter");
            confirm.AddBinding("<Keyboard>/numpadEnter");
            confirm.AddBinding("<Keyboard>/space");
            shop.AddAction("QuickBuy1", InputActionType.Button, "<Keyboard>/1").AddBinding("<Keyboard>/numpad1");
            shop.AddAction("QuickBuy2", InputActionType.Button, "<Keyboard>/2").AddBinding("<Keyboard>/numpad2");
            shop.AddAction("QuickBuy3", InputActionType.Button, "<Keyboard>/3").AddBinding("<Keyboard>/numpad3");
            shop.AddAction("QuickBuy4", InputActionType.Button, "<Keyboard>/4").AddBinding("<Keyboard>/numpad4");

            return asset;
        }
    }
}
