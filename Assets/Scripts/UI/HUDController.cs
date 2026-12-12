using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// Neo-Seoul Street-Comic HUD (Hi-Fi Rush / ZZZ / Street Fighter 6 / Persona 5 inspired).
    /// Legacy flat panels are hidden once and replaced with runtime-built skewed comic widgets,
    /// while every existing GameManager event and serialized Inspector binding keeps working.
    /// </summary>
    public class HUDController : MonoBehaviour
    {
        [Header("Root")]
        public GameObject hudRoot;

        [Header("Legacy Panels (직접 참조 모드)")]
        /// <summary>숨길 레거시 패널 참조. 비어 있으면 이름 기반 폴백(LegacyPanelNames)을 사용한다.</summary>
        [SerializeField] private GameObject[] legacyPanelRoots;

        [Header("Player Vitals (Left Top)")]
        public Image hpFill;
        public Text hpText;
        public Image staminaFill;
        public Text staminaText;
        public Text bottleCapText;

        [Header("Skills (Right Bottom)")]
        public Image qCooldownOverlay;
        public Text qCooldownText;
        public Image eCooldownOverlay;
        public Text eCooldownText;
        public Image rCooldownOverlay;
        public Text rCooldownText;

        [Header("Ultimate (F)")]
        public Image fGaugeFill;
        public Text fGaugeText;
        public Image fReadyGlow;

        [Header("Items")]
        public Text tunaCanText;

        [Header("Boss Bar (Top Center)")]
        public GameObject bossBarRoot;
        public Text bossNameText;
        public Image bossHpFill;
        public Text bossHpText;
        public Text bossPhaseText;

        [Header("Banner (Top Center)")]
        public GameObject bannerRoot;
        public Text bannerText;

        [Header("Interact Prompt (Bottom Center)")]
        public GameObject interactPromptRoot;
        public Text interactPromptText;

        [Header("Tuning")]
        public float barSmoothSpeed = 10f;
        public float bossBarSmoothSpeed = 8f;
        public float readyPulseSpeed = 4.5f;

        private GameManager _gm;
        private PlayerController _player;
        private PlayerCombat _combat;

        // ── Build guard ──
        private bool _hudBuilt;
        private static readonly string[] LegacyPanelNames =
        {
            "StatusPanel", "SkillBar", "BossHPBar", "BannerPanel",
            "InteractPrompt", "ComboPanel", "KungFuSkillBar", "WallRunIndicator"
        };

        // ── Display interpolation ──
        private float _displayHP;
        private float _displayHPmax = 100f;
        private float _displayStamina;
        private float _displayStaminaMax = 100f;
        private float _displayBossHP;
        private float _displayBossHPmax = 1f;
        private float _targetBossHP;
        private float _targetBossHPmax = 1f;

        // ── SF6 / ZZZ delayed damage trails ──
        private Image _hpTrailFill;
        private float _hpTrailRatio = 1f;
        private float _hpTrailHold;
        private Image _staminaTrailFill;
        private float _staminaTrailRatio = 1f;
        private float _staminaTrailHold;
        private Image _bossHpTrailFill;
        private float _bossHpTrailRatio = 1f;
        private float _bossHpTrailHold;

        // ── Hero plate feedback ──
        private RectTransform _heroPortraitRoot;
        private Image _heroPortraitImage;
        private Vector2 _heroPortraitBasePos;
        private float _heroPortraitShakeTime = 1f;
        private float _heroPortraitTintTime = 1f;
        private RectTransform _capsRoot;
        private float _capsPopTime = 1f;
        private int _lastCaps = -1;

        // ── Stage objective tracker (NeoObjectiveCard) ──
        private RectTransform _objectiveRoot;
        private Image _objectiveAccentBar;
        private Text _objectiveZoneText;
        private Text _objectiveTitleText;
        private Text _objectiveDetailText;
        private Image[] _objectivePips;
        private float _objectivePopTime = 1f;

        private const float ObjectivePopDuration = 0.35f;
        private const int ObjectivePipCount = NyangrakGameplayRules.DefaultTotalZones;

        // ── Boss plate phase dressing ──
        private Image _bossHazardStripe;
        private Image _bossPhaseBadgeFill;
        private Image _bossPhaseNotch;
        private RectTransform _bossPortraitRoot;
        private Image _bossPortraitImage;
        private string _activeBossPortraitKey;
        private RectTransform _bossPhaseBadgeRoot;
        private bool _bossPhase2;

        // ── Action skill cards ──
        private SkillCard _qCard;
        private SkillCard _eCard;
        private SkillCard _rCard;
        private SkillCard _fCard;
        private SkillCard _tunaCard;
        private SkillCard[] _kungFuCards;
        private bool _fWasReady;

        // ── Combo panel ──
        private CanvasGroup _comboGroup;
        private Text _comboCountText;
        private RectTransform _comboCountRect;
        private Text _comboRankText;
        private Image _comboRankBg;
        private Image _comboTimerFill;
        private int _lastComboCount = -1;
        private bool _lastHasCounterBuff;
        private float _comboPunchTime = 1f;

        // ── Wall-run strip ──
        private CanvasGroup _wallRunGroup;
        private Image _wallRunFill;
        private float _wallRunAlpha;

        // ── Interact sticker ──
        private RectTransform _interactRootRect;
        private Vector2 _interactBasePos;

        // ── Flash / low HP ──
        private Image _screenFlash;
        private Image _lowHpPulse;
        private Coroutine _flashRoutine;
        private Coroutine _bannerRoutine;

        // ── Colors / tuning ──
        private Color _fGaugeBaseColor = new Color(1f, 0.43f, 0.10f, 0.42f);
        private Vector3 _fGlowBaseScale = Vector3.one;

        private bool _subscribed;
        private NyangrakUIKit.UIPanelTarget _hudTarget;
        private NyangrakUIKit.UIPanelTarget _bossBarTarget;
        private NyangrakUIKit.UIPanelTarget _bannerTarget;
        private NyangrakUIKit.UIPanelTarget _interactTarget;

        private bool _playerEventsSubscribed;
        private PlayerController _playerEventsTarget;

        // ── Per-frame string allocation guards ──
        private int _lastHpInt = int.MinValue;
        private int _lastMaxHpInt = int.MinValue;
        private int _lastSpInt = int.MinValue;
        private int _lastTuna = int.MinValue;
        private int _lastBossHpInt = int.MinValue;
        private int _lastFGaugePct = int.MinValue;
        private int _lastBossHpMaxInt = int.MinValue;

        private const float ComboPunchDuration = 0.26f;
        private const float ReadyPopDuration = 0.34f;
        private const float PortraitFxDuration = 0.34f;
        private const float CapsPopDuration = 0.40f;
        private const float LowHpThreshold = 0.28f;
        private const int KungFuSlotCount = 4;

        /// <summary>One street-comic action card. Shared by the Kung Fu deck and the core skill deck.</summary>
        private sealed class SkillCard
        {
            public RectTransform Rect;
            public Image Border;
            public Image AccentStrip;
            public Image Icon;
            public Image CooldownOverlay;
            public Text TimerText;
            public Text Label;
            public Color Accent;
            public Color BaseBorder;
            public float PopTime = 1f;
            public bool WasOnCooldown;
        }

        private void Awake()
        {
            ApplyFonts();
            EnsureNeoSeoulHUD();
            CacheTargets();
            ConfigureFillImages();

            // 패널 최초 상태는 OnEnable/Subscribe 이전에 확정해야 한다.
            // (RestartGame()이 Start()보다 먼저 배너를 띄우는 경우 Start()에서 지워지지 않도록)
            if (_bossBarTarget != null) _bossBarTarget.Set(false);
            if (_interactTarget != null) _interactTarget.Set(false);
            if (_bannerTarget != null) _bannerTarget.Set(false);
        }

        // ──────────────────────────────────────────────
        // Neo-Seoul HUD construction (runs once)
        // ──────────────────────────────────────────────

        private void EnsureNeoSeoulHUD()
        {
            if (_hudBuilt) return;
            if (hudRoot == null) return;
            if (!(hudRoot.transform is RectTransform)) return;

            // Legacy flat panels get disabled so the old AI-slop boxes never show again.
            HideLegacyPanels(hudRoot.transform);

            // Soft crimson vignette sits behind every panel.
            BuildLowHpPulse(hudRoot.transform);

            // Any ScreenFlashOverlay must stay the final sibling of the Canvas.
            HideLegacyScreenFlash(hudRoot.transform);

            BuildHeroPlate(hudRoot.transform);
            BuildObjectiveCard(hudRoot.transform);
            BuildBossPlate(hudRoot.transform);
            BuildComboPanel(hudRoot.transform);
            BuildKungFuDeck(hudRoot.transform);
            BuildCoreSkillDeck(hudRoot.transform);
            BuildWallRunStrip(hudRoot.transform);
            BuildInteractSticker(hudRoot.transform);
            BuildBannerRibbon(hudRoot.transform);
            BuildScreenFlash(hudRoot.transform);

            _hudBuilt = true;
        }

        private void HideLegacyPanels(Transform root)
        {
            // 직렬화된 레거시 패널 참조가 있으면 문자열 이름 탐색 없이 즉시 숨긴다. (데이터 주도 우선 경로)
            if (legacyPanelRoots != null && legacyPanelRoots.Length > 0)
            {
                for (int i = 0; i < legacyPanelRoots.Length; i++)
                {
                    GameObject legacy = legacyPanelRoots[i];
                    if (legacy != null && legacy.activeSelf) legacy.SetActive(false);
                }
                return;
            }

            // 폴백: 구형 씬처럼 참조가 비어 있을 때만 이름 기반 탐색을 수행한다.
            for (int i = 0; i < LegacyPanelNames.Length; i++)
            {
                Transform legacy = root.Find(LegacyPanelNames[i]);
                if (legacy != null && legacy.gameObject.activeSelf)
                {
                    legacy.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>씬 빌더가 만든 레거시 패널 오브젝트들을 직접 주입한다.</summary>
        public void SetLegacyPanelRoots(GameObject[] panels)
        {
            legacyPanelRoots = panels;
        }

        /// <summary>현재 바인딩 기준 단축키 표시 라벨 (InputActionAsset → GameplayRules 상수 폴백).</summary>
        private static string GetKeyLabel(string actionName, string fallback)
        {
            return NyangrakInput.GetDisplayLabel(actionName, fallback);
        }

        /// <summary>
        /// Removes any stale flash overlay from earlier HUD builds. It is rebuilt on the
        /// Canvas and forced to the last sibling so damage flashes always paint on top.
        /// </summary>
        private void HideLegacyScreenFlash(Transform hudTransform)
        {
            Transform parent = hudTransform.parent != null ? hudTransform.parent : hudTransform;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child.name != "ScreenFlashOverlay") continue;

                Destroy(child.gameObject);
            }
        }

        /// <summary>
        /// 대상 오브젝트가 이 컴포넌트를 포함하면 SetActive(false) 시 스크립트가 함께 꺼져
        /// 다시 켤 수 없게 된다. 그런 배치에서는 CanvasGroup으로 숨긴다.
        /// </summary>
        private void CacheTargets()
        {
            _hudTarget = new NyangrakUIKit.UIPanelTarget(hudRoot, transform);
            _bossBarTarget = new NyangrakUIKit.UIPanelTarget(bossBarRoot, transform);
            _bannerTarget = new NyangrakUIKit.UIPanelTarget(bannerRoot, transform);
            _interactTarget = new NyangrakUIKit.UIPanelTarget(interactPromptRoot, transform);
        }

        private void OnEnable()
        {
            Subscribe();
            RefreshAllImmediate();
        }

        private void OnDisable()
        {
            Unsubscribe();
            UnsubscribePlayerEvents();
            if (_bannerRoutine != null)
            {
                StopCoroutine(_bannerRoutine);
                _bannerRoutine = null;
            }
            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
                _flashRoutine = null;
            }
            if (_screenFlash != null) SetAlpha(_screenFlash, 0f);
            if (_lowHpPulse != null) SetAlpha(_lowHpPulse, 0f);
        }

        private void Start()
        {
            // GameManager가 늦게 생성되는 경우를 대비해 한 번 더 시도한다.
            if (_gm == null) Subscribe();

            // EnsureNeoSeoulHUD가 늦게 UI를 재구축했다면 타깃/필 이미지를 다시 잡아준다.
            bool builtBefore = _hudBuilt;
            EnsureNeoSeoulHUD();
            if (!builtBefore && _hudBuilt)
            {
                CacheTargets();
                ConfigureFillImages();
                if (_bossBarTarget != null) _bossBarTarget.Set(false);
                if (_interactTarget != null) _interactTarget.Set(false);
                if (_bannerTarget != null) _bannerTarget.Set(false);
            }

            RefreshAllImmediate();
            if (_screenFlash != null) _screenFlash.transform.SetAsLastSibling();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            UnsubscribePlayerEvents();

            // ScreenFlashOverlay는 hudRoot가 아닌 부모 Canvas에 생성되므로 직접 정리한다.
            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
                _flashRoutine = null;
            }
            if (_screenFlash != null)
            {
                GameObject flashGo = _screenFlash.gameObject;
                _screenFlash = null;
                if (flashGo != null) Destroy(flashGo);
            }
        }

        // ──────────────────────────────────────────────
        // 초기화 / 이벤트
        // ──────────────────────────────────────────────

        private void Subscribe()
        {
            if (_subscribed && _gm != null) return;

            _gm = GameManager.Instance;
            if (_gm == null) return;
            if (_subscribed) return;

            _gm.OnStateChanged += HandleStateChanged;
            _gm.OnResourcesChanged += HandleResourcesChanged;
            _gm.OnBannerMessage += HandleBannerMessage;
            _gm.OnInteractPromptChanged += HandleInteractPromptChanged;
            _gm.OnBossHealthChanged += HandleBossHealthChanged;
            _gm.OnBossBarVisibilityChanged += HandleBossBarVisibilityChanged;
            _gm.OnObjectiveChanged += HandleObjectiveChanged;

            _subscribed = true;
            RefreshAllImmediate();
            HandleStateChanged(_gm.CurrentState);
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;

            if (_gm != null)
            {
                _gm.OnStateChanged -= HandleStateChanged;
                _gm.OnResourcesChanged -= HandleResourcesChanged;
                _gm.OnBannerMessage -= HandleBannerMessage;
                _gm.OnInteractPromptChanged -= HandleInteractPromptChanged;
                _gm.OnBossHealthChanged -= HandleBossHealthChanged;
                _gm.OnBossBarVisibilityChanged -= HandleBossBarVisibilityChanged;
                _gm.OnObjectiveChanged -= HandleObjectiveChanged;
            }

            _subscribed = false;
        }

        private void ApplyFonts()
        {
            Font font = FontHelper.GetKoreanFont();
            if (font == null) return;

            AssignFonts(GetComponentsInChildren<Text>(true), font);

            // hudRoot가 이 컴포넌트의 하위가 아닌 별도 오브젝트로 배치된 경우도 커버한다.
            if (hudRoot != null && hudRoot != gameObject && !hudRoot.transform.IsChildOf(transform))
            {
                AssignFonts(hudRoot.GetComponentsInChildren<Text>(true), font);
            }
        }

        private static void AssignFonts(Text[] texts, Font font)
        {
            if (texts == null) return;
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null && texts[i].font != font) texts[i].font = font;
            }
        }

        private void ConfigureFillImages()
        {
            SetupFill(hpFill);
            SetupFill(staminaFill);
            SetupFill(qCooldownOverlay);
            SetupFill(eCooldownOverlay);
            SetupFill(rCooldownOverlay);
            SetupFill(fGaugeFill);
            SetupFill(bossHpFill);

            if (fReadyGlow != null)
            {
                _fGlowBaseScale = fReadyGlow.rectTransform.localScale;
                SetAlpha(fReadyGlow, 0f);
            }
            if (fGaugeFill != null)
            {
                _fGaugeBaseColor = fGaugeFill.color;
            }
        }

        private static void SetupFill(Image image)
        {
            if (image == null) return;

            // 디자이너가 이미 Filled(예: Radial / Vertical)로 세팅했다면 그 설정을 존중하고,
            // Simple 상태일 때만 기본 가로 채움으로 바꾼다.
            if (image.type != Image.Type.Filled)
            {
                image.type = Image.Type.Filled;
                image.fillMethod = Image.FillMethod.Horizontal;
                image.fillOrigin = (int)Image.OriginHorizontal.Left;
            }
        }

        private void RefreshAllImmediate()
        {
            if (_gm == null) _gm = GameManager.Instance;
            _player = _gm != null ? _gm.player : null;
            _combat = _gm != null ? _gm.playerCombat : null;

            SyncPlayerEvents();

            if (_player != null)
            {
                _displayHPmax = Mathf.Max(1f, _player.MaxHP);
                _displayStaminaMax = Mathf.Max(1f, _player.MaxStamina);
                _displayHP = _player.CurrentHP;
                _displayStamina = _player.CurrentStamina;
            }

            _hpTrailRatio = _displayHPmax > 0.001f ? Mathf.Clamp01(_displayHP / _displayHPmax) : 1f;
            _staminaTrailRatio = _displayStaminaMax > 0.001f ? Mathf.Clamp01(_displayStamina / _displayStaminaMax) : 1f;
            _hpTrailHold = 0f;
            _staminaTrailHold = 0f;

            // 캐시된 표시값을 무효화해 다음 갱신에서 라벨이 반드시 다시 그려지게 한다.
            _lastHpInt = int.MinValue;
            _lastMaxHpInt = int.MinValue;
            _lastSpInt = int.MinValue;
            _lastBossHpInt = int.MinValue;
            _lastBossHpMaxInt = int.MinValue;
            _lastFGaugePct = int.MinValue;

            _lastCaps = -1;
            _lastTuna = int.MinValue;

            UpdateResources();
            RefreshObjective();
            UpdateVitals(0f);
            UpdateHeroPortrait(0f);
            UpdateCapsBadge(0f);
            UpdateSkillVisuals(0f, true);
            UpdateKungFuDeck(0f, true);
            UpdateReadyGlow(0f);
            UpdateComboFeedback(0f, true);
        }

        // ──────────────────────────────────────────────
        // Update
        // ──────────────────────────────────────────────

        private void Update()
        {
            if (_gm == null)
            {
                _gm = GameManager.Instance;
                if (_gm != null) Subscribe();
                if (_gm == null) return;
            }

            if (_player == null) _player = _gm.player;
            if (_combat == null) _combat = _gm.playerCombat;

            SyncPlayerEvents();

            // 표시 여부는 항상 먼저 판정해야 다시 보이게 될 때 복구된다.
            UpdateHudVisibility();

            // Hide 상태면 시각 갱신을 건너뛴다. (상태 변화는 이벤트로만 반영)
            if (_hudTarget == null || !_hudTarget.IsVisible) return;

            float dt = Time.unscaledDeltaTime;

            UpdateVitals(dt);
            UpdateHeroPortrait(dt);
            UpdateCapsBadge(dt);
            UpdateObjectiveFeedback(dt);
            UpdateSkillVisuals(dt, false);
            UpdateKungFuDeck(dt, false);
            UpdateWallRunIndicator(dt);
            UpdateReadyGlow(dt);
            UpdateBossBar(dt);
            UpdateComboFeedback(dt, false);
            UpdateInteractBob(dt);
        }

        // ──────────────────────────────────────────────
        // Vitals + delayed damage trails
        // ──────────────────────────────────────────────

        private void UpdateVitals(float dt)
        {
            if (_player == null) return;

            _displayHPmax = Mathf.Max(1f, _player.MaxHP);
            _displayStaminaMax = Mathf.Max(1f, _player.MaxStamina);

            float actualHp = _player.CurrentHP;
            float actualSp = _player.CurrentStamina;

            // 사망/소진 시에는 보간값이 1로 남아 "HP 1 / 100"처럼 보이는 것을 막는다.
            if (actualHp <= 0f || Mathf.Abs(_displayHP - actualHp) < 0.05f) _displayHP = actualHp;
            if (actualSp <= 0f || Mathf.Abs(_displayStamina - actualSp) < 0.05f) _displayStamina = actualSp;

            float speed = Mathf.Max(0.01f, barSmoothSpeed);
            float smooth = 1f - Mathf.Exp(-speed * dt);

            _displayHP = Mathf.Lerp(_displayHP, actualHp, smooth);
            _displayStamina = Mathf.Lerp(_displayStamina, actualSp, smooth);

            if (actualHp <= 0f) _displayHP = 0f;
            if (actualSp <= 0f) _displayStamina = 0f;

            float hpRatio = Mathf.Clamp01(_displayHP / _displayHPmax);
            float staminaRatio = Mathf.Clamp01(_displayStamina / _displayStaminaMax);

            UpdateTrail(ref _hpTrailRatio, ref _hpTrailHold, hpRatio, 0.45f, 5.5f, dt);
            UpdateTrail(ref _staminaTrailRatio, ref _staminaTrailHold, staminaRatio, 0.22f, 8f, dt);

            bool lowHp = _player.IsAlive && hpRatio < LowHpThreshold;

            if (hpFill != null)
            {
                hpFill.fillAmount = hpRatio;

                Color hpColor = NyangrakUIKit.AlleyCrimson;

                // Low HP: heartbeat warning pulse on the main crimson fill.
                if (lowHp)
                {
                    float heartbeat = (Mathf.Sin(Time.unscaledTime * 9.5f) + 1f) * 0.5f;
                    Color warning = Color.Lerp(
                        new Color(1f, 0.16f, 0.14f, 1f),
                        new Color(1f, 0.82f, 0.74f, 1f),
                        heartbeat);
                    hpColor = Color.Lerp(hpColor, warning, 0.55f + heartbeat * 0.35f);
                }

                hpFill.color = hpColor;
            }

            if (_hpTrailFill != null)
            {
                _hpTrailFill.fillAmount = _hpTrailRatio;
            }

            if (staminaFill != null)
            {
                staminaFill.fillAmount = staminaRatio;
            }

            if (_staminaTrailFill != null)
            {
                _staminaTrailFill.fillAmount = _staminaTrailRatio;
            }

            int hpInt = Mathf.CeilToInt(Mathf.Max(0f, _displayHP));
            int hpMaxInt = Mathf.CeilToInt(_displayHPmax);
            if (hpText != null && (hpInt != _lastHpInt || hpMaxInt != _lastMaxHpInt))
            {
                _lastHpInt = hpInt;
                _lastMaxHpInt = hpMaxInt;
                hpText.text = $"HP {hpInt} / {hpMaxInt}";
            }

            int spInt = Mathf.CeilToInt(Mathf.Max(0f, _displayStamina));
            if (staminaText != null && spInt != _lastSpInt)
            {
                _lastSpInt = spInt;
                staminaText.text = $"SP {spInt}";
            }

            if (_lowHpPulse != null)
            {
                float targetAlpha = 0f;
                if (lowHp)
                {
                    float pulse = (Mathf.Sin(Time.unscaledTime * 4.6f) + 1f) * 0.5f;
                    targetAlpha = Mathf.Lerp(0.045f, 0.115f, pulse);
                }

                Color c = _lowHpPulse.color;
                c.a = Mathf.MoveTowards(c.a, targetAlpha, dt * 0.35f);
                _lowHpPulse.color = c;
            }
        }

        private static void UpdateTrail(ref float trail, ref float hold, float target, float delay, float speed, float dt)
        {
            if (target >= trail)
            {
                trail = target;
                hold = 0f;
                return;
            }

            hold += dt;
            if (hold < delay) return;

            float step = Mathf.Max(0.15f, (trail - target) * speed) * dt;
            trail = Mathf.Max(target, trail - step);
        }

        private void UpdateHeroPortrait(float dt)
        {
            if (_heroPortraitRoot == null) return;

            if (_heroPortraitShakeTime < PortraitFxDuration)
            {
                _heroPortraitShakeTime += dt;
                float t = Mathf.Clamp01(_heroPortraitShakeTime / PortraitFxDuration);
                float amp = 7f * Mathf.Exp(-6f * t);
                float time = _heroPortraitShakeTime;

                _heroPortraitRoot.anchoredPosition = _heroPortraitBasePos
                    + new Vector2(Mathf.Sin(time * 92f) * amp, Mathf.Cos(time * 74f) * amp * 0.55f);

                float tilt = -2.5f + Mathf.Sin(time * 70f) * amp * 0.35f;
                _heroPortraitRoot.localRotation = Quaternion.Euler(0f, 0f, tilt);
            }
            else
            {
                _heroPortraitRoot.anchoredPosition = _heroPortraitBasePos;
                _heroPortraitRoot.localRotation = Quaternion.Euler(0f, 0f, -2.5f);
            }

            if (_heroPortraitImage == null) return;

            if (_heroPortraitTintTime < PortraitFxDuration)
            {
                _heroPortraitTintTime += dt;
                float t = Mathf.Clamp01(_heroPortraitTintTime / PortraitFxDuration);
                _heroPortraitImage.color = Color.Lerp(new Color(1f, 0.42f, 0.40f, 1f), Color.white, t);
            }
            else
            {
                _heroPortraitImage.color = Color.white;
            }
        }

        private void UpdateCapsBadge(float dt)
        {
            if (_capsRoot == null) return;

            if (_capsPopTime < CapsPopDuration)
            {
                _capsPopTime = Mathf.Min(CapsPopDuration, _capsPopTime + Mathf.Max(dt, 0.0001f));
                float t = Mathf.Clamp01(_capsPopTime / CapsPopDuration);

                // 1.22 → 1.0 elastic return.
                float pop = 1f + 0.22f * Mathf.Exp(-7.5f * t) * Mathf.Cos(t * Mathf.PI * 2.2f);
                _capsRoot.localScale = new Vector3(pop, pop, 1f);
            }
            else
            {
                _capsRoot.localScale = Vector3.one;
            }
        }

        // ──────────────────────────────────────────────
        // Stage objective tracker (runtime)
        // ──────────────────────────────────────────────

        /// <summary>Pulls the current stage objective straight from GameManager.</summary>
        private void RefreshObjective()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            ApplyObjective(
                _gm.CurrentObjectiveTitle,
                _gm.CurrentObjectiveDetail,
                _gm.CurrentZoneIndex,
                _gm.TotalZones,
                true);
        }

        private void HandleObjectiveChanged(string title, string detail, int currentZone, int totalZones)
        {
            ApplyObjective(title, detail, currentZone, totalZones, false);
        }

        private void ApplyObjective(string title, string detail, int currentZone, int totalZones, bool immediate)
        {
            if (totalZones < 1)
            {
                totalZones = _gm != null ? _gm.TotalZones : NyangrakGameplayRules.DefaultTotalZones;
            }
            currentZone = Mathf.Clamp(currentZone, 1, totalZones);

            bool changed = false;

            if (_objectiveZoneText != null)
            {
                string zoneLabel = "ZONE " + currentZone + " / " + totalZones;
                if (_objectiveZoneText.text != zoneLabel)
                {
                    _objectiveZoneText.text = zoneLabel;
                    changed = true;
                }
            }

            if (_objectiveTitleText != null)
            {
                string titleLabel = string.IsNullOrEmpty(title) ? "구간 목표" : title;
                if (_objectiveTitleText.text != titleLabel)
                {
                    _objectiveTitleText.text = titleLabel;
                    changed = true;
                }
            }

            if (_objectiveDetailText != null)
            {
                string detailLabel = string.IsNullOrEmpty(detail) ? "적대 고양이를 격파하라" : detail;
                if (_objectiveDetailText.text != detailLabel)
                {
                    _objectiveDetailText.text = detailLabel;
                    changed = true;
                }

                // 마지막 구간(보스전)에서는 상세 문구를 경고색으로 승격한다.
                _objectiveDetailText.color = currentZone >= totalZones
                    ? NyangrakUIKit.HazardYellow
                    : NyangrakUIKit.MutedInk;
            }

            if (_objectiveAccentBar != null)
            {
                _objectiveAccentBar.color = ObjectiveAccentForZone(currentZone, totalZones);
            }

            UpdateObjectivePips(currentZone, totalZones);

            if (immediate)
            {
                _objectivePopTime = ObjectivePopDuration;
                if (_objectiveRoot != null) _objectiveRoot.localScale = Vector3.one;
            }
            else if (changed)
            {
                // 새 웨이브/구간이 뜨면 카드가 탄성 스케일로 튀어 오른다.
                _objectivePopTime = 0f;
            }
        }

        private static Color ObjectiveAccentForZone(int zone, int totalZones)
        {
            if (totalZones < 1) totalZones = NyangrakGameplayRules.DefaultTotalZones;
            if (zone >= totalZones) return NyangrakUIKit.AlleyCrimson;
            if (zone == 2 || zone == totalZones - 1) return NyangrakUIKit.NeonCyan;
            return NyangrakUIKit.StreetOrange;
        }

        private void UpdateObjectivePips(int currentZone, int totalZones)
        {
            if (_objectivePips == null) return;

            for (int i = 0; i < _objectivePips.Length; i++)
            {
                Image pip = _objectivePips[i];
                if (pip == null) continue;

                int zone = i + 1;
                Color color;

                if (zone > totalZones)
                {
                    color = new Color(1f, 1f, 1f, 0.07f);
                }
                else if (zone < currentZone)
                {
                    color = NyangrakUIKit.JadeMint;          // cleared
                }
                else if (zone == currentZone)
                {
                    color = Color.Lerp(NyangrakUIKit.StreetOrange, NyangrakUIKit.HazardYellow, 0.65f);
                }
                else
                {
                    color = new Color(1f, 1f, 1f, 0.16f);    // upcoming
                }

                if (pip.color != color) pip.color = color;
            }
        }

        private void UpdateObjectiveFeedback(float dt)
        {
            if (_objectiveRoot == null) return;

            if (_objectivePopTime < ObjectivePopDuration)
            {
                _objectivePopTime = Mathf.Min(ObjectivePopDuration, _objectivePopTime + Mathf.Max(dt, 0.0001f));
                float t = Mathf.Clamp01(_objectivePopTime / ObjectivePopDuration);

                // 1.14 → 1.0 elastic pop.
                float pop = 1f + 0.14f * Mathf.Exp(-6.5f * t) * Mathf.Cos(t * Mathf.PI * 2.2f);
                _objectiveRoot.localScale = new Vector3(pop, pop, 1f);
            }
            else if (_objectiveRoot.localScale != Vector3.one)
            {
                _objectiveRoot.localScale = Vector3.one;
            }
        }

        // ──────────────────────────────────────────────
        // 1. Top-left Nabi hero plate
        // ──────────────────────────────────────────────

        private void BuildHeroPlate(Transform parent)
        {
            // 436px 폭: 4:3(1024x768)에서 중앙 NeoBossBar(+BossPortrait)와 절대 겹치지 않는 폭.
            const float plateWidth = 436f;

            RectTransform plate = MakeRect(parent, "NeoHeroPlate",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -20f), new Vector2(plateWidth, 136f));

            RectTransform baseBox = NyangrakUIKit.CreateComicBox(
                plate, "PlateBase", new Vector2(plateWidth, 136f),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                0f, 3f, new Vector2(4f, -4f), true,
                out _, out _);
            NyangrakUIKit.StretchFull(baseBox);

            // Comic portrait badge, tilted like a sticker slapped on the plate.
            Image portrait;
            RectTransform portraitRoot = NyangrakUIKit.CreatePortraitFrame(
                plate, "NabiPortrait", 104f, NyangrakResourcePaths.PortraitNabi, NyangrakUIKit.StreetOrange, out portrait);
            portraitRoot.anchorMin = new Vector2(0f, 1f);
            portraitRoot.anchorMax = new Vector2(0f, 1f);
            portraitRoot.pivot = new Vector2(0f, 1f);
            portraitRoot.anchoredPosition = new Vector2(4f, -12f);
            portraitRoot.localRotation = Quaternion.Euler(0f, 0f, -2.5f);

            _heroPortraitRoot = portraitRoot;
            _heroPortraitBasePos = portraitRoot.anchoredPosition;
            _heroPortraitImage = portrait;

            RectTransform header = MakeRect(plate, "HeroTag",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(114f, -8f), new Vector2(312f, 36f));

            RectTransform headerDash = MakeRect(header, "SlantDash",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(3f, 0f), new Vector2(5f, 26f));
            headerDash.pivot = new Vector2(0.5f, 0.5f);
            Image dashImg = NyangrakUIKit.AddSolidImage(headerDash, NyangrakUIKit.StreetOrange);
            NyangrakUIKit.ApplySkew(dashImg, -0.35f);

            Text nameText = NyangrakUIKit.CreateComicText(
                header, "HeroName", "나비", 21, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, true);
            nameText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            nameText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            nameText.rectTransform.pivot = new Vector2(0f, 0.5f);
            nameText.rectTransform.anchoredPosition = new Vector2(12f, 0f);
            nameText.rectTransform.sizeDelta = new Vector2(70f, 30f);

            RectTransform subTag = MakeRect(header, "SubTag",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(66f, 0f), new Vector2(126f, 16f));
            subTag.pivot = new Vector2(0f, 0.5f);
            Image subImg = NyangrakUIKit.AddSolidImage(subTag, NyangrakUIKit.StreetOrange);
            NyangrakUIKit.ApplySkew(subImg, -0.28f);

            Text subText = NyangrakUIKit.CreateComicText(
                subTag, "SubLabel", "ALLEY CHALLENGER", 10, FontStyle.Bold,
                NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            TextSkew(subText, -0.28f);
            NyangrakUIKit.StretchFull(subText.rectTransform, 2f, 0f, 2f, 0f);

            // HP gauge with delayed SF6-style damage trail.
            RectTransform hpGauge = NyangrakUIKit.CreateSkewedGauge(
                plate, "HeroHPGauge", new Vector2(308f, 30f),
                NyangrakUIKit.AlleyCrimson,
                new Color(1f, 0.92f, 0.70f, 1f),
                -0.18f, out hpFill, out _hpTrailFill);
            PlaceComic(hpGauge, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(114f, -48f));

            hpText = CreateGaugeLabel(hpGauge, "HPText", "HP 100 / 100", 13, TextAnchor.MiddleRight, 12f);

            // Stamina gauge with a subtle white catch-up trail.
            RectTransform spGauge = NyangrakUIKit.CreateSkewedGauge(
                plate, "HeroSPGauge", new Vector2(266f, 22f),
                NyangrakUIKit.NeonCyan,
                new Color(1f, 1f, 1f, 0.55f),
                -0.18f, out staminaFill, out _staminaTrailFill);
            PlaceComic(spGauge, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(114f, -81f));

            staminaText = CreateGaugeLabel(spGauge, "SPText", "SP 100", 11, TextAnchor.MiddleRight, 10f);

            // Bottle cap sticker badge.
            RectTransform caps = NyangrakUIKit.CreateComicBox(
                plate, "BottleCapBadge", new Vector2(168f, 28f),
                NyangrakUIKit.AsphaltCard, NyangrakUIKit.InkBlack,
                -0.16f, 3f, new Vector2(3f, -3f), false,
                out _, out _);
            PlaceComic(caps, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(114f, -106f));
            _capsRoot = caps;

            Image capsIcon = CreateSpriteImage(caps, "CapIcon", NyangrakUIKit.LoadIcon("icon_caps"),
                NyangrakUIKit.HazardYellow, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(8f, 0f), new Vector2(20f, 20f), true);
            if (capsIcon != null) capsIcon.raycastTarget = false;

            bottleCapText = NyangrakUIKit.CreateComicText(
                caps, "CapText", "병뚜껑 0", 13, FontStyle.Bold,
                NyangrakUIKit.HazardYellow, TextAnchor.MiddleLeft, true, false);
            bottleCapText.rectTransform.anchorMin = new Vector2(0f, 0f);
            bottleCapText.rectTransform.anchorMax = new Vector2(1f, 1f);
            bottleCapText.rectTransform.offsetMin = new Vector2(34f, 1f);
            bottleCapText.rectTransform.offsetMax = new Vector2(-6f, -1f);
        }

        // ──────────────────────────────────────────────
        // 1-b. Stage objective tracker (NeoObjectiveCard)
        // ──────────────────────────────────────────────

        /// <summary>
        /// NeoHeroPlate(y = -20 ~ -156) 바로 아래에 10px 간격으로 붙는 구간 목표 카드.
        /// 하단 -236에서 끝나므로 4:3(1024x768)에서도 상단 중앙 보스 바/하단 스킬 덱과 겹치지 않는다.
        /// </summary>
        private void BuildObjectiveCard(Transform parent)
        {
            const float cardWidth = 368f;
            const float cardHeight = 70f;
            const float textLeft = 24f;
            const float textWidth = cardWidth - 36f;

            RectTransform card = NyangrakUIKit.CreateComicBox(
                parent, "NeoObjectiveCard", new Vector2(cardWidth, cardHeight),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                0f, 3f, new Vector2(4f, -4f), true,
                out _, out _);
            card.anchorMin = new Vector2(0f, 1f);
            card.anchorMax = new Vector2(0f, 1f);
            card.pivot = new Vector2(0f, 1f);
            card.anchoredPosition = new Vector2(24f, -166f);
            _objectiveRoot = card;

            // 좌측 세로 액센트 바 (구간별 색상).
            RectTransform accent = MakeRect(card, "ObjectiveAccent",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(7f, -7f), new Vector2(6f, cardHeight - 14f));
            _objectiveAccentBar = NyangrakUIKit.AddSolidImage(accent, NyangrakUIKit.StreetOrange);

            // 상단 행: 구간 배지 필 + 5개 진행 핍.
            RectTransform badge = NyangrakUIKit.CreateComicBox(
                card, "ZoneBadge", new Vector2(94f, 19f),
                NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack,
                -0.18f, 2f, new Vector2(2.5f, -2.5f), false,
                out _, out _);
            PlaceComic(badge, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(textLeft, -6f));

            _objectiveZoneText = NyangrakUIKit.CreateComicText(
                badge, "ZoneLabel", $"ZONE 1 / {NyangrakGameplayRules.DefaultTotalZones}", 11, FontStyle.Bold,
                NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(_objectiveZoneText.rectTransform, 4f, 0f, 4f, 0f);
            TextSkew(_objectiveZoneText, -0.18f);

            _objectivePips = new Image[ObjectivePipCount];
            for (int i = 0; i < ObjectivePipCount; i++)
            {
                RectTransform pip = NyangrakUIKit.CreateComicBox(
                    card, "ZonePip_" + i, new Vector2(18f, 7f),
                    NyangrakUIKit.AsphaltLight, NyangrakUIKit.InkBlack,
                    -0.24f, 1f, Vector2.zero, false,
                    out Image pipFill, out _);
                PlaceComic(pip, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(128f + i * 23f, -12f));
                _objectivePips[i] = pipFill;
            }

            // 목표 제목 / 상세 (둘 다 자동 축소로 잘림 방지).
            _objectiveTitleText = NyangrakUIKit.CreateComicText(
                card, "ObjectiveTitle", "1구간: 골목 입구", 14, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, true);
            PlaceComic(_objectiveTitleText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(textLeft, -28f));
            _objectiveTitleText.rectTransform.sizeDelta = new Vector2(textWidth, 20f);
            _objectiveTitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _objectiveTitleText.verticalOverflow = VerticalWrapMode.Truncate;
            _objectiveTitleText.resizeTextForBestFit = true;
            _objectiveTitleText.resizeTextMinSize = 10;
            _objectiveTitleText.resizeTextMaxSize = 14;

            _objectiveDetailText = NyangrakUIKit.CreateComicText(
                card, "ObjectiveDetail", "WAVE 1/2 · 적대 고양이 격파", 12, FontStyle.Bold,
                NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, true, false);
            PlaceComic(_objectiveDetailText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(textLeft, -48f));
            _objectiveDetailText.rectTransform.sizeDelta = new Vector2(textWidth, 17f);
            _objectiveDetailText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _objectiveDetailText.verticalOverflow = VerticalWrapMode.Truncate;
            _objectiveDetailText.resizeTextForBestFit = true;
            _objectiveDetailText.resizeTextMinSize = 9;
            _objectiveDetailText.resizeTextMaxSize = 12;
        }

        // ──────────────────────────────────────────────
        // 2. Top-center boss plate
        // ──────────────────────────────────────────────

        private void BuildBossPlate(Transform parent)
        {
            // 640px 폭 + 중앙 정렬: 4:3(1024x768)에서도 좌측 NeoHeroPlate(436px)와 겹치지 않는다.
            const float bossPlateWidth = 640f;

            RectTransform plate = NyangrakUIKit.CreateComicBox(
                parent, "NeoBossBar", new Vector2(bossPlateWidth, 104f),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                0f, 4f, new Vector2(6f, -6f), true,
                out _, out _);
            plate.anchorMin = new Vector2(0.5f, 1f);
            plate.anchorMax = new Vector2(0.5f, 1f);
            plate.pivot = new Vector2(0.5f, 1f);
            plate.anchoredPosition = new Vector2(0f, -18f);

            bossBarRoot = plate.gameObject;

            // Diagonal caution stripe across the top, crimson in phase 2.
            RectTransform stripe = MakeRect(plate, "HazardStripe",
                new Vector2(0f, 1f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero);
            stripe.offsetMin = new Vector2(5f, -15f);
            stripe.offsetMax = new Vector2(-5f, -5f);
            _bossHazardStripe = NyangrakUIKit.AddSolidImage(
                stripe, Color.white, NyangrakUIKit.GetHazardStripeSprite(false));
            _bossHazardStripe.type = Image.Type.Tiled;
            _bossHazardStripe.raycastTarget = false;

            // Boss portrait protrudes off the left edge.
            RectTransform portraitRoot = NyangrakUIKit.CreatePortraitFrame(
                plate, "BossPortrait", 88f, NyangrakResourcePaths.PortraitBossDtungho, NyangrakUIKit.AlleyCrimson,
                out Image bossPortrait);
            portraitRoot.anchorMin = new Vector2(0f, 1f);
            portraitRoot.anchorMax = new Vector2(0f, 1f);
            portraitRoot.pivot = new Vector2(0f, 0.5f);
            portraitRoot.anchoredPosition = new Vector2(-34f, -56f);
            portraitRoot.localRotation = Quaternion.Euler(0f, 0f, 2f);
            _bossPortraitRoot = portraitRoot;
            _bossPortraitImage = bossPortrait;

            bossNameText = NyangrakUIKit.CreateComicText(
                plate, "BossNameText", "BOSS", 22, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, true);
            bossNameText.rectTransform.anchorMin = new Vector2(0f, 1f);
            bossNameText.rectTransform.anchorMax = new Vector2(0f, 1f);
            bossNameText.rectTransform.pivot = new Vector2(0f, 1f);
            bossNameText.rectTransform.anchoredPosition = new Vector2(100f, -16f);
            bossNameText.rectTransform.sizeDelta = new Vector2(330f, 32f);
            bossNameText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bossNameText.verticalOverflow = VerticalWrapMode.Truncate;
            bossNameText.resizeTextForBestFit = true;
            bossNameText.resizeTextMinSize = 13;
            bossNameText.resizeTextMaxSize = 22;

            // Phase badge sticker.
            RectTransform badge = NyangrakUIKit.CreateComicBox(
                plate, "BossPhaseBadge", new Vector2(186f, 26f),
                NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack,
                -0.16f, 3f, new Vector2(3f, -3f), false,
                out Image badgeFill, out _);
            PlaceComic(badge, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -14f), new Vector2(1f, 1f));
            _bossPhaseBadgeFill = badgeFill;
            _bossPhaseBadgeRoot = badge;

            bossPhaseText = NyangrakUIKit.CreateComicText(
                badge, "BossPhaseText", "PHASE 1", 12, FontStyle.Bold,
                NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(bossPhaseText.rectTransform, 6f, 0f, 6f, 0f);

            // Wide boss HP gauge with gold catch-up trail + 50% phase notch.
            RectTransform bossGauge = NyangrakUIKit.CreateSkewedGauge(
                plate, "BossHPGauge", new Vector2(516f, 28f),
                NyangrakUIKit.AlleyCrimson,
                NyangrakUIKit.HazardYellow,
                -0.16f, out bossHpFill, out _bossHpTrailFill);
            PlaceComic(bossGauge, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(104f, -62f));

            RectTransform notch = MakeRect(bossGauge, "PhaseNotch",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(3f, 0f));
            notch.pivot = new Vector2(0.5f, 0.5f);
            _bossPhaseNotch = NyangrakUIKit.AddSolidImage(notch, new Color(1f, 0.97f, 0.86f, 1f));
            _bossPhaseNotch.raycastTarget = false;
            NyangrakUIKit.ApplySkew(_bossPhaseNotch, -0.16f);

            bossHpText = CreateGaugeLabel(bossGauge, "BossHPText", "100 / 100", 13, TextAnchor.MiddleRight, 12f);
            AddLabelTag(bossGauge, "BOSS", new Vector2(12f, 0f));
        }

        // ──────────────────────────────────────────────
        // 3. Top-right comic combo counter
        // ──────────────────────────────────────────────

        private void BuildComboPanel(Transform parent)
        {
            RectTransform panel = NyangrakUIKit.CreateComicBox(
                parent, "NeoComboPanel", new Vector2(290f, 126f),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                -0.14f, 3.5f, new Vector2(5f, -5f), true,
                out _, out _);
            PlaceComic(panel, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-26f, -22f), new Vector2(1f, 1f));

            _comboGroup = panel.GetComponent<CanvasGroup>();
            if (_comboGroup == null) _comboGroup = panel.gameObject.AddComponent<CanvasGroup>();
            _comboGroup.interactable = false;
            _comboGroup.blocksRaycasts = false;
            _comboGroup.alpha = 0f;

            // Hazard-yellow accent bar on the left edge.
            RectTransform accent = MakeRect(panel, "ComboAccent",
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(9f, 10f), new Vector2(6f, -20f));
            accent.offsetMin = new Vector2(9f, 10f);
            accent.offsetMax = new Vector2(15f, -10f);
            Image accentImg = NyangrakUIKit.AddSolidImage(accent, NyangrakUIKit.HazardYellow);
            NyangrakUIKit.ApplySkew(accentImg, -0.14f);

            _comboCountRect = MakeRect(panel, "ComboCountArea",
                new Vector2(0f, 0.29f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero);
            _comboCountRect.offsetMin = new Vector2(22f, 0f);
            _comboCountRect.offsetMax = new Vector2(-10f, -2f);

            _comboCountText = NyangrakUIKit.CreateComicText(
                _comboCountRect, "ComboCountText", string.Empty, 46, FontStyle.Bold,
                NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, true, true);
            NyangrakUIKit.StretchFull(_comboCountText.rectTransform);
            _comboCountText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // Skewed rank ribbon.
            RectTransform ribbon = MakeRect(panel, "ComboRankRibbon",
                new Vector2(0f, 0.13f), new Vector2(1f, 0.29f),
                Vector2.zero, Vector2.zero);
            ribbon.offsetMin = new Vector2(22f, 0f);
            ribbon.offsetMax = new Vector2(-10f, -2f);
            _comboRankBg = NyangrakUIKit.AddSolidImage(ribbon, new Color(1f, 0.43f, 0.10f, 0.22f));
            NyangrakUIKit.ApplySkew(_comboRankBg, -0.22f);

            _comboRankText = NyangrakUIKit.CreateComicText(
                ribbon, "ComboRankText", string.Empty, 15, FontStyle.Bold,
                NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, true, false);
            NyangrakUIKit.StretchFull(_comboRankText.rectTransform, 4f, 0f, 4f, 0f);
            _comboRankText.resizeTextForBestFit = true;
            _comboRankText.resizeTextMinSize = 10;
            _comboRankText.resizeTextMaxSize = 15;

            // Combo decay gauge.
            RectTransform track = MakeRect(panel, "ComboTimerTrack",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 8f), new Vector2(240f, 6f));
            track.pivot = new Vector2(0.5f, 0f);
            Image trackImg = NyangrakUIKit.AddSolidImage(track, new Color(1f, 1f, 1f, 0.14f));
            NyangrakUIKit.ApplySkew(trackImg, -0.15f);

            RectTransform fillRt = MakeRect(track, "ComboTimerFill",
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            _comboTimerFill = NyangrakUIKit.AddSolidImage(fillRt, NyangrakUIKit.HazardYellow);
            _comboTimerFill.type = Image.Type.Filled;
            _comboTimerFill.fillMethod = Image.FillMethod.Horizontal;
            _comboTimerFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _comboTimerFill.fillAmount = 0f;
            NyangrakUIKit.ApplySkew(_comboTimerFill, -0.15f);
        }

        // ──────────────────────────────────────────────
        // 4. Unified street-comic action skill cards
        // ──────────────────────────────────────────────

        private SkillCard CreateActionSkillCard(
            Transform parent,
            string name,
            Vector2 anchoredPosition,
            Vector2 size,
            string keyIcon,
            string skillIcon,
            string label,
            Color accent,
            out Image cooldownOverlay,
            out Text cooldownText,
            int labelSize = 12,
            float iconSize = 42f)
        {
            RectTransform root = NyangrakUIKit.CreateComicBox(
                parent, name, size,
                NyangrakUIKit.AsphaltCard, NyangrakUIKit.InkBlack,
                -0.10f, 3.5f, new Vector2(4f, -4f), false,
                out _, out Image border);
            root.anchorMin = new Vector2(0f, 0f);
            root.anchorMax = new Vector2(0f, 0f);
            root.pivot = new Vector2(0f, 0f);
            root.anchoredPosition = anchoredPosition;

            SkillCard card = new SkillCard
            {
                Rect = root,
                Border = border,
                Accent = accent,
                BaseBorder = NyangrakUIKit.InkBlack,
                PopTime = 1f,
                WasOnCooldown = false
            };

            // Vivid accent strip along the top edge.
            RectTransform strip = MakeRect(root, "AccentStrip",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(3.5f, -3.5f), new Vector2(size.x - 7f, 6f));
            strip.anchorMax = new Vector2(1f, 1f);
            strip.offsetMin = new Vector2(3.5f, -9.5f);
            strip.offsetMax = new Vector2(-3.5f, -3.5f);
            card.AccentStrip = NyangrakUIKit.AddSolidImage(strip, accent);
            NyangrakUIKit.ApplySkew(card.AccentStrip, -0.10f);

            // Big crisp Kenney skill glyph, centered in the card body.
            card.Icon = CreateSpriteImage(root, "SkillIcon", NyangrakUIKit.LoadIcon(skillIcon),
                Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 4f), new Vector2(iconSize, iconSize), true);

            // Bold Korean skill label under the icon.
            card.Label = NyangrakUIKit.CreateComicText(
                root, "SkillLabel", label, labelSize, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.MiddleCenter, true, false);
            card.Label.rectTransform.anchorMin = new Vector2(0f, 0f);
            card.Label.rectTransform.anchorMax = new Vector2(1f, 0f);
            card.Label.rectTransform.pivot = new Vector2(0.5f, 0f);
            card.Label.rectTransform.anchoredPosition = new Vector2(0f, 7f);
            card.Label.rectTransform.sizeDelta = new Vector2(-6f, 16f);
            card.Label.resizeTextForBestFit = true;
            card.Label.resizeTextMinSize = 8;
            card.Label.resizeTextMaxSize = labelSize;

            // Dark vertical cooldown wipe + bold gold countdown.
            RectTransform overlayRt = MakeRect(root, "CooldownOverlay",
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                Vector2.zero, Vector2.zero);
            overlayRt.anchorMax = Vector2.one;
            overlayRt.offsetMin = new Vector2(3.5f, 3.5f);
            overlayRt.offsetMax = new Vector2(-3.5f, -3.5f);
            cooldownOverlay = NyangrakUIKit.AddSolidImage(overlayRt, new Color(0f, 0f, 0f, 0.66f));
            cooldownOverlay.type = Image.Type.Filled;
            cooldownOverlay.fillMethod = Image.FillMethod.Vertical;
            cooldownOverlay.fillOrigin = (int)Image.OriginVertical.Bottom;
            cooldownOverlay.fillAmount = 0f;
            NyangrakUIKit.ApplySkew(cooldownOverlay, -0.10f);
            cooldownOverlay.enabled = false;

            cooldownText = NyangrakUIKit.CreateComicText(
                root, "CooldownText", string.Empty, 17, FontStyle.Bold,
                NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, true, true);
            NyangrakUIKit.StretchFull(cooldownText.rectTransform, 0f, 6f, 0f, 8f);
            cooldownText.enabled = false;

            // Protruding dark-ink keycap badge on the top-left corner (always crisp, above the wipe).
            RectTransform keyBadge = NyangrakUIKit.CreateComicBox(
                root, "KeycapBadge", new Vector2(30f, 30f),
                NyangrakUIKit.InkBlack, accent,
                -0.06f, 2f, new Vector2(2.5f, -2.5f), false,
                out _, out _);
            keyBadge.anchorMin = new Vector2(0f, 1f);
            keyBadge.anchorMax = new Vector2(0f, 1f);
            keyBadge.pivot = new Vector2(0f, 1f);
            keyBadge.anchoredPosition = new Vector2(2f, 5f);

            CreateSpriteImage(keyBadge, "KeycapIcon", NyangrakUIKit.LoadIcon(keyIcon),
                Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(22f, 22f), true);

            card.CooldownOverlay = cooldownOverlay;
            card.TimerText = cooldownText;
            return card;
        }

        private void BuildKungFuDeck(Transform parent)
        {
            RectTransform deck = MakeRect(parent, "NeoKungFuDeck",
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 22f), new Vector2(374f, 150f));
            deck.pivot = new Vector2(0f, 0f);

            BuildDeckBadge(deck, "★ 냥권 무술 · 벽타기", NyangrakUIKit.HazardYellow, 0f);

            _kungFuCards = new SkillCard[KungFuSlotCount];

            _kungFuCards[0] = CreateActionSkillCard(
                deck, "Card_CraneKick", new Vector2(0f, 26f), new Vector2(86f, 98f),                "key_rmb", "icon_crane", "학권/쓸기", NyangrakUIKit.JadeMint,
                out _, out _);

            _kungFuCards[1] = CreateActionSkillCard(
                deck, "Card_AirDive", new Vector2(96f, 26f), new Vector2(86f, 98f),
                "key_lmb", "icon_dive", "급강하", NyangrakUIKit.HazardYellow,
                out _, out _);

            _kungFuCards[2] = CreateActionSkillCard(
                deck, "Card_Parry", new Vector2(192f, 26f), new Vector2(86f, 98f),
                "key_c", "icon_parry", "태극반격", NyangrakUIKit.JadeMint,
                out _, out _);

            _kungFuCards[3] = CreateActionSkillCard(
                deck, "Card_Hurricane", new Vector2(288f, 26f), new Vector2(86f, 98f),
                "key_v", "icon_hurricane", "용권각", NyangrakUIKit.StreetOrange,
                out _, out _);
        }

        private void BuildCoreSkillDeck(Transform parent)
        {
            RectTransform deck = MakeRect(parent, "NeoCoreSkillDeck",
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 22f), new Vector2(502f, 160f));
            deck.pivot = new Vector2(1f, 0f);

            BuildDeckBadge(deck, "⚡ 핵심 스킬 · 필살기", NyangrakUIKit.StreetOrange, 1f);

            const float cardY = 26f;

            _qCard = CreateActionSkillCard(
                deck, "Card_Q", new Vector2(0f, cardY), new Vector2(86f, 98f),
                "key_q", "icon_flurry", "냥냥난무", NyangrakUIKit.StreetOrange,
                out qCooldownOverlay, out qCooldownText);

            _eCard = CreateActionSkillCard(
                deck, "Card_E", new Vector2(96f, cardY), new Vector2(86f, 98f),
                "key_e", "icon_laser", "레이저", NyangrakUIKit.AlleyCrimson,
                out eCooldownOverlay, out eCooldownText);

            _rCard = CreateActionSkillCard(
                deck, "Card_R", new Vector2(192f, cardY), new Vector2(86f, 98f),
                "key_r", "icon_slam", "배치기", NyangrakUIKit.NeonCyan,
                out rCooldownOverlay, out rCooldownText);

            // Hero ultimate card: taller, with a vertical gauge rising inside it.
            _fCard = CreateActionSkillCard(
                deck, "Skill_F", new Vector2(288f, 24f), new Vector2(118f, 106f),
                "key_f", "icon_swarm", "냥떼습격", NyangrakUIKit.StreetOrange,
                out _, out _, 12, 44f);
            // Rising full-card fiery vertical ultimate gauge behind the icon.
            RectTransform fFillRt = MakeRect(_fCard.Rect, "FGaugeFill",
                Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
            fFillRt.offsetMin = new Vector2(4f, 4f);
            fFillRt.offsetMax = new Vector2(-4f, -10f);
            fGaugeFill = NyangrakUIKit.AddSolidImage(fFillRt, new Color(1f, 0.54f, 0.08f, 0.72f));
            fGaugeFill.type = Image.Type.Filled;
            fGaugeFill.fillMethod = Image.FillMethod.Vertical;
            fGaugeFill.fillOrigin = (int)Image.OriginVertical.Bottom;
            fGaugeFill.fillAmount = 0f;
            NyangrakUIKit.ApplySkew(fGaugeFill, -0.10f);
            // Place behind the icon/label/keycap, right above the card's base fill.
            Transform baseFill = _fCard.Rect.Find("Fill");
            if (baseFill != null) fFillRt.SetSiblingIndex(baseFill.GetSiblingIndex() + 1);

            // Fiery ready glow plate that pulses behind the border.
            RectTransform glowRt = MakeRect(_fCard.Rect, "FReadyGlow",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(126f, 114f));
            glowRt.pivot = new Vector2(0.5f, 0.5f);
            fReadyGlow = NyangrakUIKit.AddSolidImage(glowRt, new Color(1f, 0.72f, 0.14f, 0.30f));
            NyangrakUIKit.ApplySkew(fReadyGlow, -0.10f);
            fReadyGlow.raycastTarget = false;
            glowRt.SetAsFirstSibling();

            fGaugeText = NyangrakUIKit.CreateComicText(
                _fCard.Rect, "FGaugeText", "0%", 11, FontStyle.Bold,
                NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, true, false);
            fGaugeText.rectTransform.anchorMin = new Vector2(0f, 1f);
            fGaugeText.rectTransform.anchorMax = new Vector2(1f, 1f);
            fGaugeText.rectTransform.pivot = new Vector2(0.5f, 1f);
            fGaugeText.rectTransform.offsetMin = new Vector2(36f, -26f);
            fGaugeText.rectTransform.offsetMax = new Vector2(-8f, -12f);

            // Tuna can card.
            _tunaCard = CreateActionSkillCard(
                deck, "Item_Tuna", new Vector2(414f, cardY), new Vector2(86f, 98f),
                "key_1", "icon_tuna", "참치 x1", NyangrakUIKit.JadeMint,
                out _, out _);
            _tunaCard.Icon.color = NyangrakUIKit.JadeMint;

            tunaCanText = _tunaCard.Label;
        }

        private void BuildDeckBadge(RectTransform deck, string text, Color accent, float direction)
        {
            RectTransform badge = NyangrakUIKit.CreateComicBox(
                deck, "DeckBadge", new Vector2(230f, 24f),
                NyangrakUIKit.InkBlack, NyangrakUIKit.InkBlack,
                -0.16f, 2.5f, new Vector2(3f, -3f), false,
                out _, out Image border);
            if (border != null) border.color = accent;

            badge.anchorMin = new Vector2(direction < 0.5f ? 0f : 1f, 1f);
            badge.anchorMax = badge.anchorMin;
            badge.pivot = new Vector2(direction < 0.5f ? 0f : 1f, 1f);
            badge.anchoredPosition = new Vector2(direction < 0.5f ? 6f : -6f, 2f);

            Text label = NyangrakUIKit.CreateComicText(
                badge, "DeckLabel", text, 11, FontStyle.Bold,
                accent, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(label.rectTransform, 10f, 0f, 10f, 0f);
            TextSkew(label, -0.16f);
        }

        private Text CreateGaugeLabel(RectTransform gauge, string name, string content, int size, TextAnchor anchor, float pad)
        {
            Text label = NyangrakUIKit.CreateComicText(
                gauge, name, content, size, FontStyle.Bold,
                NyangrakUIKit.PaperCream, anchor, true, true);
            NyangrakUIKit.StretchFull(label.rectTransform, pad, 0f, pad, 0f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            return label;
        }

        private void AddLabelTag(RectTransform gauge, string tagText, Vector2 offset)
        {
            Text tag = NyangrakUIKit.CreateComicText(
                gauge, "GaugeTag", tagText, 10, FontStyle.Bold,
                new Color(1f, 0.85f, 0.75f, 1f), TextAnchor.MiddleLeft, true, false);
            tag.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            tag.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            tag.rectTransform.pivot = new Vector2(0f, 0.5f);
            tag.rectTransform.anchoredPosition = offset;
            tag.rectTransform.sizeDelta = new Vector2(60f, 20f);
        }

        // ──────────────────────────────────────────────
        // 5. Bottom-center wall-run strip / interact / banner
        // ──────────────────────────────────────────────

        private void BuildWallRunStrip(Transform parent)
        {
            RectTransform strip = NyangrakUIKit.CreateComicBox(
                parent, "NeoWallRunBar", new Vector2(360f, 48f),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                -0.16f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            strip.anchorMin = new Vector2(0.5f, 0f);
            strip.anchorMax = new Vector2(0.5f, 0f);
            strip.pivot = new Vector2(0.5f, 0f);
            strip.anchoredPosition = new Vector2(0f, 128f);

            _wallRunGroup = strip.GetComponent<CanvasGroup>();
            if (_wallRunGroup == null) _wallRunGroup = strip.gameObject.AddComponent<CanvasGroup>();
            _wallRunGroup.interactable = false;
            _wallRunGroup.blocksRaycasts = false;
            _wallRunAlpha = 0f;
            _wallRunGroup.alpha = 0f;

            CreateSpriteImage(strip, "SpaceKey", NyangrakUIKit.LoadIcon("key_space"),
                Color.white, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(10f, 0f), new Vector2(22f, 22f), true);

            // 점프 키 문구는 현재 바인딩 표시 문자열을 따라간다. (리바인딩 시 자동 동기화)
            Text jumpLabel = NyangrakUIKit.CreateComicText(
                strip, "JumpLabel", $"{GetKeyLabel("Jump", NyangrakGameplayRules.KeyLabelJump)} 벽 점프", 11, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, false);
            jumpLabel.resizeTextForBestFit = true;
            jumpLabel.resizeTextMinSize = 8;
            jumpLabel.resizeTextMaxSize = 11;
            jumpLabel.rectTransform.anchorMin = new Vector2(0f, 0f);
            jumpLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
            jumpLabel.rectTransform.pivot = new Vector2(0f, 0.5f);
            jumpLabel.rectTransform.offsetMin = new Vector2(36f, 0f);
            jumpLabel.rectTransform.offsetMax = new Vector2(96f, 0f);

            CreateSpriteImage(strip, "LmbKey", NyangrakUIKit.LoadIcon("key_lmb"),
                Color.white, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(100f, 0f), new Vector2(22f, 22f), true);

            Text diveLabel = NyangrakUIKit.CreateComicText(
                strip, "DiveLabel", $"{GetKeyLabel("HeavyKick", "RMB")} 벽차기 급강하", 11, FontStyle.Bold,
                NyangrakUIKit.HazardYellow, TextAnchor.MiddleLeft, true, false);
            diveLabel.resizeTextForBestFit = true;
            diveLabel.resizeTextMinSize = 8;
            diveLabel.resizeTextMaxSize = 11;
            diveLabel.rectTransform.anchorMin = new Vector2(0f, 0f);
            diveLabel.rectTransform.anchorMax = new Vector2(0f, 1f);
            diveLabel.rectTransform.pivot = new Vector2(0f, 0.5f);
            diveLabel.rectTransform.offsetMin = new Vector2(126f, 0f);
            diveLabel.rectTransform.offsetMax = new Vector2(246f, 0f);

            RectTransform track = MakeRect(strip, "WallRunTrack",
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                Vector2.zero, Vector2.zero);
            track.offsetMin = new Vector2(252f, 6f);
            track.offsetMax = new Vector2(-14f, 14f);
            Image trackImg = NyangrakUIKit.AddSolidImage(track, new Color(1f, 1f, 1f, 0.14f));
            NyangrakUIKit.ApplySkew(trackImg, -0.16f);

            RectTransform fillRt = MakeRect(track, "WallRunFill",
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            _wallRunFill = NyangrakUIKit.AddSolidImage(fillRt, NyangrakUIKit.NeonCyan);
            _wallRunFill.type = Image.Type.Filled;
            _wallRunFill.fillMethod = Image.FillMethod.Horizontal;
            _wallRunFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _wallRunFill.fillAmount = 1f;
            NyangrakUIKit.ApplySkew(_wallRunFill, -0.16f);
        }

        private void BuildInteractSticker(Transform parent)
        {
            RectTransform sticker = NyangrakUIKit.CreateComicBox(
                parent, "NeoInteractPrompt", new Vector2(380f, 52f),
                NyangrakUIKit.AsphaltCard, NyangrakUIKit.JadeMint,
                -0.14f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            sticker.anchorMin = new Vector2(0.5f, 0f);
            sticker.anchorMax = new Vector2(0.5f, 0f);
            sticker.pivot = new Vector2(0.5f, 0f);
            sticker.anchoredPosition = new Vector2(0f, 194f);

            interactPromptRoot = sticker.gameObject;
            _interactRootRect = sticker;
            _interactBasePos = sticker.anchoredPosition;

            CreateSpriteImage(sticker, "GKey", NyangrakUIKit.LoadIcon("key_g"),
                NyangrakUIKit.PaperCream, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(12f, 0f), new Vector2(30f, 30f), true);

            CreateSpriteImage(sticker, "ShopIcon", NyangrakUIKit.LoadIcon("icon_shop"),
                NyangrakUIKit.JadeMint, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(46f, 0f), new Vector2(24f, 24f), true);

            interactPromptText = NyangrakUIKit.CreateComicText(
                sticker, "InteractText", string.Empty, 15, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, false);
            interactPromptText.rectTransform.anchorMin = new Vector2(0f, 0f);
            interactPromptText.rectTransform.anchorMax = new Vector2(1f, 1f);
            interactPromptText.rectTransform.offsetMin = new Vector2(76f, 2f);
            interactPromptText.rectTransform.offsetMax = new Vector2(-14f, -2f);
            interactPromptText.horizontalOverflow = HorizontalWrapMode.Wrap;
            interactPromptText.verticalOverflow = VerticalWrapMode.Truncate;
            interactPromptText.resizeTextForBestFit = true;
            interactPromptText.resizeTextMinSize = 10;
            interactPromptText.resizeTextMaxSize = 15;
        }

        private void BuildBannerRibbon(Transform parent)
        {
            RectTransform ribbon = NyangrakUIKit.CreateComicBox(
                parent, "NeoBannerPanel", new Vector2(720f, 54f),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                -0.14f, 4f, new Vector2(5f, -5f), true,
                out _, out _);
            ribbon.anchorMin = new Vector2(0.5f, 1f);
            ribbon.anchorMax = new Vector2(0.5f, 1f);
            ribbon.pivot = new Vector2(0.5f, 1f);
            ribbon.anchoredPosition = new Vector2(0f, -132f);

            bannerRoot = ribbon.gameObject;

            AddCautionStrip(ribbon, "TopCaution", true);
            AddCautionStrip(ribbon, "BottomCaution", false);

            bannerText = NyangrakUIKit.CreateComicText(
                ribbon, "BannerText", string.Empty, 22, FontStyle.Bold,
                NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, true, true);
            NyangrakUIKit.StretchFull(bannerText.rectTransform, 22f, 8f, 22f, 8f);
            bannerText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bannerText.verticalOverflow = VerticalWrapMode.Truncate;
            bannerText.resizeTextForBestFit = true;
            bannerText.resizeTextMinSize = 12;
            bannerText.resizeTextMaxSize = 22;
        }

        private void AddCautionStrip(RectTransform parent, string name, bool top)
        {
            RectTransform strip = MakeRect(parent, name,
                new Vector2(0f, top ? 1f : 0f), new Vector2(1f, top ? 1f : 0f),
                Vector2.zero, Vector2.zero);
            strip.offsetMin = new Vector2(5f, top ? -9f : 5f);
            strip.offsetMax = new Vector2(-5f, top ? -5f : 9f);

            Image img = NyangrakUIKit.AddSolidImage(strip, Color.white, NyangrakUIKit.GetHazardStripeSprite(false));
            img.type = Image.Type.Tiled;
            img.raycastTarget = false;
            NyangrakUIKit.ApplySkew(img, -0.14f);
        }

        private void BuildLowHpPulse(Transform parent)
        {
            RectTransform pulse = MakeRect(parent, "LowHpPulse",
                new Vector2(0f, 0f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero);
            NyangrakUIKit.StretchFull(pulse);
            _lowHpPulse = NyangrakUIKit.AddSolidImage(pulse, new Color(0.85f, 0.06f, 0.10f, 0f));
            _lowHpPulse.raycastTarget = false;
        }

        private void BuildScreenFlash(Transform hudTransform)
        {
            // Kept on the parent Canvas as the last sibling so it paints over every HUD element.
            Transform parent = hudTransform.parent != null ? hudTransform.parent : hudTransform;

            RectTransform flashRect = NyangrakUIKit.CreateRect(parent, "ScreenFlashOverlay");
            NyangrakUIKit.StretchFull(flashRect);

            _screenFlash = flashRect.GetComponent<Image>();
            if (_screenFlash == null) _screenFlash = flashRect.gameObject.AddComponent<Image>();
            _screenFlash.sprite = NyangrakUIKit.GetWhiteSprite();
            _screenFlash.type = Image.Type.Simple;
            _screenFlash.raycastTarget = false;
            _screenFlash.enabled = true;
            _screenFlash.color = new Color(1f, 1f, 1f, 0f);

            flashRect.SetAsLastSibling();
        }

        // ──────────────────────────────────────────────
        // Neo-Seoul layout helpers
        // ──────────────────────────────────────────────

        private static RectTransform MakeRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            RectTransform rt = NyangrakUIKit.CreateRect(parent, name);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private static void PlaceComic(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2? pivot = null)
        {
            if (rt == null) return;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot ?? new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
        }

        private static Image CreateSpriteImage(
            Transform parent,
            string name,
            Sprite sprite,
            Color tint,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pos,
            Vector2 size,
            bool preserveAspect)
        {
            RectTransform rt = NyangrakUIKit.CreateRect(parent, name);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = anchorMin;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Image img = NyangrakUIKit.AddSolidImage(rt, tint, sprite != null ? sprite : NyangrakUIKit.GetWhiteSprite());
            img.type = Image.Type.Simple;
            img.preserveAspect = preserveAspect;
            img.raycastTarget = false;
            return img;
        }

        private static void TextSkew(Text text, float skewX)
        {
            if (text == null) return;
            NyangrakUIKit.ApplySkew(text, skewX);
        }

        // ──────────────────────────────────────────────
        // Runtime updates: skills, boss, combo, wall run
        // ──────────────────────────────────────────────

        private void UpdateSkillVisuals(float dt, bool immediate)
        {
            if (_combat == null) return;

            UpdateCardCooldown(_qCard, _combat.QRemaining, _combat.QCooldown, dt, immediate);
            UpdateCardCooldown(_eCard, _combat.ERemaining, _combat.ECooldown, dt, immediate);
            UpdateCardCooldown(_rCard, _combat.RRemaining, _combat.RCooldown, dt, immediate);

            ApplyCardPop(_qCard, dt, immediate, 0f);
            ApplyCardPop(_eCard, dt, immediate, 0f);
            ApplyCardPop(_rCard, dt, immediate, 0f);

            float fRatio = _combat.MaxFGauge > 0.001f
                ? Mathf.Clamp01(_combat.FGauge / _combat.MaxFGauge)
                : 0f;

            if (fGaugeFill != null)
            {
                fGaugeFill.fillAmount = immediate
                    ? fRatio
                    : Mathf.Lerp(fGaugeFill.fillAmount, fRatio, 1f - Mathf.Exp(-14f * Mathf.Max(dt, 0.0001f)));
            }

            if (fGaugeText != null)
            {
                int pct = Mathf.RoundToInt(fRatio * 100f);
                if (_combat.IsFReady)
                {
                    if (fGaugeText.text != "READY!")
                    {
                        fGaugeText.text = "READY!";
                        fGaugeText.color = NyangrakUIKit.HazardYellow;
                    }
                    _lastFGaugePct = -1;
                }
                else if (pct != _lastFGaugePct)
                {
                    _lastFGaugePct = pct;
                    fGaugeText.text = pct + "%";
                    fGaugeText.color = NyangrakUIKit.MutedInk;
                }
            }
        }

        private void UpdateCardCooldown(SkillCard card, float remaining, float cooldown, float dt, bool immediate)
        {
            if (card == null) return;

            float ratio = cooldown > 0.001f ? Mathf.Clamp01(remaining / cooldown) : 0f;
            bool onCooldown = remaining > 0.01f;

            if (!immediate && card.WasOnCooldown && !onCooldown) card.PopTime = 0f;
            card.WasOnCooldown = onCooldown;

            if (card.CooldownOverlay != null)
            {
                card.CooldownOverlay.fillAmount = ratio;
                card.CooldownOverlay.enabled = onCooldown;
            }

            if (card.TimerText != null)
            {
                card.TimerText.text = onCooldown ? $"{remaining:0.0}s" : string.Empty;
                card.TimerText.enabled = onCooldown;
            }

            if (immediate) card.PopTime = ReadyPopDuration;
        }

        private void ApplyCardPop(SkillCard card, float dt, bool immediate, float glow)
        {
            if (card == null || card.Rect == null) return;

            float baseScale = 1f + glow * 0.05f;

            if (immediate)
            {
                card.PopTime = ReadyPopDuration;
                card.Rect.localScale = Vector3.one * baseScale;
                return;
            }

            if (card.PopTime < ReadyPopDuration)
            {
                card.PopTime = Mathf.Min(ReadyPopDuration, card.PopTime + Mathf.Max(dt, 0.0001f));
                float t = Mathf.Clamp01(card.PopTime / ReadyPopDuration);

                // 1.14 → 1.0 elastic cooldown-ready pop.
                float pop = 1f + 0.14f * Mathf.Exp(-7.5f * t) * Mathf.Cos(t * Mathf.PI * 2.2f);
                card.Rect.localScale = Vector3.one * (baseScale * pop);
            }
            else
            {
                card.Rect.localScale = Vector3.Lerp(
                    card.Rect.localScale, Vector3.one * baseScale, 1f - Mathf.Exp(-14f * Mathf.Max(dt, 0.0001f)));
            }
        }

        private void UpdateKungFuDeck(float dt, bool immediate)
        {
            if (_kungFuCards == null) return;

            bool wallRunning = _player != null && _player.IsWallRunning;
            bool airborne = _player != null && (!_player.IsGrounded || _player.IsWallRunning);
            bool parryActive = _player != null && _player.IsParryActive;

            float step = immediate ? 1f : 1f - Mathf.Exp(-14f * Mathf.Max(dt, 0.0001f));

            for (int i = 0; i < _kungFuCards.Length; i++)
            {
                SkillCard card = _kungFuCards[i];
                if (card == null) continue;

                float remaining = 0f;
                float cooldown = 0f;

                if (_combat != null)
                {
                    switch (i)
                    {
                        case 0:
                            remaining = _combat.HeavyKickRemaining;
                            cooldown = _combat.HeavyKickCooldown;
                            break;
                        case 2:
                            remaining = _combat.ParryRemaining;
                            cooldown = _combat.ParryCooldown;
                            break;
                        case 3:
                            remaining = _combat.HurricaneRemaining;
                            cooldown = _combat.HurricaneCooldown;
                            break;
                    }
                }

                float ratio = cooldown > 0.001f ? Mathf.Clamp01(remaining / cooldown) : 0f;
                bool onCooldown = remaining > 0.01f;

                if (!immediate && card.WasOnCooldown && !onCooldown) card.PopTime = 0f;
                card.WasOnCooldown = onCooldown;

                if (card.CooldownOverlay != null)
                {
                    card.CooldownOverlay.fillAmount = ratio;
                    card.CooldownOverlay.enabled = onCooldown;
                }

                if (card.TimerText != null)
                {
                    card.TimerText.text = onCooldown ? $"{remaining:0.0}s" : string.Empty;
                    card.TimerText.enabled = onCooldown;
                }

                float glow = 0f;
                Color border = card.BaseBorder;
                Color strip = card.Accent;
                Color labelColor = NyangrakUIKit.PaperCream;

                if (i == 1)
                {
                    // Air dive slot: electric cyan while wall-running, gold-tinged when airborne.
                    if (card.Label != null)
                    {
                        string desired = wallRunning ? "벽차기!!" : (airborne ? "공중급강하" : "급강하");
                        if (card.Label.text != desired) card.Label.text = desired;
                    }

                    if (wallRunning)
                    {
                        float pulse = (Mathf.Sin(Time.unscaledTime * 13f) + 1f) * 0.5f;
                        glow = Mathf.Lerp(0.82f, 1f, pulse);
                        border = Color.Lerp(NyangrakUIKit.NeonCyan, NyangrakUIKit.HazardYellow, pulse * 0.55f);
                        strip = Color.Lerp(NyangrakUIKit.NeonCyan, NyangrakUIKit.HazardYellow, pulse * 0.4f);
                        labelColor = NyangrakUIKit.NeonCyan;
                    }
                    else if (airborne)
                    {
                        glow = 1f;
                        border = NyangrakUIKit.NeonCyan;
                        strip = NyangrakUIKit.NeonCyan;
                        labelColor = NyangrakUIKit.NeonCyan;
                    }
                }
                else if (i == 2 && parryActive)
                {
                    // Parry stance: jade/gold heartbeat.
                    float pulse = (Mathf.Sin(Time.unscaledTime * 11f) + 1f) * 0.5f;
                    glow = Mathf.Lerp(0.6f, 1f, pulse);
                    border = Color.Lerp(NyangrakUIKit.JadeMint, NyangrakUIKit.HazardYellow, pulse);
                    strip = Color.Lerp(NyangrakUIKit.JadeMint, NyangrakUIKit.HazardYellow, pulse * 0.75f);
                    labelColor = Color.Lerp(NyangrakUIKit.JadeMint, NyangrakUIKit.HazardYellow, pulse);
                }
                else if (onCooldown)
                {
                    border = Color.Lerp(card.BaseBorder, NyangrakUIKit.AsphaltLight, 0.55f);
                    strip = Color.Lerp(card.Accent, NyangrakUIKit.InkBlack, 0.55f);
                    labelColor = NyangrakUIKit.MutedInk;
                }

                if (card.Border != null)
                {
                    card.Border.color = immediate
                        ? border
                        : Color.Lerp(card.Border.color, border, step);
                }

                if (card.AccentStrip != null)
                {
                    card.AccentStrip.color = immediate
                        ? strip
                        : Color.Lerp(card.AccentStrip.color, strip, step);
                }

                if (card.Label != null)
                {
                    card.Label.color = immediate
                        ? labelColor
                        : Color.Lerp(card.Label.color, labelColor, step);
                }

                ApplyCardPop(card, dt, immediate, glow);
            }
        }

        private void UpdateReadyGlow(float dt)
        {
            // Always run the F-card pop, even before the combat component exists.
            ApplyCardPop(_fCard, dt, false, 0f);

            if (_combat == null) return;

            bool ready = _combat.IsFReady;

            if (ready && !_fWasReady && _fCard != null)
            {
                _fCard.PopTime = 0f;
            }
            _fWasReady = ready;

            if (fReadyGlow != null)
            {
                if (!ready)
                {
                    SetAlpha(fReadyGlow, 0f);
                    fReadyGlow.rectTransform.localScale = _fGlowBaseScale;
                }
                else
                {
                    float pulse = (Mathf.Sin(Time.unscaledTime * readyPulseSpeed) + 1f) * 0.5f;
                    SetAlpha(fReadyGlow, Mathf.Lerp(0.28f, 0.80f, pulse));
                    fReadyGlow.rectTransform.localScale = _fGlowBaseScale * Mathf.Lerp(1f, 1.05f, pulse);
                }
            }

            if (_fCard != null && _fCard.Border != null)
            {
                Color target = ready
                    ? Color.Lerp(NyangrakUIKit.HazardYellow, NyangrakUIKit.StreetOrange,
                        (Mathf.Sin(Time.unscaledTime * readyPulseSpeed) + 1f) * 0.5f)
                    : NyangrakUIKit.InkBlack;
                _fCard.Border.color = Color.Lerp(_fCard.Border.color, target, 1f - Mathf.Exp(-10f * Mathf.Max(dt, 0.0001f)));
            }

            if (fGaugeFill != null)
            {
                fGaugeFill.color = ready
                    ? Color.Lerp(new Color(1f, 0.58f, 0.12f, 0.92f), new Color(1f, 0.90f, 0.35f, 0.95f),
                        (Mathf.Sin(Time.unscaledTime * readyPulseSpeed) + 1f) * 0.5f)
                    : _fGaugeBaseColor;
            }
        }

        private void UpdateBossBar(float dt)
        {
            if (_bossBarTarget == null || !_bossBarTarget.IsVisible) return;
            if (_targetBossHPmax <= 0.001f) return;

            _targetBossHPmax = Mathf.Max(1f, _targetBossHPmax);

            // 사망 시 보간값이 1로 남아 "1 / 500"처럼 보이는 것을 방지한다.
            if (_targetBossHP <= 0f || Mathf.Abs(_displayBossHP - _targetBossHP) < 0.05f)
            {
                _displayBossHP = _targetBossHP;
            }
            else
            {
                _displayBossHP = Mathf.Lerp(
                    _displayBossHP, _targetBossHP,
                    1f - Mathf.Exp(-Mathf.Max(0.01f, bossBarSmoothSpeed) * dt));
            }

            if (_targetBossHP <= 0f) _displayBossHP = 0f;

            float ratio = Mathf.Clamp01(_displayBossHP / _targetBossHPmax);

            if (bossHpFill != null)
            {
                bossHpFill.fillAmount = ratio;
            }

            UpdateTrail(ref _bossHpTrailRatio, ref _bossHpTrailHold, ratio, 0.5f, 4.5f, dt);

            if (_bossHpTrailFill != null)
            {
                _bossHpTrailFill.fillAmount = _bossHpTrailRatio;
            }

            int bossHpInt = Mathf.CeilToInt(Mathf.Max(0f, _displayBossHP));
            int bossHpMaxInt = Mathf.CeilToInt(_targetBossHPmax);
            if (bossHpText != null && (bossHpInt != _lastBossHpInt || bossHpMaxInt != _lastBossHpMaxInt))
            {
                _lastBossHpInt = bossHpInt;
                _lastBossHpMaxInt = bossHpMaxInt;
                bossHpText.text = $"{bossHpInt} / {bossHpMaxInt}";
            }

            // Phase notch pulses once the boss crosses 50%.
            if (_bossPhaseNotch != null)
            {
                float pulse = (Mathf.Sin(Time.unscaledTime * 7f) + 1f) * 0.5f;
                _bossPhaseNotch.color = _bossPhase2
                    ? Color.Lerp(NyangrakUIKit.AlleyCrimson, NyangrakUIKit.HazardYellow, pulse * 0.6f)
                    : new Color(1f, 0.97f, 0.86f, 1f);
            }

            // Fiery PHASE 2 badge pulse.
            if (_bossPhaseBadgeRoot != null && _bossPhase2)
            {
                float pulse2 = (Mathf.Sin(Time.unscaledTime * readyPulseSpeed) + 1f) * 0.5f;
                float s = Mathf.Lerp(1f, 1.06f, pulse2);
                _bossPhaseBadgeRoot.localScale = new Vector3(s, s, 1f);
            }
            else if (_bossPhaseBadgeRoot != null)
            {
                _bossPhaseBadgeRoot.localScale = Vector3.one;
            }
        }

        private void UpdateComboFeedback(float dt, bool immediate)
        {
            if (_comboGroup == null) return;

            int combo = _combat != null ? Mathf.Max(0, _combat.ComboCount) : 0;
            bool counterBuff = _combat != null && _combat.HasCounterBuff;

            if (!immediate && _lastComboCount >= 0 &&
                (combo > _lastComboCount || (counterBuff && !_lastHasCounterBuff)))
            {
                _comboPunchTime = 0f;
            }
            _lastComboCount = combo;
            _lastHasCounterBuff = counterBuff;

            if (_comboCountText != null)
            {
                _comboCountText.text = combo >= 2 ? $"{combo} HIT!" : string.Empty;

                Color countColor;
                if (combo >= 15) countColor = NyangrakUIKit.AlleyCrimson;
                else if (combo >= 10) countColor = new Color(1f, 0.45f, 0.12f, 1f);
                else if (combo >= 5) countColor = NyangrakUIKit.StreetOrange;
                else countColor = NyangrakUIKit.HazardYellow;

                if (combo >= 10)
                {
                    float flicker = (Mathf.Sin(Time.unscaledTime * 9f) + 1f) * 0.5f;
                    countColor = Color.Lerp(countColor, new Color(1f, 0.85f, 0.55f, 1f), flicker * 0.35f);
                }

                _comboCountText.color = countColor;
            }

            if (_comboRankText != null)
            {
                Color rankColor = NyangrakUIKit.HazardYellow;
                Color rankBg = new Color(1f, 0.43f, 0.10f, 0.22f);

                if (counterBuff)
                {
                    _comboRankText.text = $"⚡ 카운터 강타 {NyangrakGameplayRules.CounterCriticalMultiplier:0.#}배!";
                    float pulse = (Mathf.Sin(Time.unscaledTime * 8f) + 1f) * 0.5f;
                    rankColor = Color.Lerp(NyangrakUIKit.HazardYellow, NyangrakUIKit.PaperCream, pulse);
                    rankBg = new Color(1f, 0.83f, 0.17f, Mathf.Lerp(0.22f, 0.42f, pulse));
                }
                else if (combo >= 15)
                {
                    int bonusPct = NyangrakGameplayRules.GetComboBonusPercent(combo);
                    _comboRankText.text = $"전설의 냥락!! +{bonusPct}%";
                    rankColor = new Color(1f, 0.45f, 0.32f, 1f);
                    rankBg = new Color(0.98f, 0.19f, 0.30f, 0.30f);
                }
                else if (combo >= 10)
                {
                    int bonusPct = NyangrakGameplayRules.GetComboBonusPercent(combo);
                    _comboRankText.text = $"골목 주먹왕! +{bonusPct}%";
                    rankColor = new Color(1f, 0.66f, 0.28f, 1f);
                    rankBg = new Color(1f, 0.43f, 0.10f, 0.28f);
                }
                else if (combo >= 5)
                {
                    int bonusPct = NyangrakGameplayRules.GetComboBonusPercent(combo);
                    _comboRankText.text = $"거친 고양이! +{bonusPct}%";
                    rankColor = NyangrakUIKit.StreetOrange;
                    rankBg = new Color(1f, 0.43f, 0.10f, 0.22f);
                }
                else if (combo >= 2)
                {
                    _comboRankText.text = "냥냥 콤보!";
                    rankColor = NyangrakUIKit.HazardYellow;
                    rankBg = new Color(1f, 0.83f, 0.17f, 0.16f);
                }
                else
                {
                    _comboRankText.text = string.Empty;
                }

                _comboRankText.color = rankColor;
                if (_comboRankBg != null)
                {
                    _comboRankBg.color = immediate
                        ? rankBg
                        : Color.Lerp(_comboRankBg.color, rankBg, 1f - Mathf.Exp(-10f * Mathf.Max(dt, 0.0001f)));
                }
            }

            if (_comboTimerFill != null)
            {
                float ratio = _combat != null ? Mathf.Clamp01(_combat.ComboTimerNormalized) : 0f;
                _comboTimerFill.fillAmount = ratio;
                _comboTimerFill.color = Color.Lerp(
                    NyangrakUIKit.AlleyCrimson,
                    NyangrakUIKit.HazardYellow,
                    ratio);
            }

            bool show = combo >= 2 || counterBuff;
            float targetAlpha = show ? 1f : 0f;
            _comboGroup.alpha = immediate
                ? targetAlpha
                : Mathf.MoveTowards(_comboGroup.alpha, targetAlpha, dt * 6f);

            if (_comboCountText != null)
            {
                if (immediate)
                {
                    _comboPunchTime = ComboPunchDuration;
                    _comboCountText.rectTransform.localScale = Vector3.one;
                }
                else if (_comboPunchTime < ComboPunchDuration)
                {
                    _comboPunchTime += dt;
                    float t = Mathf.Clamp01(_comboPunchTime / ComboPunchDuration);

                    // 1.34 → 1.0 elastic punch.
                    float scale = 1f + 0.34f * Mathf.Exp(-6f * t) * Mathf.Cos(t * Mathf.PI * 2.2f);
                    _comboCountText.rectTransform.localScale = new Vector3(scale, scale, 1f);
                }
                else
                {
                    _comboCountText.rectTransform.localScale = Vector3.one;
                }
            }
        }

        private void UpdateWallRunIndicator(float dt)
        {
            if (_wallRunGroup == null) return;

            bool active = _player != null && _player.IsWallRunning;
            _wallRunAlpha = Mathf.MoveTowards(_wallRunAlpha, active ? 1f : 0f, dt * 7f);
            _wallRunGroup.alpha = _wallRunAlpha;

            if (_wallRunFill == null) return;

            float ratio = _player != null ? Mathf.Clamp01(_player.WallRunStaminaRatio) : 0f;
            float step = 1f - Mathf.Exp(-12f * Mathf.Max(dt, 0.0001f));
            _wallRunFill.fillAmount = Mathf.Lerp(_wallRunFill.fillAmount, ratio, step);

            // Cyan at full grip, gold as the wall run runs out.
            _wallRunFill.color = Color.Lerp(
                NyangrakUIKit.HazardYellow, NyangrakUIKit.NeonCyan, ratio);
        }

        private void UpdateInteractBob(float dt)
        {
            if (_interactRootRect == null) return;

            bool visible = _interactTarget != null && _interactTarget.IsVisible;
            float targetY = visible ? Mathf.Sin(Time.unscaledTime * 3.4f) * 3f : 0f;
            Vector2 current = _interactRootRect.anchoredPosition;
            current.y = Mathf.Lerp(current.y, _interactBasePos.y + targetY, 1f - Mathf.Exp(-8f * Mathf.Max(dt, 0.0001f)));
            _interactRootRect.anchoredPosition = current;
        }

        private void UpdateHudVisibility()
        {
            if (_gm == null) return;

            GameState state = _gm.CurrentState;
            bool visible = state == GameState.Playing || state == GameState.Shop || state == GameState.BossIntro;
            if (_hudTarget != null && _hudTarget.IsVisible != visible) _hudTarget.Set(visible);
        }

        // ──────────────────────────────────────────────
        // Screen flash feedback (damage / dodge / parry / wall jump)
        // ──────────────────────────────────────────────

        private void SyncPlayerEvents()
        {
            if (_playerEventsSubscribed && _playerEventsTarget != _player)
            {
                UnsubscribePlayerEvents();
            }

            if (!_playerEventsSubscribed && _player != null)
            {
                SubscribePlayerEvents();
            }
        }

        private void SubscribePlayerEvents()
        {
            if (_playerEventsSubscribed || _player == null) return;

            _player.OnPlayerDamaged += HandlePlayerDamaged;
            _player.OnPerfectDodge += HandlePerfectDodge;
            _player.OnParrySuccess += HandleParrySuccess;
            _player.OnWallJump += HandleWallJump;
            _playerEventsTarget = _player;
            _playerEventsSubscribed = true;
        }

        private void UnsubscribePlayerEvents()
        {
            if (!_playerEventsSubscribed) return;

            if (_playerEventsTarget != null)
            {
                _playerEventsTarget.OnPlayerDamaged -= HandlePlayerDamaged;
                _playerEventsTarget.OnPerfectDodge -= HandlePerfectDodge;
                _playerEventsTarget.OnParrySuccess -= HandleParrySuccess;
                _playerEventsTarget.OnWallJump -= HandleWallJump;
            }

            _playerEventsTarget = null;
            _playerEventsSubscribed = false;
        }

        private void HandlePlayerDamaged()
        {
            // Portrait recoil + crimson tint flash on the hero plate.
            _heroPortraitShakeTime = 0f;
            _heroPortraitTintTime = 0f;
            _hpTrailHold = 0f;
            TriggerScreenFlash(new Color(0.95f, 0.12f, 0.1f, 0.30f), 0.32f);
        }

        private void HandlePerfectDodge()
        {
            TriggerScreenFlash(new Color(1f, 0.88f, 0.25f, 0.28f), 0.38f);
        }

        private void HandleParrySuccess()
        {
            TriggerScreenFlash(new Color(0.28f, 0.98f, 0.80f, 0.32f), 0.40f);
        }

        private void HandleWallJump()
        {
            TriggerScreenFlash(new Color(0.35f, 0.92f, 1f, 0.14f), 0.18f);
        }

        private void TriggerScreenFlash(Color color, float duration)
        {
            if (_screenFlash == null || !isActiveAndEnabled) return;

            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
                _flashRoutine = null;
            }

            _flashRoutine = StartCoroutine(ScreenFlashRoutine(color, Mathf.Max(0.05f, duration)));
        }

        private IEnumerator ScreenFlashRoutine(Color color, float duration)
        {
            _screenFlash.color = color;
            _screenFlash.enabled = true;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float alpha = Mathf.SmoothStep(0f, 1f, 1f - t);

                Color c = color;
                c.a = color.a * alpha;
                _screenFlash.color = c;
                yield return null;
            }

            Color cleared = color;
            cleared.a = 0f;
            _screenFlash.color = cleared;
            _flashRoutine = null;
        }

        // ──────────────────────────────────────────────
        // GameManager event handlers
        // ──────────────────────────────────────────────

        private void HandleStateChanged(GameState state)
        {
            UpdateHudVisibility();

            bool showBossBar = (state == GameState.Playing || state == GameState.BossIntro)
                && _gm != null && _gm.IsBossFightActive;
            if (state == GameState.Victory || state == GameState.GameOver || state == GameState.Title)
            {
                showBossBar = false;
            }
            SetBossBarVisible(showBossBar, false);

            if (state != GameState.Playing && state != GameState.BossIntro)
            {
                if (_bannerRoutine != null)
                {
                    StopCoroutine(_bannerRoutine);
                    _bannerRoutine = null;
                }
                _bannerTarget.Set(false);
            }

            if (state != GameState.Playing)
            {
                SetInteractPrompt(false, string.Empty);
            }
        }

        private void HandleResourcesChanged()
        {
            UpdateResources();
        }

        private void UpdateResources()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            int caps = _gm.BottleCaps;
            if (_lastCaps >= 0 && caps > _lastCaps)
            {
                _capsPopTime = 0f;
            }

            if (caps != _lastCaps)
            {
                _lastCaps = caps;
                if (bottleCapText != null)
                {
                    bottleCapText.text = $"병뚜껑 {caps}";
                }
            }

            int tuna = _gm.TunaCans;
            if (tuna != _lastTuna)
            {
                _lastTuna = tuna;
                if (tunaCanText != null)
                {
                    tunaCanText.text = $"참치 x{tuna}";
                    tunaCanText.color = tuna > 0
                        ? NyangrakUIKit.PaperCream
                        : NyangrakUIKit.MutedInk;
                }
            }

            if (_tunaCard != null && _tunaCard.Icon != null)
            {
                _tunaCard.Icon.color = tuna > 0
                    ? NyangrakUIKit.JadeMint
                    : new Color(0.55f, 0.60f, 0.66f, 0.55f);
            }
        }

        private void HandleBannerMessage(string message, float duration)
        {
            if (_bannerTarget == null) return;
            if (_bannerRoutine != null)
            {
                StopCoroutine(_bannerRoutine);
                _bannerRoutine = null;
            }

            if (string.IsNullOrEmpty(message))
            {
                _bannerTarget.Set(false);
                return;
            }

            if (bannerText != null) bannerText.text = message;
            _bannerTarget.Set(true);
            _bannerRoutine = StartCoroutine(BannerRoutine(Mathf.Max(0.5f, duration)));
        }

        private IEnumerator BannerRoutine(float duration)
        {
            yield return new WaitForSecondsRealtime(duration);
            _bannerTarget.Set(false);
            _bannerRoutine = null;
        }

        private void HandleInteractPromptChanged(bool visible, string text)
        {
            SetInteractPrompt(visible, text);
        }

        private void SetInteractPrompt(bool visible, string text)
        {
            if (_interactTarget != null) _interactTarget.Set(visible);

            if (interactPromptText != null)
            {
                interactPromptText.text = visible ? text : string.Empty;
            }
        }

        private void HandleBossHealthChanged(string bossName, float currentHp, float maxHp, bool isPhase2)
        {
            if (_bossBarTarget == null) return;

            _targetBossHPmax = Mathf.Max(1f, maxHp);

            // 보스가 바뀌었거나 페이즈가 넘어가 최대 HP가 달라진 경우엔 즉시 반영한다.
            bool maxChanged = !Mathf.Approximately(_displayBossHPmax, _targetBossHPmax);
            _targetBossHP = currentHp;
            _displayBossHPmax = _targetBossHPmax;
            if (maxChanged || !_bossBarTarget.IsVisible)
            {
                _displayBossHP = currentHp;
                _bossHpTrailRatio = Mathf.Clamp01(currentHp / _targetBossHPmax);
                _bossHpTrailHold = 0f;
            }

            if (bossNameText != null)
            {
                // 중간보스('행동대장 까미')든 최종보스('골목대장 뚱호')든 전달된 이름을 그대로 쓴다.
                bossNameText.text = string.IsNullOrEmpty(bossName) ? "BOSS" : bossName;
            }

            UpdateBossPortrait();

            ApplyBossPhase(isPhase2);

            if (bossHpFill != null)
            {
                bossHpFill.fillAmount = Mathf.Clamp01(_displayBossHP / _displayBossHPmax);
                bossHpFill.color = NyangrakUIKit.AlleyCrimson;
            }

            if (bossHpText != null)
            {
                _lastBossHpInt = Mathf.CeilToInt(Mathf.Max(0f, _displayBossHP));
                _lastBossHpMaxInt = Mathf.CeilToInt(_displayBossHPmax);
                bossHpText.text = $"{_lastBossHpInt} / {_lastBossHpMaxInt}";
            }

            if (bossBarRoot != null && !_bossBarTarget.IsVisible)
            {
                _bossBarTarget.Set(true);
            }
        }

        /// <summary>
        /// 활성 보스가 바뀔 때 보스 초상화를 갱신한다.
        /// BossAI.portraitResourceName을 우선 로드하며, 비어 있거나 에셋이 없으면 해골 아이콘으로 대체한다.
        /// </summary>
        private void UpdateBossPortrait()
        {
            if (_bossPortraitImage == null) return;

            BossAI boss = _gm != null ? _gm.ActiveBoss : null;
            string portraitKey = boss != null
                ? boss.portraitResourceName
                : NyangrakResourcePaths.PortraitBossDtungho;
            if (boss != null && boss.isFinalBoss && string.IsNullOrEmpty(portraitKey))
            {
                portraitKey = NyangrakResourcePaths.PortraitBossDtungho;
            }

            if (_activeBossPortraitKey == portraitKey) return;
            _activeBossPortraitKey = portraitKey;

            Sprite sprite = !string.IsNullOrEmpty(portraitKey)
                ? NyangrakUIKit.LoadPortrait(portraitKey)
                : null;
            if (sprite == null)
            {
                // 전용 초상화가 없는 보스: 해골 아이콘으로 깔끔하게 대체한다.
                sprite = NyangrakUIKit.LoadIcon("icon_skull");
            }
            if (sprite != null) _bossPortraitImage.sprite = sprite;
        }

        private void ApplyBossPhase(bool isPhase2)
        {
            if (bossPhaseText != null)
            {
                bossPhaseText.text = isPhase2 ? "⚠ 츄르 폭주! PHASE 2" : "PHASE 1";
                bossPhaseText.color = isPhase2 ? NyangrakUIKit.PaperCream : NyangrakUIKit.InkBlack;
            }

            if (_bossPhaseBadgeFill != null)
            {
                _bossPhaseBadgeFill.color = isPhase2 ? NyangrakUIKit.AlleyCrimson : NyangrakUIKit.HazardYellow;
            }

            if (_bossHazardStripe != null)
            {
                _bossHazardStripe.sprite = NyangrakUIKit.GetHazardStripeSprite(isPhase2);
            }

            _bossPhase2 = isPhase2;

            if (_bossPortraitRoot != null)
            {
                _bossPortraitRoot.localRotation = Quaternion.Euler(0f, 0f, isPhase2 ? 4.5f : 2f);
            }
        }

        private void HandleBossBarVisibilityChanged(bool visible)
        {
            SetBossBarVisible(visible, true);
        }

        private void SetBossBarVisible(bool visible, bool resetFill)
        {
            if (_bossBarTarget != null) _bossBarTarget.Set(visible);

            if (resetFill && bossHpFill != null)
            {
                bossHpFill.fillAmount = 1f;
                _bossHpTrailRatio = 1f;
            }
        }

        private static void SetAlpha(Graphic graphic, float alpha)
        {
            if (graphic == null) return;
            Color c = graphic.color;
            c.a = alpha;
            graphic.color = c;
        }
    }
}
