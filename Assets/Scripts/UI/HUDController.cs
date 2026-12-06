using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// 인게임 HUD.
    /// 좌측 상단: HP / 스태미나 / 병뚜껑
    /// 우측 하단: Q·E·R 쿨타임, F 게이지, 참치캔
    /// 상단 중앙: 보스 HP 바 / 알림 배너, 하단 중앙: 상호작용 안내
    /// </summary>
    public class HUDController : MonoBehaviour
    {
        [Header("Root")]
        public GameObject hudRoot;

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

        // 표시용 보간 값
        private float _displayHP;
        private float _displayHPmax = 100f;
        private float _displayStamina;
        private float _displayStaminaMax = 100f;
        private float _displayBossHP;
        private float _displayBossHPmax = 1f;
        private float _targetBossHP;
        private float _targetBossHPmax = 1f;

        private Coroutine _bannerRoutine;
        private Color _hpBaseColor = new Color(0.9f, 0.22f, 0.22f, 1f);
        private Color _fGaugeBaseColor = new Color(1f, 0.65f, 0.15f, 1f);
        private Vector3 _fGlowBaseScale = Vector3.one;

        private bool _subscribed;
        private ToggleTarget _hudTarget;
        private ToggleTarget _bossBarTarget;
        private ToggleTarget _bannerTarget;
        private ToggleTarget _interactTarget;

        // ── 전투 피드백 (런타임 자동 생성) ──
        private CanvasGroup _comboGroup;
        private Text _comboCountText;
        private Text _comboRankText;
        private RectTransform _comboRankRect;
        private Image _comboTimerFill;

        private Image _screenFlash;
        private Coroutine _flashRoutine;

        private bool _combatFeedbackBuilt;
        private int _lastComboCount = -1;
        private bool _lastHasCounterBuff;
        private float _comboPunchTime = 1f;

        private bool _playerEventsSubscribed;
        private PlayerController _playerEventsTarget;

        private static Sprite _runtimeWhiteSprite;

        private const float ComboPunchDuration = 0.26f;
        private const int KungFuSlotCount = 4;

        // ── 냥권 쿵푸 무술 스킬 바 (좌하단, 런타임 자동 생성) ──
        private KungFuSkillSlot[] _kungFuSlots;

        private sealed class KungFuSkillSlot
        {
            public RectTransform Rect;
            public Image Background;
            public Image AccentStrip;
            public Image CooldownOverlay;
            public Text KeyText;
            public Text NameText;
            public Text TimerText;
            public Color Accent;
            public Color BaseBackground;
            public float Glow;
        }

        private void Awake()
        {
            ApplyFonts();
            ConfigureFillImages();
            CacheTargets();
            EnsureCombatFeedbackUI();
        }

        /// <summary>
        /// 대상 오브젝트가 이 컴포넌트를 포함하면 SetActive(false) 시 스크립트가 함께 꺼져
        /// 다시 켤 수 없게 된다. 그런 배치에서는 CanvasGroup으로 숨긴다.
        /// </summary>
        private void CacheTargets()
        {
            _hudTarget = new ToggleTarget(hudRoot, transform);
            _bossBarTarget = new ToggleTarget(bossBarRoot, transform);
            _bannerTarget = new ToggleTarget(bannerRoot, transform);
            _interactTarget = new ToggleTarget(interactPromptRoot, transform);
        }

        private sealed class ToggleTarget
        {
            private readonly GameObject _go;
            private readonly CanvasGroup _group;

            public ToggleTarget(GameObject go, Transform self)
            {
                _go = go;
                if (go == null) return;

                bool containsSelf = go.transform == self || self.IsChildOf(go.transform);
                if (!containsSelf) return;

                _group = go.GetComponent<CanvasGroup>();
                if (_group == null) _group = go.AddComponent<CanvasGroup>();
                _group.alpha = go.activeSelf ? 1f : 0f;
            }

            public bool IsVisible
            {
                get
                {
                    if (_go == null) return false;
                    if (_group != null)
                    {
                        return _group.alpha > 0.5f;
                    }
                    return _go.activeSelf;
                }
            }

            public void Set(bool visible)
            {
                if (_go == null) return;

                if (_group != null)
                {
                    // CanvasGroup 모드에서는 오브젝트를 항상 켜 두어야 이 스크립트가 살아 있다.
                    if (!_go.activeSelf) _go.SetActive(true);
                    _group.alpha = visible ? 1f : 0f;
                    _group.interactable = visible;
                    _group.blocksRaycasts = visible;
                }
                else if (_go.activeSelf != visible)
                {
                    _go.SetActive(visible);
                }
            }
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
        }

        private void Start()
        {
            // GameManager가 늦게 생성되는 경우를 대비해 한 번 더 시도한다.
            if (_gm == null) Subscribe();
            EnsureCombatFeedbackUI();
            RefreshAllImmediate();
            _bossBarTarget.Set(false);
            _interactTarget.Set(false);
            _bannerTarget.Set(false);
        }

        private void OnDestroy()
        {
            Unsubscribe();
            UnsubscribePlayerEvents();
        }

        // ──────────────────────────────────────────────
        // 초기화 / 이벤트
        // ──────────────────────────────────────────────

        private void Subscribe()
        {
            if (_subscribed) return;

            _gm = GameManager.Instance;
            if (_gm == null) return;

            _gm.OnStateChanged += HandleStateChanged;
            _gm.OnResourcesChanged += HandleResourcesChanged;
            _gm.OnBannerMessage += HandleBannerMessage;
            _gm.OnInteractPromptChanged += HandleInteractPromptChanged;
            _gm.OnBossHealthChanged += HandleBossHealthChanged;
            _gm.OnBossBarVisibilityChanged += HandleBossBarVisibilityChanged;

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
                _fGaugeBaseColor = fGaugeFill != null ? fGaugeFill.color : _fGaugeBaseColor;
                // GameObject를 끄면 같은 오브젝트에 붙은 이 스크립트까지 멈출 수 있으므로
                // 알파 0으로만 숨긴다.
                SetAlpha(fReadyGlow, 0f);
            }
        }

        private static void SetupFill(Image image)
        {
            if (image == null) return;

            // 디자이너가 이미 Filled(예: Radial)로 세팅했다면 그 설정을 존중하고,
            // Simple 상태일 때만 기본 가로 채움으로 바꾼다.
            if (image.type != Image.Type.Filled)
            {
                image.type = Image.Type.Filled;
                image.fillMethod = Image.FillMethod.Horizontal;
                image.fillOrigin = (int)Image.OriginHorizontal.Left;
            }

            if (image.fillAmount <= 0f) image.fillAmount = 1f;
        }

        private void RefreshAllImmediate()
        {
            if (_gm == null) _gm = GameManager.Instance;
            _player = _gm != null ? _gm.player : null;
            _combat = _gm != null ? _gm.playerCombat : null;

            EnsureCombatFeedbackUI();
            SyncPlayerEvents();

            if (_player != null)
            {
                _displayHPmax = Mathf.Max(1f, _player.MaxHP);
                _displayStaminaMax = Mathf.Max(1f, _player.MaxStamina);
                _displayHP = _player.CurrentHP;
                _displayStamina = _player.CurrentStamina;
            }

            UpdateResources();
            UpdateSkillVisuals(0f, true);
            UpdateComboFeedback(0f, true);
            UpdateKungFuSkillBar(0f, true);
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

            float dt = Time.unscaledDeltaTime;

            UpdateVitals(dt);
            UpdateSkillVisuals(dt, false);
            UpdateKungFuSkillBar(dt, false);
            UpdateReadyGlow(dt);
            UpdateBossBar(dt);
            UpdateComboFeedback(dt, false);
            UpdateHudVisibility();
        }

        private void UpdateVitals(float dt)
        {
            if (_player == null) return;

            _displayHPmax = Mathf.Max(1f, _player.MaxHP);
            _displayStaminaMax = Mathf.Max(1f, _player.MaxStamina);

            _displayHP = Mathf.Lerp(_displayHP, _player.CurrentHP, 1f - Mathf.Exp(-barSmoothSpeed * dt));
            _displayStamina = Mathf.Lerp(_displayStamina, _player.CurrentStamina, 1f - Mathf.Exp(-barSmoothSpeed * dt));

            float hpRatio = Mathf.Clamp01(_displayHP / _displayHPmax);
            float staminaRatio = Mathf.Clamp01(_displayStamina / _displayStaminaMax);

            if (hpFill != null)
            {
                hpFill.fillAmount = hpRatio;
                hpFill.color = Color.Lerp(new Color(0.85f, 0.15f, 0.15f), _hpBaseColor, hpRatio);
            }

            if (staminaFill != null)
            {
                staminaFill.fillAmount = staminaRatio;
            }

            if (hpText != null)
            {
                hpText.text = $"HP {Mathf.CeilToInt(Mathf.Max(0f, _displayHP))} / {Mathf.CeilToInt(_displayHPmax)}";
            }

            if (staminaText != null)
            {
                staminaText.text = $"스태미나 {Mathf.CeilToInt(Mathf.Max(0f, _displayStamina))} / {Mathf.CeilToInt(_displayStaminaMax)}";
            }
        }

        private void UpdateSkillVisuals(float dt, bool immediate)
        {
            if (_combat == null) return;

            UpdateCooldown(qCooldownOverlay, qCooldownText, _combat.QRemaining, _combat.QCooldown);
            UpdateCooldown(eCooldownOverlay, eCooldownText, _combat.ERemaining, _combat.ECooldown);
            UpdateCooldown(rCooldownOverlay, rCooldownText, _combat.RRemaining, _combat.RCooldown);

            float fRatio = _combat.MaxFGauge > 0.001f
                ? Mathf.Clamp01(_combat.FGauge / _combat.MaxFGauge)
                : 0f;

            if (fGaugeFill != null)
            {
                fGaugeFill.fillAmount = immediate ? fRatio : Mathf.Lerp(fGaugeFill.fillAmount, fRatio, 1f - Mathf.Exp(-14f * Mathf.Max(dt, 0.0001f)));
            }

            if (fGaugeText != null)
            {
                fGaugeText.text = _combat.IsFReady
                    ? "F 냥떼 습격 준비 완료!"
                    : $"F 냥떼 {Mathf.RoundToInt(fRatio * 100f)}%";
            }
        }

        private void UpdateCooldown(Image overlay, Text label, float remaining, float cooldown)
        {
            float ratio = cooldown > 0.001f ? Mathf.Clamp01(remaining / cooldown) : 0f;
            bool onCooldown = remaining > 0.01f;

            if (overlay != null)
            {
                overlay.fillAmount = ratio;
                overlay.enabled = onCooldown;
            }

            if (label != null)
            {
                label.text = onCooldown ? $"{remaining:0.0}s" : string.Empty;
                label.enabled = onCooldown;
            }
        }

        private void UpdateReadyGlow(float dt)
        {
            if (_combat == null || fReadyGlow == null) return;

            bool ready = _combat.IsFReady;
            if (!ready)
            {
                SetAlpha(fReadyGlow, 0f);
                fReadyGlow.rectTransform.localScale = _fGlowBaseScale;
                if (fGaugeFill != null) fGaugeFill.color = _fGaugeBaseColor;
                return;
            }

            float pulse = (Mathf.Sin(Time.unscaledTime * readyPulseSpeed) + 1f) * 0.5f;
            float alpha = Mathf.Lerp(0.25f, 0.85f, pulse);

            SetAlpha(fReadyGlow, alpha);
            fReadyGlow.rectTransform.localScale = _fGlowBaseScale * Mathf.Lerp(1f, 1.08f, pulse);
            if (fGaugeFill != null)
            {
                fGaugeFill.color = Color.Lerp(_fGaugeBaseColor, new Color(1f, 0.95f, 0.55f, 1f), pulse);
            }
        }

        private void UpdateBossBar(float dt)
        {
            if (_bossBarTarget == null || !_bossBarTarget.IsVisible) return;
            if (_targetBossHPmax <= 0.001f) return;

            _targetBossHPmax = Mathf.Max(1f, _targetBossHPmax);

            _displayBossHP = Mathf.Lerp(_displayBossHP, _targetBossHP, 1f - Mathf.Exp(-bossBarSmoothSpeed * dt));

            if (bossHpFill != null)
            {
                bossHpFill.fillAmount = Mathf.Clamp01(_displayBossHP / _targetBossHPmax);
            }

            if (bossHpText != null)
            {
                bossHpText.text = $"{Mathf.CeilToInt(Mathf.Max(0f, _displayBossHP))} / {Mathf.CeilToInt(_targetBossHPmax)}";
            }
        }

        private void UpdateHudVisibility()
        {
            if (_gm == null) return;

            GameState state = _gm.CurrentState;
            bool visible = state == GameState.Playing || state == GameState.Shop || state == GameState.BossIntro;
            _hudTarget.Set(visible);
        }

        // ──────────────────────────────────────────────
        // 전투 피드백 UI — 런타임 자동 생성 (씬 리빌드 불필요)
        // ──────────────────────────────────────────────

        /// <summary>
        /// hudRoot 아래에 콤보 카운터 패널을, Canvas 아래에 피격/저스트회피 플래시를
        /// 자동 생성한다. 이미 존재하면 찾아서 재사용하므로 중복 생성되지 않는다.
        /// </summary>
        private void EnsureCombatFeedbackUI()
        {
            if (_combatFeedbackBuilt) return;
            if (hudRoot == null) return;

            Transform hudTransform = hudRoot.transform;
            if (!(hudTransform is RectTransform))
            {
                // UI 루트가 RectTransform이 아니면 앵커 기반 배치가 불가능하다.
                return;
            }

            BuildComboPanel(hudTransform);
            BuildScreenFlash(hudTransform);
            BuildKungFuSkillBar(hudTransform);

            _combatFeedbackBuilt = true;
        }

        private void BuildComboPanel(Transform hudTransform)
        {
            RectTransform panelRect = FindOrCreateUI(hudTransform, "ComboPanel");
            if (panelRect == null) return;

            Sprite white = GetRuntimeWhiteSprite();

            panelRect.anchorMin = new Vector2(1f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(1f, 1f);
            panelRect.anchoredPosition = new Vector2(-32f, -28f);
            panelRect.sizeDelta = new Vector2(300f, 128f);

            Image background = panelRect.GetComponent<Image>();
            if (background == null) background = panelRect.gameObject.AddComponent<Image>();
            background.sprite = white;
            background.type = Image.Type.Simple;
            background.color = new Color(0.04f, 0.04f, 0.07f, 0.62f);
            background.raycastTarget = false;

            _comboGroup = panelRect.GetComponent<CanvasGroup>();
            if (_comboGroup == null) _comboGroup = panelRect.gameObject.AddComponent<CanvasGroup>();
            _comboGroup.interactable = false;
            _comboGroup.blocksRaycasts = false;
            _comboGroup.alpha = 0f;

            // 큰 콤보 숫자
            RectTransform countRect = FindOrCreateUI(panelRect, "ComboCountText");
            if (countRect != null)
            {
                countRect.anchorMin = new Vector2(0f, 0.36f);
                countRect.anchorMax = new Vector2(1f, 1f);
                countRect.offsetMin = new Vector2(12f, 0f);
                countRect.offsetMax = new Vector2(-12f, -6f);

                _comboCountText = PrepareText(countRect, 44, FontStyle.Bold, new Color(1f, 0.92f, 0.4f), TextAnchor.MiddleCenter);
                if (_comboCountText != null && _comboCountText.GetComponent<Outline>() == null)
                {
                    Outline outline = _comboCountText.gameObject.AddComponent<Outline>();
                    outline.effectColor = new Color(0f, 0f, 0f, 0.65f);
                    outline.effectDistance = new Vector2(2f, -2f);
                }
            }

            // 랭크 / 카운터 버프 안내
            RectTransform rankRect = FindOrCreateUI(panelRect, "ComboRankText");
            if (rankRect != null)
            {
                _comboRankRect = rankRect;
                rankRect.anchorMin = new Vector2(0f, 0.16f);
                rankRect.anchorMax = new Vector2(1f, 0.36f);
                rankRect.offsetMin = new Vector2(10f, 0f);
                rankRect.offsetMax = new Vector2(-10f, 0f);

                _comboRankText = PrepareText(rankRect, 20, FontStyle.Bold, new Color(1f, 0.9f, 0.55f), TextAnchor.MiddleCenter);
                if (_comboRankText != null)
                {
                    // 긴 문구가 300px 카드 밖으로 넘치지 않도록 자동 축소를 허용한다.
                    _comboRankText.horizontalOverflow = HorizontalWrapMode.Wrap;
                    _comboRankText.verticalOverflow = VerticalWrapMode.Truncate;
                    _comboRankText.resizeTextForBestFit = true;
                    _comboRankText.resizeTextMinSize = 12;
                    _comboRankText.resizeTextMaxSize = 20;
                }
            }

            // 잔여 시간 바 (트랙 + 필)
            RectTransform trackRect = FindOrCreateUI(panelRect, "ComboTimerTrack");
            if (trackRect != null)
            {
                trackRect.anchorMin = new Vector2(0.5f, 0f);
                trackRect.anchorMax = new Vector2(0.5f, 0f);
                trackRect.pivot = new Vector2(0.5f, 0f);
                trackRect.anchoredPosition = new Vector2(0f, 12f);
                trackRect.sizeDelta = new Vector2(272f, 8f);

                Image track = trackRect.GetComponent<Image>();
                if (track == null) track = trackRect.gameObject.AddComponent<Image>();
                track.sprite = white;
                track.type = Image.Type.Simple;
                track.color = new Color(1f, 1f, 1f, 0.12f);
                track.raycastTarget = false;

                RectTransform fillRect = FindOrCreateUI(trackRect, "ComboTimerFill");
                if (fillRect != null)
                {
                    fillRect.anchorMin = Vector2.zero;
                    fillRect.anchorMax = Vector2.one;
                    fillRect.pivot = new Vector2(0f, 0.5f);
                    fillRect.offsetMin = Vector2.zero;
                    fillRect.offsetMax = Vector2.zero;

                    _comboTimerFill = fillRect.GetComponent<Image>();
                    if (_comboTimerFill == null) _comboTimerFill = fillRect.gameObject.AddComponent<Image>();
                    _comboTimerFill.sprite = white;
                    _comboTimerFill.type = Image.Type.Filled;
                    _comboTimerFill.fillMethod = Image.FillMethod.Horizontal;
                    _comboTimerFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                    _comboTimerFill.fillAmount = 0f;
                    _comboTimerFill.color = new Color(1f, 0.72f, 0.22f, 0.9f);
                    _comboTimerFill.raycastTarget = false;
                }
            }
        }

        // ──────────────────────────────────────────────
        // 냥권 쿵푸 무술 스킬 바 (좌하단, 런타임 자동 생성)
        // ──────────────────────────────────────────────

        private static readonly Color KungFuPanelColor = new Color(0.06f, 0.08f, 0.11f, 0.78f);
        private static readonly Color KungFuHeaderColor = new Color(1f, 0.88f, 0.42f);
        private static readonly Color KungFuGroundedHighlight = new Color(1f, 0.82f, 0.25f, 0.98f);

        private void BuildKungFuSkillBar(Transform hudTransform)
        {
            if (hudTransform == null) return;

            RectTransform barRect = FindOrCreateUI(hudTransform, "KungFuSkillBar");
            if (barRect == null) return;

            Sprite white = GetRuntimeWhiteSprite();
            Font font = FontHelper.GetKoreanFont();

            barRect.anchorMin = new Vector2(0f, 0f);
            barRect.anchorMax = new Vector2(0f, 0f);
            barRect.pivot = new Vector2(0f, 0f);
            barRect.anchoredPosition = new Vector2(28f, 24f);
            barRect.sizeDelta = new Vector2(456f, 114f);
            barRect.localScale = Vector3.one;

            Image panel = barRect.GetComponent<Image>();
            if (panel == null) panel = barRect.gameObject.AddComponent<Image>();
            panel.sprite = white;
            panel.type = Image.Type.Simple;
            panel.color = KungFuPanelColor;
            panel.raycastTarget = false;

            // 헤더 스트립
            RectTransform headerRect = FindOrCreateUI(barRect, "KungFuHeader");
            if (headerRect != null)
            {
                headerRect.anchorMin = new Vector2(0f, 1f);
                headerRect.anchorMax = new Vector2(1f, 1f);
                headerRect.pivot = new Vector2(0.5f, 1f);
                headerRect.anchoredPosition = Vector2.zero;
                headerRect.sizeDelta = new Vector2(0f, 22f);

                Image headerBg = headerRect.GetComponent<Image>();
                if (headerBg == null) headerBg = headerRect.gameObject.AddComponent<Image>();
                headerBg.sprite = white;
                headerBg.type = Image.Type.Simple;
                headerBg.color = new Color(0.12f, 0.10f, 0.06f, 0.9f);
                headerBg.raycastTarget = false;

                Text headerText = PrepareText(FindOrCreateUI(headerRect, "HeaderLabel"), 13, FontStyle.Bold, KungFuHeaderColor, TextAnchor.MiddleLeft);
                if (headerText != null)
                {
                    RectTransform textRect = headerText.rectTransform;
                    textRect.anchorMin = Vector2.zero;
                    textRect.anchorMax = Vector2.one;
                    textRect.offsetMin = new Vector2(10f, 0f);
                    textRect.offsetMax = new Vector2(-8f, 0f);

                    headerText.text = "★ 냥권 쿵푸 무술 (좌클릭 4연타: 선풍각→촌경)";
                    headerText.font = font;
                    headerText.horizontalOverflow = HorizontalWrapMode.Overflow;
                    headerText.verticalOverflow = VerticalWrapMode.Truncate;
                    headerText.resizeTextForBestFit = true;
                    headerText.resizeTextMinSize = 10;
                    headerText.resizeTextMaxSize = 13;
                    headerText.raycastTarget = false;
                }
            }

            if (_kungFuSlots == null || _kungFuSlots.Length != KungFuSlotCount)
            {
                _kungFuSlots = new KungFuSkillSlot[KungFuSlotCount];
            }

            string[] keys = { "[우클릭]", "[점프+클릭]", "[C]", "[V]" };
            string[] names = { "학권 비각\n(연계: 쓸기)", "천강 급강하", "태극 반격", "용권 선풍각" };
            Color[] accents =
            {
                new Color(0.18f, 0.62f, 0.56f, 0.90f),
                new Color(0.75f, 0.56f, 0.16f, 0.90f),
                new Color(0.15f, 0.58f, 0.48f, 0.90f),
                new Color(0.78f, 0.34f, 0.14f, 0.90f)
            };

            const float slotWidth = 102f;
            const float slotHeight = 78f;
            const float slotGap = 8f;
            // 4 * 102 + 3 * 8 = 432 → 좌우 12px 여백으로 456px 바에 맞춘다.
            const float slotStartX = 12f;
            const float slotY = 6f;

            for (int i = 0; i < KungFuSlotCount; i++)
            {
                KungFuSkillSlot slot = _kungFuSlots[i];
                if (slot == null || slot.Rect == null)
                {
                    slot = new KungFuSkillSlot();
                    _kungFuSlots[i] = slot;
                }

                RectTransform slotRect = FindOrCreateUI(barRect, $"KungFuSlot_{i + 1}");
                if (slotRect == null) continue;

                slot.Rect = slotRect;
                slot.Accent = accents[i];
                slot.BaseBackground = Color.Lerp(KungFuPanelColor, accents[i], 0.16f);
                slot.Glow = 0f;

                slotRect.anchorMin = new Vector2(0f, 0f);
                slotRect.anchorMax = new Vector2(0f, 0f);
                slotRect.pivot = new Vector2(0f, 0f);
                slotRect.anchoredPosition = new Vector2(slotStartX + i * (slotWidth + slotGap), slotY);
                slotRect.sizeDelta = new Vector2(slotWidth, slotHeight);
                slotRect.localScale = Vector3.one;

                Image slotBg = slotRect.GetComponent<Image>();
                if (slotBg == null) slotBg = slotRect.gameObject.AddComponent<Image>();
                slotBg.sprite = white;
                slotBg.type = Image.Type.Simple;
                slotBg.color = slot.BaseBackground;
                slotBg.raycastTarget = false;
                slot.Background = slotBg;

                // 상단 액센트 스트립
                RectTransform accentRect = FindOrCreateUI(slotRect, "Accent");
                if (accentRect != null)
                {
                    accentRect.anchorMin = new Vector2(0f, 1f);
                    accentRect.anchorMax = new Vector2(1f, 1f);
                    accentRect.pivot = new Vector2(0.5f, 1f);
                    accentRect.anchoredPosition = Vector2.zero;
                    accentRect.sizeDelta = new Vector2(0f, 4f);

                    Image accent = accentRect.GetComponent<Image>();
                    if (accent == null) accent = accentRect.gameObject.AddComponent<Image>();
                    accent.sprite = white;
                    accent.type = Image.Type.Simple;
                    accent.color = accents[i];
                    accent.raycastTarget = false;
                    slot.AccentStrip = accent;
                }

                // 키 입력 라벨
                RectTransform keyRect = FindOrCreateUI(slotRect, "KeyText");
                if (keyRect != null)
                {
                    keyRect.anchorMin = new Vector2(0f, 1f);
                    keyRect.anchorMax = new Vector2(1f, 1f);
                    keyRect.pivot = new Vector2(0.5f, 1f);
                    keyRect.anchoredPosition = new Vector2(0f, -6f);
                    keyRect.sizeDelta = new Vector2(-8f, 15f);

                    Text keyText = PrepareText(keyRect, 11, FontStyle.Bold,
                        new Color(0.96f, 0.92f, 0.80f, 0.95f), TextAnchor.MiddleCenter);
                    if (keyText != null)
                    {
                        keyText.text = keys[i];
                        keyText.font = font;
                        keyText.horizontalOverflow = HorizontalWrapMode.Overflow;
                        keyText.verticalOverflow = VerticalWrapMode.Truncate;
                        keyText.raycastTarget = false;
                    }
                    slot.KeyText = keyText;
                }

                // 기술 이름
                RectTransform nameRect = FindOrCreateUI(slotRect, "NameText");
                if (nameRect != null)
                {
                    nameRect.anchorMin = new Vector2(0f, 0f);
                    nameRect.anchorMax = new Vector2(1f, 1f);
                    nameRect.offsetMin = new Vector2(4f, 6f);
                    nameRect.offsetMax = new Vector2(-4f, -22f);

                    Text nameText = PrepareText(nameRect, 13, FontStyle.Bold,
                        new Color(0.98f, 0.97f, 0.92f, 1f), TextAnchor.MiddleCenter);
                    if (nameText != null)
                    {
                        nameText.text = names[i];
                        nameText.font = font;
                        nameText.horizontalOverflow = HorizontalWrapMode.Wrap;
                        nameText.verticalOverflow = VerticalWrapMode.Truncate;
                        nameText.resizeTextForBestFit = true;
                        nameText.resizeTextMinSize = 9;
                        nameText.resizeTextMaxSize = 13;
                        nameText.raycastTarget = false;
                    }
                    slot.NameText = nameText;
                }

                // 쿨타임 오버레이 (아래에서 위로 차오르는 수직 필)
                RectTransform overlayRect = FindOrCreateUI(slotRect, "CooldownOverlay");
                if (overlayRect != null)
                {
                    overlayRect.anchorMin = Vector2.zero;
                    overlayRect.anchorMax = Vector2.one;
                    overlayRect.offsetMin = Vector2.zero;
                    overlayRect.offsetMax = Vector2.zero;
                    overlayRect.localScale = Vector3.one;

                    Image overlay = overlayRect.GetComponent<Image>();
                    if (overlay == null) overlay = overlayRect.gameObject.AddComponent<Image>();
                    overlay.sprite = white;
                    overlay.type = Image.Type.Filled;
                    overlay.fillMethod = Image.FillMethod.Vertical;
                    overlay.fillOrigin = (int)Image.OriginVertical.Bottom;
                    overlay.fillAmount = 0f;
                    overlay.color = new Color(0f, 0f, 0f, 0.58f);
                    overlay.raycastTarget = false;
                    overlay.enabled = false;
                    slot.CooldownOverlay = overlay;
                }

                // 쿨타임 남은 초
                RectTransform timerRect = FindOrCreateUI(slotRect, "TimerText");
                if (timerRect != null)
                {
                    timerRect.anchorMin = new Vector2(0f, 0.5f);
                    timerRect.anchorMax = new Vector2(1f, 0.5f);
                    timerRect.pivot = new Vector2(0.5f, 0.5f);
                    timerRect.anchoredPosition = new Vector2(0f, -4f);
                    timerRect.sizeDelta = new Vector2(-6f, 20f);

                    Text timerText = PrepareText(timerRect, 15, FontStyle.Bold,
                        new Color(1f, 0.94f, 0.72f, 0.98f), TextAnchor.MiddleCenter);
                    if (timerText != null)
                    {
                        timerText.font = font;
                        timerText.text = string.Empty;
                        timerText.horizontalOverflow = HorizontalWrapMode.Overflow;
                        timerText.verticalOverflow = VerticalWrapMode.Truncate;
                        timerText.raycastTarget = false;
                        if (timerText.GetComponent<Outline>() == null)
                        {
                            Outline outline = timerText.gameObject.AddComponent<Outline>();
                            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
                            outline.effectDistance = new Vector2(1.5f, -1.5f);
                        }
                    }
                    slot.TimerText = timerText;
                }
            }

            UpdateKungFuSkillBar(0f, true);
        }

        private void UpdateKungFuSkillBar(float dt, bool immediate)
        {
            if (_kungFuSlots == null) return;

            float step = immediate ? 1f : 1f - Mathf.Exp(-14f * Mathf.Max(dt, 0.0001f));

            bool airborne = _player != null && !_player.IsGrounded;
            bool parryActive = _player != null && _player.IsParryActive;

            for (int i = 0; i < _kungFuSlots.Length; i++)
            {
                KungFuSkillSlot slot = _kungFuSlots[i];
                if (slot == null) continue;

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

                if (slot.CooldownOverlay != null)
                {
                    slot.CooldownOverlay.fillAmount = ratio;
                    slot.CooldownOverlay.enabled = onCooldown;
                }

                if (slot.TimerText != null)
                {
                    slot.TimerText.text = onCooldown ? $"{remaining:0.0}s" : string.Empty;
                    slot.TimerText.enabled = onCooldown;
                }

                // 상태 하이라이트 목표치 계산
                float targetGlow = 0f;
                Color tint = slot.BaseBackground;

                if (i == 1)
                {
                    // 공중: 하늘빛 골드로 강하게 점등
                    targetGlow = airborne ? 1f : 0f;
                    tint = airborne ? KungFuGroundedHighlight : slot.BaseBackground;
                }
                else if (i == 2)
                {
                    // 반격 발동: 옥빛 골드로 맥동
                    if (parryActive)
                    {
                        float pulse = (Mathf.Sin(Time.unscaledTime * 11f) + 1f) * 0.5f;
                        targetGlow = Mathf.Lerp(0.6f, 1f, pulse);
                        tint = Color.Lerp(slot.Accent, new Color(1f, 0.90f, 0.42f, 1f), pulse * 0.75f);
                    }
                    else if (onCooldown)
                    {
                        targetGlow = 0f;
                        tint = Color.Lerp(slot.BaseBackground, new Color(0.10f, 0.10f, 0.12f, 0.9f), 0.45f);
                    }
                }
                else if (onCooldown)
                {
                    tint = Color.Lerp(slot.BaseBackground, new Color(0.10f, 0.10f, 0.12f, 0.9f), 0.45f);
                }

                slot.Glow = immediate ? targetGlow : Mathf.Lerp(slot.Glow, targetGlow, step);

                if (slot.Background != null)
                {
                    Color bg = Color.Lerp(tint, Color.white, slot.Glow * 0.22f);
                    slot.Background.color = immediate ? bg : Color.Lerp(slot.Background.color, bg, step);
                }

                if (slot.AccentStrip != null)
                {
                    Color accent = Color.Lerp(slot.Accent, Color.white, slot.Glow * 0.55f);
                    accent.a = Mathf.Clamp01(slot.Accent.a + slot.Glow * 0.1f);
                    slot.AccentStrip.color = accent;
                }

                // 살아 있는 상태 하이라이트는 슬롯을 살짝 부풀린다.
                if (slot.Rect != null)
                {
                    float scale = 1f + slot.Glow * 0.06f;
                    slot.Rect.localScale = immediate ? Vector3.one * scale
                        : Vector3.Lerp(slot.Rect.localScale, Vector3.one * scale, step);
                }
            }
        }

        private void BuildScreenFlash(Transform hudTransform)
        {
            // Canvas 바로 아래에 두고 마지막 sibling으로 올려 HUD 위에 그린다.
            Transform parent = hudTransform.parent != null ? hudTransform.parent : hudTransform;

            RectTransform flashRect = FindOrCreateUI(parent, "ScreenFlashOverlay");
            if (flashRect == null) return;

            flashRect.anchorMin = Vector2.zero;
            flashRect.anchorMax = Vector2.one;
            flashRect.pivot = new Vector2(0.5f, 0.5f);
            flashRect.offsetMin = Vector2.zero;
            flashRect.offsetMax = Vector2.zero;
            flashRect.localScale = Vector3.one;

            _screenFlash = flashRect.GetComponent<Image>();
            if (_screenFlash == null) _screenFlash = flashRect.gameObject.AddComponent<Image>();
            _screenFlash.sprite = GetRuntimeWhiteSprite();
            _screenFlash.type = Image.Type.Simple;
            _screenFlash.raycastTarget = false;
            _screenFlash.enabled = true;
            _screenFlash.color = new Color(1f, 1f, 1f, 0f);

            flashRect.SetAsLastSibling();
        }

        /// <summary>
        /// fillAmount/단색 배경에 쓸 런타임 1x1 흰 스프라이트.
        /// (uGUI Image는 스프라이트가 없으면 Filled 타입이 동작하지 않는다.)
        /// </summary>
        private static Sprite GetRuntimeWhiteSprite()
        {
            if (_runtimeWhiteSprite != null) return _runtimeWhiteSprite;

            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            tex.name = "HUD_RuntimeWhite";
            tex.hideFlags = HideFlags.HideAndDontSave;

            Color32[] pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(pixels);
            tex.Apply();

            _runtimeWhiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
            _runtimeWhiteSprite.name = "HUD_RuntimeWhiteSprite";
            _runtimeWhiteSprite.hideFlags = HideFlags.HideAndDontSave;
            return _runtimeWhiteSprite;
        }

        private static RectTransform FindOrCreateUI(Transform parent, string name)
        {
            if (parent == null) return null;

            Transform existing = parent.Find(name);
            if (existing != null)
            {
                // 이미 누군가 만들어 둔 오브젝트는 그대로 재사용한다.
                // (일반 Transform에는 RectTransform을 덧붙일 수 없으므로 그 경우는 건너뛴다.)
                return existing as RectTransform;
            }

            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            return obj.GetComponent<RectTransform>();
        }

        /// <summary>생성된 uGUI Text에 한글 폰트·정렬·raycast 차단을 일괄 적용한다.</summary>
        private static Text PrepareText(RectTransform rect, int fontSize, FontStyle style, Color color, TextAnchor anchor)
        {
            if (rect == null) return null;

            Text text = rect.GetComponent<Text>();
            if (text == null) text = rect.gameObject.AddComponent<Text>();

            text.font = FontHelper.GetKoreanFont();
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            text.raycastTarget = false;
            return text;
        }

        private void UpdateComboFeedback(float dt, bool immediate)
        {
            if (_comboGroup == null) return;

            int combo = _combat != null ? Mathf.Max(0, _combat.ComboCount) : 0;
            bool counterBuff = _combat != null && _combat.HasCounterBuff;

            if (!immediate && _lastComboCount >= 0 &&
                (combo > _lastComboCount || (counterBuff && !_lastHasCounterBuff)))
            {
                // 콤보가 늘거나 카운터 버프가 켜진 순간 통통 튀는 연출 시작.
                _comboPunchTime = 0f;
            }
            _lastComboCount = combo;
            _lastHasCounterBuff = counterBuff;

            // ── 큰 콤보 숫자 ──
            if (_comboCountText != null)
            {
                _comboCountText.text = combo >= 2 ? $"{combo} HIT!" : string.Empty;

                Color countColor;
                if (combo >= 15) countColor = new Color(1f, 0.22f, 0.1f, 1f);
                else if (combo >= 10) countColor = new Color(1f, 0.45f, 0.12f, 1f);
                else if (combo >= 5) countColor = new Color(1f, 0.68f, 0.16f, 1f);
                else countColor = new Color(1f, 0.93f, 0.42f, 1f);

                if (combo >= 10)
                {
                    // 고콤보 구간은 불타는 느낌으로 살짝 일렁인다.
                    float flicker = (Mathf.Sin(Time.unscaledTime * 9f) + 1f) * 0.5f;
                    countColor = Color.Lerp(countColor, new Color(1f, 0.85f, 0.55f, 1f), flicker * 0.35f);
                }

                _comboCountText.color = countColor;
            }

            // ── 랭크 / 버프 ──
            if (_comboRankText != null)
            {
                if (counterBuff)
                {
                    _comboRankText.text = "⚡ 카운터 강타 준비! (1.5배)";
                    _comboRankText.color = new Color(1f, 0.86f, 0.24f, 1f);
                }
                else if (combo >= 15)
                {
                    _comboRankText.text = "전설의 냥락!! (+25% DMG)";
                    _comboRankText.color = new Color(1f, 0.32f, 0.18f, 1f);
                }
                else if (combo >= 10)
                {
                    _comboRankText.text = "골목 주먹왕! (+15% DMG)";
                    _comboRankText.color = new Color(1f, 0.55f, 0.16f, 1f);
                }
                else if (combo >= 5)
                {
                    _comboRankText.text = "거친 고양이! (+5% DMG)";
                    _comboRankText.color = new Color(1f, 0.78f, 0.28f, 1f);
                }
                else if (combo >= 2)
                {
                    _comboRankText.text = "냥냥 콤보!";
                    _comboRankText.color = new Color(1f, 0.9f, 0.55f, 1f);
                }
                else
                {
                    _comboRankText.text = string.Empty;
                }
            }

            // ── 콤보 잔여 시간 바 ──
            if (_comboTimerFill != null)
            {
                float ratio = _combat != null ? Mathf.Clamp01(_combat.ComboTimerNormalized) : 0f;
                _comboTimerFill.fillAmount = ratio;
                _comboTimerFill.color = Color.Lerp(
                    new Color(0.9f, 0.2f, 0.14f, 0.92f),
                    new Color(1f, 0.86f, 0.28f, 0.95f),
                    ratio);
            }

            // ── 표시/숨김 ──
            bool show = combo >= 2 || counterBuff;
            float targetAlpha = show ? 1f : 0f;
            _comboGroup.alpha = immediate
                ? targetAlpha
                : Mathf.MoveTowards(_comboGroup.alpha, targetAlpha, dt * 6f);

            // 큰 숫자가 없을 때는 랭크 텍스트를 카드 세로 중앙으로 모아 준다.
            if (_comboRankRect != null)
            {
                bool hasCount = combo >= 2;
                float rankMin = hasCount ? 0.16f : 0.3f;
                float rankMax = hasCount ? 0.36f : 0.78f;
                if (!Mathf.Approximately(_comboRankRect.anchorMin.y, rankMin))
                {
                    _comboRankRect.anchorMin = new Vector2(0f, rankMin);
                    _comboRankRect.anchorMax = new Vector2(1f, rankMax);
                    _comboRankRect.offsetMin = new Vector2(10f, 0f);
                    _comboRankRect.offsetMax = new Vector2(-10f, 0f);
                }
            }

            // ── 펀치 스케일 (1.32 → 1.0 탄성) ──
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

                    // 1.32에서 시작해 감쇠 진동으로 1.0에 탄성 복귀.
                    float scale = 1f + 0.32f * Mathf.Exp(-6f * t) * Mathf.Cos(t * Mathf.PI * 2.2f);

                    _comboCountText.rectTransform.localScale = new Vector3(scale, scale, 1f);
                }
                else
                {
                    _comboCountText.rectTransform.localScale = Vector3.one;
                }
            }
        }

        // ──────────────────────────────────────────────
        // 플레이어 이벤트 구독 (피격 / 저스트 회피)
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
            }

            _playerEventsTarget = null;
            _playerEventsSubscribed = false;
        }

        private void HandlePlayerDamaged()
        {
            TriggerScreenFlash(new Color(0.95f, 0.12f, 0.1f, 0.34f), 0.32f);
        }

        private void HandlePerfectDodge()
        {
            TriggerScreenFlash(new Color(1f, 0.88f, 0.25f, 0.30f), 0.38f);
        }

        private void HandleParrySuccess()
        {
            TriggerScreenFlash(new Color(0.28f, 0.98f, 0.80f, 0.34f), 0.40f);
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
        // 이벤트 핸들러
        // ──────────────────────────────────────────────

        private void HandleStateChanged(GameState state)
        {
            UpdateHudVisibility();

            bool showBossBar = (state == GameState.Playing || state == GameState.BossIntro) && _gm != null && _gm.IsBossFightActive;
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

            if (bottleCapText != null)
            {
                bottleCapText.text = $"병뚜껑 {_gm.BottleCaps}개";
            }

            if (tunaCanText != null)
            {
                tunaCanText.text = $"[1] 참치캔 x{_gm.TunaCans}";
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
            _interactTarget.Set(visible);

            if (interactPromptText != null)
            {
                interactPromptText.text = visible ? text : string.Empty;
            }
        }

        private void HandleBossHealthChanged(string bossName, float currentHp, float maxHp, bool isPhase2)
        {
            _targetBossHPmax = Mathf.Max(1f, maxHp);

            // 보스가 바뀌었거나 페이즈가 넘어가 최대 HP가 달라진 경우엔 즉시 반영한다.
            bool maxChanged = !Mathf.Approximately(_displayBossHPmax, _targetBossHPmax);
            _targetBossHP = currentHp;
            _displayBossHPmax = _targetBossHPmax;
            if (maxChanged || !_bossBarTarget.IsVisible)
            {
                _displayBossHP = currentHp;
            }

            if (bossNameText != null) bossNameText.text = bossName;

            if (bossPhaseText != null)
            {
                bossPhaseText.text = isPhase2 ? "PHASE 2 — 츄르 폭주!" : "PHASE 1";
                bossPhaseText.color = isPhase2 ? new Color(1f, 0.35f, 0.25f) : new Color(1f, 0.85f, 0.4f);
            }

            if (bossHpFill != null)
            {
                bossHpFill.fillAmount = Mathf.Clamp01(_displayBossHP / _displayBossHPmax);
                bossHpFill.color = isPhase2 ? new Color(0.95f, 0.2f, 0.2f) : new Color(0.85f, 0.25f, 0.3f);
            }

            if (bossHpText != null)
            {
                bossHpText.text = $"{Mathf.CeilToInt(Mathf.Max(0f, _displayBossHP))} / {Mathf.CeilToInt(_displayBossHPmax)}";
            }

            if (bossBarRoot != null && !_bossBarTarget.IsVisible)
            {
                _bossBarTarget.Set(true);
            }
        }

        private void HandleBossBarVisibilityChanged(bool visible)
        {
            SetBossBarVisible(visible, true);
        }

        private void SetBossBarVisible(bool visible, bool resetFill)
        {
            _bossBarTarget.Set(visible);

            if (resetFill && bossHpFill != null)
            {
                bossHpFill.fillAmount = 1f;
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
