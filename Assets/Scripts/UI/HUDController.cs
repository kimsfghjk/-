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

        private void Awake()
        {
            ApplyFonts();
            ConfigureFillImages();
            CacheTargets();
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
            if (_bannerRoutine != null)
            {
                StopCoroutine(_bannerRoutine);
                _bannerRoutine = null;
            }
        }

        private void Start()
        {
            // GameManager가 늦게 생성되는 경우를 대비해 한 번 더 시도한다.
            if (_gm == null) Subscribe();
            RefreshAllImmediate();
            _bossBarTarget.Set(false);
            _interactTarget.Set(false);
            _bannerTarget.Set(false);
        }

        private void OnDestroy()
        {
            Unsubscribe();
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

            if (_player != null)
            {
                _displayHPmax = Mathf.Max(1f, _player.MaxHP);
                _displayStaminaMax = Mathf.Max(1f, _player.MaxStamina);
                _displayHP = _player.CurrentHP;
                _displayStamina = _player.CurrentStamina;
            }

            UpdateResources();
            UpdateSkillVisuals(0f, true);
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

            float dt = Time.unscaledDeltaTime;

            UpdateVitals(dt);
            UpdateSkillVisuals(dt, false);
            UpdateReadyGlow(dt);
            UpdateBossBar(dt);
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
