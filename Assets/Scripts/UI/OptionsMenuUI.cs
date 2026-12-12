using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// ESC(또는 게임패드 Start)로 여닫는 네오서울 스트리트-코믹 일시정지/옵션 메뉴 UI.
    /// 오디오 볼륨·음소거·마우스 감도·그래픽/디스플레이 설정 및 계속하기/재시작/게임 종료를 제공한다.
    /// Time.timeScale == 0 상태에서도 부드럽게 동작하도록 모든 연출에 Time.unscaledDeltaTime을 사용한다.
    /// </summary>
    public class OptionsMenuUI : MonoBehaviour
    {
        [Header("Container")]
        public GameObject optionsPanel;

        [Header("Tuning")]
        [SerializeField] private float openAnimDuration = 0.22f;
        [SerializeField] private float quitConfirmTimeout = 3.0f;
        [SerializeField] private float toastDuration = 2.0f;
        [SerializeField] private float sfxPreviewCooldown = 0.14f;

        private const float DesignWidth = 1040f;
        private const float DesignHeight = 700f;

        private static readonly Color DimTargetColor = new Color(0.03f, 0.035f, 0.06f, 0.80f);
        private static readonly Color SectionBgColor = new Color(0.115f, 0.125f, 0.18f, 0.96f);
        private static readonly Color TrackBgColor = new Color(0.055f, 0.06f, 0.09f, 1f);
        private static readonly Color ToggleOffColor = new Color(0.20f, 0.22f, 0.29f, 1f);

        private GameManager _gm;
        private bool _subscribed;
        private bool _built;
        private bool _suppressCallbacks;
        private bool _wasOpen;

        private NyangrakUIKit.UIPanelTarget _panelTarget;
        private RectTransform _panelRt;
        private RectTransform _cardRoot;
        private Image _dimImage;
        private Vector2 _lastPanelSize = new Vector2(-1f, -1f);
        private float _cachedFitScale = 1f;
        private float _openElapsed = 1f;

        // ── 헤더 ──
        private Text _modeTagText;
        private Text _headerHintText;

        // ── 오디오 & 조작 위젯 ──
        private Slider _masterSlider;
        private Text _masterValueText;
        private Image _muteButtonFill;
        private Text _muteButtonText;

        private Slider _sfxSlider;
        private Text _sfxValueText;
        private float _lastSfxPreviewTime = -10f;

        private Slider _sensSlider;
        private Text _sensValueText;

        // ── 그래픽 & 디스플레이 위젯 ──
        private Text _qualityValueText;
        private Text _shadowValueText;
        private Text _aaValueText;
        private Image _postProcFill;
        private Text _postProcText;
        private Text _displayModeValueText;
        private Text _resolutionValueText;
        private Image _vsyncFill;
        private Text _vsyncText;
        private Text _fpsCapValueText;

        // ── 하단 액션 버튼 ──
        private Text _resumeButtonText;
        private Button _restartButton;
        private Button _quitButton;
        private Image _quitButtonFill;
        private Text _quitButtonText;
        private bool _quitArmed;
        private float _quitArmTimer;

        // ── 하단 알림 토스트 ──
        private CanvasGroup _toastCg;
        private Text _toastText;
        private float _toastTimer;

        private void Awake()
        {
            GameSettings.EnsureLoaded();
            BuildNeoSeoulOptions();
            _panelTarget = new NyangrakUIKit.UIPanelTarget(optionsPanel, transform);
            _panelTarget.Set(false);
        }

        private void Start()
        {
            _gm = GameManager.Instance;
            Subscribe();
            RefreshAllWidgets();

            if (_gm != null)
            {
                ApplyState(_gm.CurrentState);
            }
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (!_subscribed)
            {
                GameSettings.OnSettingsChanged += RefreshAllWidgets;
                if (_gm == null) _gm = GameManager.Instance;
                if (_gm != null)
                {
                    _gm.OnStateChanged += ApplyState;
                    _subscribed = true;
                }
            }
            else if (_gm == null)
            {
                _gm = GameManager.Instance;
                if (_gm != null) _gm.OnStateChanged += ApplyState;
            }
        }

        private void Unsubscribe()
        {
            GameSettings.OnSettingsChanged -= RefreshAllWidgets;
            if (_gm != null)
            {
                _gm.OnStateChanged -= ApplyState;
            }
            _subscribed = false;
        }

        private static string GetPauseKeyLabel()
        {
            return NyangrakInput.GetDisplayLabel("Pause", NyangrakGameplayRules.KeyLabelPause);
        }

        private void ApplyState(GameState state)
        {
            bool open = state == GameState.Paused;
            if (_panelTarget != null) _panelTarget.Set(open);

            if (open)
            {
                if (optionsPanel != null) optionsPanel.transform.SetAsLastSibling();
                DisarmQuitConfirm();
                RefreshAllWidgets();
                RefreshContextButtons();
                UpdateResponsiveScale(true);

                if (!_wasOpen)
                {
                    _openElapsed = 0f;
                    if (_dimImage != null)
                    {
                        Color c = DimTargetColor;
                        c.a = 0f;
                        _dimImage.color = c;
                    }
                    if (_cardRoot != null)
                    {
                        _cardRoot.localScale = Vector3.one * (_cachedFitScale * 0.90f);
                    }
                }
            }
            else
            {
                DisarmQuitConfirm();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            }

            _wasOpen = open;
        }

        private void Update()
        {
            if (_gm == null)
            {
                _gm = GameManager.Instance;
                if (_gm != null)
                {
                    Subscribe();
                    ApplyState(_gm.CurrentState);
                }
            }

            if (_panelTarget == null || !_panelTarget.IsVisible) return;

            float dt = Time.unscaledDeltaTime;
            UpdateResponsiveScale(false);

            // 오픈 팝인 애니메이션
            if (_openElapsed < openAnimDuration)
            {
                _openElapsed = Mathf.Min(openAnimDuration, _openElapsed + dt);
                float t = Mathf.Clamp01(_openElapsed / Mathf.Max(0.01f, openAnimDuration));
                float eased = 1f - Mathf.Pow(1f - t, 3f);

                if (_dimImage != null)
                {
                    Color c = DimTargetColor;
                    c.a = DimTargetColor.a * eased;
                    _dimImage.color = c;
                }
                if (_cardRoot != null)
                {
                    float scale = Mathf.Lerp(0.90f, 1.0f, eased) * _cachedFitScale;
                    _cardRoot.localScale = new Vector3(scale, scale, 1f);
                }
            }
            else
            {
                if (_dimImage != null && _dimImage.color != DimTargetColor) _dimImage.color = DimTargetColor;
                if (_cardRoot != null)
                {
                    Vector3 targetScale = new Vector3(_cachedFitScale, _cachedFitScale, 1f);
                    if (_cardRoot.localScale != targetScale) _cardRoot.localScale = targetScale;
                }
            }

            // 게임 종료 2단계 확인 타이머
            if (_quitArmed)
            {
                _quitArmTimer -= dt;
                if (_quitArmTimer <= 0f)
                {
                    DisarmQuitConfirm();
                }
            }

            // 하단 토스트 페이드
            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                if (_toastCg != null)
                {
                    _toastCg.alpha = _toastTimer < 0.35f ? Mathf.Clamp01(_toastTimer / 0.35f) : 1f;
                }
            }
            else if (_toastCg != null && _toastCg.alpha > 0f)
            {
                _toastCg.alpha = 0f;
            }
        }

        private void UpdateResponsiveScale(bool force)
        {
            if (_panelRt == null || _cardRoot == null) return;
            Vector2 size = _panelRt.rect.size;
            if (size.x < 10f || size.y < 10f) return;
            if (!force && (size - _lastPanelSize).sqrMagnitude < 1f) return;

            _lastPanelSize = size;
            float sx = (size.x - 48f) / DesignWidth;
            float sy = (size.y - 48f) / DesignHeight;
            _cachedFitScale = Mathf.Clamp(Mathf.Min(sx, sy), 0.55f, 1.15f);
            if (_openElapsed >= openAnimDuration)
            {
                _cardRoot.localScale = new Vector3(_cachedFitScale, _cachedFitScale, 1f);
            }
        }

        // ──────────────────────────────────────────────
        // UI 빌드 (Awake에서 1회 실행)
        // ──────────────────────────────────────────────

        private void BuildNeoSeoulOptions()
        {
            if (_built) return;
            _built = true;
            if (optionsPanel == null) return;

            _panelRt = optionsPanel.transform as RectTransform;
            if (_panelRt == null) return;

            NyangrakUIKit.StretchFull(_panelRt);

            // 전체 화면 딤 배경
            _dimImage = optionsPanel.GetComponent<Image>();
            if (_dimImage == null) _dimImage = optionsPanel.AddComponent<Image>();
            _dimImage.sprite = NyangrakUIKit.GetWhiteSprite();
            _dimImage.type = Image.Type.Simple;
            _dimImage.color = new Color(DimTargetColor.r, DimTargetColor.g, DimTargetColor.b, 0f);
            _dimImage.raycastTarget = true;

            // 카드 바깥 클릭 시 닫기용 백드롭 버튼
            RectTransform backdropRt = NyangrakUIKit.CreateRect(_panelRt, "BackdropCloseHit");
            NyangrakUIKit.StretchFull(backdropRt);
            Image backdropImg = NyangrakUIKit.AddSolidImage(backdropRt, new Color(0f, 0f, 0f, 0.001f), null, true);
            Button backdropBtn = backdropRt.gameObject.AddComponent<Button>();
            backdropBtn.targetGraphic = backdropImg;
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(OnResumeClicked);

            // 메인 네오서울 옵션 카드
            _cardRoot = NyangrakUIKit.CreateComicBox(
                _panelRt, "OptionsCard", new Vector2(DesignWidth, DesignHeight),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                skewX: 0f, borderThickness: 5f, shadowOffset: new Vector2(10f, -10f), addHalftone: true,
                out _, out _);
            _cardRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _cardRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _cardRoot.pivot = new Vector2(0.5f, 0.5f);
            _cardRoot.anchoredPosition = Vector2.zero;

            // 카드 내부 클릭이 백드롭으로 새지 않게 차단
            Image cardRayBlocker = _cardRoot.gameObject.AddComponent<Image>();
            cardRayBlocker.sprite = NyangrakUIKit.GetWhiteSprite();
            cardRayBlocker.color = new Color(0f, 0f, 0f, 0.001f);
            cardRayBlocker.raycastTarget = true;

            BuildHeader(_cardRoot);
            BuildAudioAndControlColumn(_cardRoot);
            BuildGraphicsColumn(_cardRoot);
            BuildFooterActions(_cardRoot);
            BuildToastRibbon(_cardRoot);
        }

        private void BuildHeader(RectTransform card)
        {
            // 상단 주의 테이프 장식
            RectTransform tape = NyangrakUIKit.CreateRect(card, "HeaderTape");
            tape.anchorMin = new Vector2(0f, 1f);
            tape.anchorMax = new Vector2(1f, 1f);
            tape.pivot = new Vector2(0.5f, 1f);
            tape.anchoredPosition = new Vector2(0f, -5f);
            tape.sizeDelta = new Vector2(-10f, 14f);
            Image tapeImg = NyangrakUIKit.AddSolidImage(tape, Color.white, NyangrakUIKit.GetHazardStripeSprite(false));
            tapeImg.type = Image.Type.Tiled;

            // 헤더 바
            RectTransform header = NyangrakUIKit.CreateRect(card, "Header");
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.anchoredPosition = new Vector2(0f, -22f);
            header.sizeDelta = new Vector2(-52f, 76f);

            // 상태 배지
            RectTransform badge = NyangrakUIKit.CreateComicBox(
                header, "ModeBadge", new Vector2(210f, 34f),
                NyangrakUIKit.StreetOrange, NyangrakUIKit.InkBlack,
                skewX: -0.14f, borderThickness: 3f, shadowOffset: new Vector2(3f, -3f), addHalftone: false,
                out _, out _);
            SetLeftTop(badge, 6f, -4f, 210f, 34f);

            _modeTagText = NyangrakUIKit.CreateComicText(
                badge, "ModeTag", "SYSTEM // PAUSE",
                14, FontStyle.Bold, NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(_modeTagText.rectTransform, 8f, 2f, 8f, 2f);

            // 메인 타이틀
            Text title = NyangrakUIKit.CreateComicText(
                header, "Title", "환경 설정",
                36, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, true);
            SetLeftTop(title.rectTransform, 232f, -2f, 320f, 44f);

            // 우측 상단 힌트
            string pauseKey = GetPauseKeyLabel();
            _headerHintText = NyangrakUIKit.CreateComicText(
                header, "HeaderHint", $"[{pauseKey}] 닫기 · 변경 사항 즉시 저장",
                15, FontStyle.Normal, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(_headerHintText.rectTransform, 234f, -48f, 480f, 24f);

            // 우상단 X 닫기 버튼
            Button topClose = NyangrakUIKit.CreateComicButton(
                header, "TopCloseBtn", new Vector2(54f, 46f),
                NyangrakUIKit.AlleyCrimson, NyangrakUIKit.PaperCream,
                "×", 28, -0.10f, out _);
            RectTransform closeRt = topClose.transform as RectTransform;
            closeRt.anchorMin = new Vector2(1f, 0.5f);
            closeRt.anchorMax = new Vector2(1f, 0.5f);
            closeRt.pivot = new Vector2(1f, 0.5f);
            closeRt.anchoredPosition = new Vector2(-4f, 4f);
            topClose.onClick.AddListener(OnResumeClicked);

            // 헤더 하단 구분선
            RectTransform divider = NyangrakUIKit.CreateRect(card, "HeaderDivider");
            divider.anchorMin = new Vector2(0f, 1f);
            divider.anchorMax = new Vector2(1f, 1f);
            divider.pivot = new Vector2(0.5f, 1f);
            divider.anchoredPosition = new Vector2(0f, -104f);
            divider.sizeDelta = new Vector2(-52f, 3f);
            NyangrakUIKit.AddSolidImage(divider, new Color(1f, 0.83f, 0.17f, 0.55f));
        }

        private void BuildAudioAndControlColumn(RectTransform card)
        {
            RectTransform col = NyangrakUIKit.CreateComicBox(
                card, "AudioControlSection", new Vector2(462f, 448f),
                SectionBgColor, NyangrakUIKit.InkBlack,
                skewX: 0f, borderThickness: 3f, shadowOffset: new Vector2(5f, -5f), addHalftone: false,
                out _, out _);
            SetLeftTop(col, 28f, -120f, 462f, 448f);

            BuildSectionHeader(col, "AUDIO & CONTROLS", "사운드 · 조작", NyangrakUIKit.NeonCyan);

            float y = -68f;

            // 1. 전체 볼륨 슬라이더 + 음소거 토글
            BuildSliderRow(
                col, "MasterVolumeRow", "전체 볼륨", y,
                0f, 1f, NyangrakUIKit.StreetOrange,
                out _masterSlider, out _masterValueText,
                OnMasterVolumeChanged);
            y -= 86f;

            // 음소거 토글 행
            BuildToggleRow(col, "MuteRow", "전체 음소거", y,
                out _, out _muteButtonFill, out _muteButtonText,
                OnMuteToggleClicked);
            y -= 60f;

            // 2. 효과음 볼륨 슬라이더
            BuildSliderRow(
                col, "SfxVolumeRow", "효과음 (SFX) 볼륨", y,
                0f, 1f, NyangrakUIKit.HazardYellow,
                out _sfxSlider, out _sfxValueText,
                OnSfxVolumeChanged);
            y -= 92f;

            // 3. 마우스 감도 슬라이더
            BuildSliderRow(
                col, "SensitivityRow", "마우스 시점 감도", y,
                GameSettings.MinMouseSensitivity, GameSettings.MaxMouseSensitivity, NyangrakUIKit.NeonCyan,
                out _sensSlider, out _sensValueText,
                OnSensitivityChanged);
            y -= 86f;

            // 하단 단축키 요약 박스
            RectTransform tipBox = NyangrakUIKit.CreateComicBox(
                col, "ControlTipBox", new Vector2(422f, 46f),
                new Color(0.08f, 0.09f, 0.135f, 0.96f), new Color(0.24f, 0.27f, 0.36f, 1f),
                skewX: 0f, borderThickness: 2f, shadowOffset: Vector2.zero, addHalftone: false,
                out _, out _);
            SetLeftTop(tipBox, 20f, y, 422f, 46f);

            string pauseKey = GetPauseKeyLabel();
            string shopKey = NyangrakInput.GetDisplayLabel("Interact", NyangrakGameplayRules.KeyLabelShop);
            string tunaKey = NyangrakInput.GetDisplayLabel("UseTuna", NyangrakGameplayRules.KeyLabelTuna);
            Text tipText = NyangrakUIKit.CreateComicText(
                tipBox, "TipText",
                $"[{pauseKey}] 옵션  ·  [{shopKey}] 상점  ·  [{tunaKey}] 참치캔  ·  자동 저장됨",
                14, FontStyle.Normal, NyangrakUIKit.MutedInk, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(tipText.rectTransform, 10f, 2f, 10f, 2f);
        }

        private void BuildGraphicsColumn(RectTransform card)
        {
            RectTransform col = NyangrakUIKit.CreateComicBox(
                card, "GraphicsSection", new Vector2(506f, 448f),
                SectionBgColor, NyangrakUIKit.InkBlack,
                skewX: 0f, borderThickness: 3f, shadowOffset: new Vector2(5f, -5f), addHalftone: false,
                out _, out _);
            SetLeftTop(col, 506f, -120f, 506f, 448f);

            BuildSectionHeader(col, "GRAPHICS & DISPLAY", "그래픽 · 화면", NyangrakUIKit.HazardYellow);

            float y = -62f;
            const float step = 47f;

            BuildStepperRow(col, "QualityRow", "그래픽 품질", y, out _qualityValueText,
                () => StepWithSound(() => GameSettings.StepQualityLevel(-1)),
                () => StepWithSound(() => GameSettings.StepQualityLevel(1)));
            y -= step;

            BuildStepperRow(col, "ShadowRow", "그림자 품질", y, out _shadowValueText,
                () => StepWithSound(() => GameSettings.StepShadowQuality(-1)),
                () => StepWithSound(() => GameSettings.StepShadowQuality(1)));
            y -= step;

            BuildStepperRow(col, "AARow", "안티앨리어싱", y, out _aaValueText,
                () => StepWithSound(() => GameSettings.StepAntiAliasing(-1)),
                () => StepWithSound(() => GameSettings.StepAntiAliasing(1)));
            y -= step;

            BuildToggleRow(col, "PostProcRow", "블룸 · 톤매핑", y,
                out _, out _postProcFill, out _postProcText,
                () => StepWithSound(() => GameSettings.SetPostProcessing(!GameSettings.PostProcessingEnabled)),
                rowWidth: 466f);
            y -= step;

            BuildStepperRow(col, "DisplayModeRow", "화면 모드", y, out _displayModeValueText,
                () => StepWithSound(() => GameSettings.StepDisplayMode(-1)),
                () => StepWithSound(() => GameSettings.StepDisplayMode(1)));
            y -= step;

            BuildStepperRow(col, "ResolutionRow", "해상도", y, out _resolutionValueText,
                () => StepWithSound(() => GameSettings.StepResolution(-1)),
                () => StepWithSound(() => GameSettings.StepResolution(1)));
            y -= step;

            BuildToggleRow(col, "VSyncRow", "수직 동기화 (VSync)", y,
                out _, out _vsyncFill, out _vsyncText,
                () => StepWithSound(() => GameSettings.SetVSync(!GameSettings.VSyncEnabled)),
                rowWidth: 466f);
            y -= step;

            BuildStepperRow(col, "FpsCapRow", "프레임 제한", y, out _fpsCapValueText,
                () => StepWithSound(() => GameSettings.StepTargetFps(-1)),
                () => StepWithSound(() => GameSettings.StepTargetFps(1)));
        }

        private void BuildFooterActions(RectTransform card)
        {
            RectTransform footer = NyangrakUIKit.CreateRect(card, "FooterActions");
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.pivot = new Vector2(0.5f, 0f);
            footer.anchoredPosition = new Vector2(0f, 24f);
            footer.sizeDelta = new Vector2(-56f, 84f);

            string pauseKey = GetPauseKeyLabel();

            // 1. 계속하기 (메인 CTA)
            Button resumeBtn = NyangrakUIKit.CreateComicButton(
                footer, "Btn_Resume", new Vector2(268f, 64f),
                NyangrakUIKit.StreetOrange, NyangrakUIKit.PaperCream,
                $"계속하기 [{pauseKey}]", 22, -0.10f, out _resumeButtonText);
            SetLeftMiddle(resumeBtn.transform as RectTransform, 6f, 0f, 268f, 64f);
            resumeBtn.onClick.AddListener(OnResumeClicked);

            // 2. 처음부터 다시
            _restartButton = NyangrakUIKit.CreateComicButton(
                footer, "Btn_Restart", new Vector2(216f, 60f),
                new Color(0.18f, 0.42f, 0.62f, 1f), NyangrakUIKit.PaperCream,
                "처음부터 다시", 20, -0.10f, out _);
            SetLeftMiddle(_restartButton.transform as RectTransform, 290f, 0f, 216f, 60f);
            _restartButton.onClick.AddListener(OnRestartClicked);

            // 3. 기본값 복원
            Button resetBtn = NyangrakUIKit.CreateComicButton(
                footer, "Btn_ResetDefaults", new Vector2(196f, 60f),
                NyangrakUIKit.AsphaltLight, NyangrakUIKit.PaperCream,
                "기본값 복원", 19, -0.10f, out _);
            SetLeftMiddle(resetBtn.transform as RectTransform, 522f, 0f, 196f, 60f);
            resetBtn.onClick.AddListener(OnResetDefaultsClicked);

            // 4. 게임 종료 (2단계 확인)
            _quitButton = NyangrakUIKit.CreateComicButton(
                footer, "Btn_QuitGame", new Vector2(246f, 64f),
                NyangrakUIKit.AlleyCrimson, NyangrakUIKit.PaperCream,
                "게임 종료", 22, -0.10f, out _quitButtonText);
            SetLeftMiddle(_quitButton.transform as RectTransform, 734f, 0f, 246f, 64f);
            Transform quitFillTr = _quitButton.transform.Find("Fill");
            if (quitFillTr != null) _quitButtonFill = quitFillTr.GetComponent<Image>();
            _quitButton.onClick.AddListener(OnQuitClicked);
        }

        private void BuildToastRibbon(RectTransform card)
        {
            RectTransform toast = NyangrakUIKit.CreateComicBox(
                card, "ToastRibbon", new Vector2(440f, 38f),
                NyangrakUIKit.InkBlack, NyangrakUIKit.HazardYellow,
                skewX: -0.12f, borderThickness: 2f, shadowOffset: new Vector2(3f, -3f), addHalftone: false,
                out _, out _);
            toast.anchorMin = new Vector2(0.5f, 0f);
            toast.anchorMax = new Vector2(0.5f, 0f);
            toast.pivot = new Vector2(0.5f, 0f);
            toast.anchoredPosition = new Vector2(0f, 110f);

            _toastCg = toast.gameObject.AddComponent<CanvasGroup>();
            _toastCg.alpha = 0f;
            _toastCg.interactable = false;
            _toastCg.blocksRaycasts = false;

            _toastText = NyangrakUIKit.CreateComicText(
                toast, "ToastText", string.Empty,
                16, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(_toastText.rectTransform, 12f, 2f, 12f, 2f);
        }

        // ──────────────────────────────────────────────
        // 재사용 위젯 빌더
        // ──────────────────────────────────────────────

        private static void BuildSectionHeader(RectTransform parent, string tag, string title, Color accent)
        {
            RectTransform bar = NyangrakUIKit.CreateRect(parent, "SectionAccent");
            SetLeftTop(bar, 18f, -16f, 6f, 32f);
            NyangrakUIKit.AddSolidImage(bar, accent);

            Text titleText = NyangrakUIKit.CreateComicText(
                parent, "SectionTitle", title,
                21, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, false);
            SetLeftTop(titleText.rectTransform, 34f, -14f, 220f, 34f);

            Text tagText = NyangrakUIKit.CreateComicText(
                parent, "SectionTag", tag,
                12, FontStyle.Bold, accent, TextAnchor.MiddleRight, false, false);
            tagText.rectTransform.anchorMin = new Vector2(1f, 1f);
            tagText.rectTransform.anchorMax = new Vector2(1f, 1f);
            tagText.rectTransform.pivot = new Vector2(1f, 1f);
            tagText.rectTransform.anchoredPosition = new Vector2(-20f, -20f);
            tagText.rectTransform.sizeDelta = new Vector2(200f, 22f);
        }

        private static void BuildSliderRow(
            RectTransform parent,
            string name,
            string label,
            float topY,
            float minVal,
            float maxVal,
            Color fillColor,
            out Slider slider,
            out Text valueText,
            UnityEngine.Events.UnityAction<float> onChanged)
        {
            RectTransform row = NyangrakUIKit.CreateRect(parent, name);
            SetLeftTop(row, 20f, topY, 422f, 74f);

            Text lbl = NyangrakUIKit.CreateComicText(
                row, "Label", label,
                17, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(lbl.rectTransform, 0f, 0f, 280f, 28f);

            valueText = NyangrakUIKit.CreateComicText(
                row, "Value", "100%",
                18, FontStyle.Bold, fillColor, TextAnchor.MiddleRight, true, false);
            valueText.rectTransform.anchorMin = new Vector2(1f, 1f);
            valueText.rectTransform.anchorMax = new Vector2(1f, 1f);
            valueText.rectTransform.pivot = new Vector2(1f, 1f);
            valueText.rectTransform.anchoredPosition = new Vector2(0f, 0f);
            valueText.rectTransform.sizeDelta = new Vector2(120f, 28f);

            // 슬라이더 트랙 영역
            RectTransform sliderRt = NyangrakUIKit.CreateRect(row, "Slider");
            SetLeftTop(sliderRt, 0f, -34f, 422f, 30f);

            // 배경 트랙 (잉크 테두리 + 어두운 트랙)
            RectTransform bgRt = NyangrakUIKit.CreateRect(sliderRt, "Background");
            bgRt.anchorMin = new Vector2(0f, 0.5f);
            bgRt.anchorMax = new Vector2(1f, 0.5f);
            bgRt.pivot = new Vector2(0.5f, 0.5f);
            bgRt.sizeDelta = new Vector2(0f, 16f);
            NyangrakUIKit.AddSolidImage(bgRt, NyangrakUIKit.InkBlack, null, true);

            RectTransform bgInner = NyangrakUIKit.CreateRect(bgRt, "TrackInner");
            NyangrakUIKit.StretchFull(bgInner, 2f, 2f, 2f, 2f);
            NyangrakUIKit.AddSolidImage(bgInner, TrackBgColor);

            // 채우기 영역
            RectTransform fillArea = NyangrakUIKit.CreateRect(sliderRt, "FillArea");
            fillArea.anchorMin = new Vector2(0f, 0.5f);
            fillArea.anchorMax = new Vector2(1f, 0.5f);
            fillArea.pivot = new Vector2(0.5f, 0.5f);
            fillArea.sizeDelta = new Vector2(-6f, 12f);

            RectTransform fillRt = NyangrakUIKit.CreateRect(fillArea, "Fill");
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.sizeDelta = Vector2.zero;
            NyangrakUIKit.AddSolidImage(fillRt, fillColor);

            // 핸들 영역
            RectTransform handleArea = NyangrakUIKit.CreateRect(sliderRt, "HandleSlideArea");
            handleArea.anchorMin = new Vector2(0f, 0.5f);
            handleArea.anchorMax = new Vector2(1f, 0.5f);
            handleArea.pivot = new Vector2(0.5f, 0.5f);
            handleArea.sizeDelta = new Vector2(-20f, 26f);

            RectTransform handleRt = NyangrakUIKit.CreateRect(handleArea, "Handle");
            handleRt.anchoredPosition = Vector2.zero;
            handleRt.sizeDelta = new Vector2(18f, 0f);
            Image handleBorder = NyangrakUIKit.AddSolidImage(handleRt, NyangrakUIKit.InkBlack, null, true);

            RectTransform handleCore = NyangrakUIKit.CreateRect(handleRt, "HandleCore");
            NyangrakUIKit.StretchFull(handleCore, 3f, 3f, 3f, 3f);
            NyangrakUIKit.AddSolidImage(handleCore, NyangrakUIKit.PaperCream);

            slider = sliderRt.gameObject.AddComponent<Slider>();
            slider.minValue = minVal;
            slider.maxValue = maxVal;
            slider.wholeNumbers = false;
            slider.direction = Slider.Direction.LeftToRight;
            slider.fillRect = fillRt;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleBorder;

            ColorBlock cb = slider.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = NyangrakUIKit.HazardYellow;
            cb.pressedColor = fillColor;
            cb.selectedColor = Color.white;
            slider.colors = cb;

            slider.onValueChanged.AddListener(onChanged);
        }

        private static void BuildToggleRow(
            RectTransform parent,
            string name,
            string label,
            float topY,
            out Button toggleBtn,
            out Image toggleFill,
            out Text toggleText,
            UnityEngine.Events.UnityAction onClick,
            float rowWidth = 422f)
        {
            RectTransform row = NyangrakUIKit.CreateRect(parent, name);
            SetLeftTop(row, 20f, topY, rowWidth, 38f);

            Text lbl = NyangrakUIKit.CreateComicText(
                row, "Label", label,
                16, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            SetLeftMiddle(lbl.rectTransform, 0f, 0f, rowWidth - 150f, 34f);

            RectTransform btnBox = NyangrakUIKit.CreateComicBox(
                row, "ToggleBtn", new Vector2(132f, 34f),
                ToggleOffColor, NyangrakUIKit.InkBlack,
                skewX: -0.10f, borderThickness: 3f, shadowOffset: new Vector2(3f, -3f), addHalftone: false,
                out toggleFill, out Image borderImg);
            btnBox.anchorMin = new Vector2(1f, 0.5f);
            btnBox.anchorMax = new Vector2(1f, 0.5f);
            btnBox.pivot = new Vector2(1f, 0.5f);
            btnBox.anchoredPosition = new Vector2(-4f, 0f);

            Image hit = btnBox.gameObject.AddComponent<Image>();
            hit.sprite = NyangrakUIKit.GetWhiteSprite();
            hit.color = new Color(1f, 1f, 1f, 0.001f);
            hit.raycastTarget = true;

            toggleBtn = btnBox.gameObject.AddComponent<Button>();
            toggleBtn.targetGraphic = toggleFill;
            toggleBtn.onClick.AddListener(onClick);

            UIButtonJuice juice = btnBox.gameObject.AddComponent<UIButtonJuice>();
            juice.highlightBorder = borderImg;
            juice.normalBorderColor = NyangrakUIKit.InkBlack;
            juice.hoverBorderColor = NyangrakUIKit.HazardYellow;
            juice.hoverScale = 1.04f;
            juice.hoverTiltZ = 0f;

            toggleText = NyangrakUIKit.CreateComicText(
                btnBox, "StateText", "OFF",
                15, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(toggleText.rectTransform, 6f, 2f, 6f, 2f);
        }

        private static void BuildStepperRow(
            RectTransform parent,
            string name,
            string label,
            float topY,
            out Text valueText,
            UnityEngine.Events.UnityAction onPrev,
            UnityEngine.Events.UnityAction onNext)
        {
            const float rowWidth = 466f;
            RectTransform row = NyangrakUIKit.CreateRect(parent, name);
            SetLeftTop(row, 20f, topY, rowWidth, 38f);

            Text lbl = NyangrakUIKit.CreateComicText(
                row, "Label", label,
                16, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            SetLeftMiddle(lbl.rectTransform, 0f, 0f, 176f, 34f);

            // 값 표시 박스 (중앙)
            RectTransform valBox = NyangrakUIKit.CreateComicBox(
                row, "ValueBox", new Vector2(194f, 34f),
                TrackBgColor, NyangrakUIKit.InkBlack,
                skewX: 0f, borderThickness: 2f, shadowOffset: Vector2.zero, addHalftone: false,
                out _, out _);
            valBox.anchorMin = new Vector2(1f, 0.5f);
            valBox.anchorMax = new Vector2(1f, 0.5f);
            valBox.pivot = new Vector2(1f, 0.5f);
            valBox.anchoredPosition = new Vector2(-46f, 0f);

            valueText = NyangrakUIKit.CreateComicText(
                valBox, "ValueText", "-",
                15, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(valueText.rectTransform, 6f, 2f, 6f, 2f);

            // 좌/우 화살표 버튼
            Button prevBtn = BuildArrowButton(row, "PrevBtn", "◀", new Vector2(-246f, 0f), onPrev);
            Button nextBtn = BuildArrowButton(row, "NextBtn", "▶", new Vector2(-4f, 0f), onNext);
            _ = prevBtn;
            _ = nextBtn;
        }

        private static Button BuildArrowButton(
            RectTransform row,
            string name,
            string symbol,
            Vector2 rightAnchoredPos,
            UnityEngine.Events.UnityAction onClick)
        {
            RectTransform box = NyangrakUIKit.CreateComicBox(
                row, name, new Vector2(36f, 34f),
                NyangrakUIKit.AsphaltLight, NyangrakUIKit.InkBlack,
                skewX: -0.08f, borderThickness: 2f, shadowOffset: new Vector2(2f, -2f), addHalftone: false,
                out Image fill, out Image border);
            box.anchorMin = new Vector2(1f, 0.5f);
            box.anchorMax = new Vector2(1f, 0.5f);
            box.pivot = new Vector2(1f, 0.5f);
            box.anchoredPosition = rightAnchoredPos;

            Image hit = box.gameObject.AddComponent<Image>();
            hit.sprite = NyangrakUIKit.GetWhiteSprite();
            hit.color = new Color(1f, 1f, 1f, 0.001f);
            hit.raycastTarget = true;

            Button btn = box.gameObject.AddComponent<Button>();
            btn.targetGraphic = fill;
            btn.onClick.AddListener(onClick);

            UIButtonJuice juice = box.gameObject.AddComponent<UIButtonJuice>();
            juice.highlightBorder = border;
            juice.normalBorderColor = NyangrakUIKit.InkBlack;
            juice.hoverBorderColor = NyangrakUIKit.HazardYellow;
            juice.hoverScale = 1.08f;
            juice.hoverTiltZ = 0f;

            Text sym = NyangrakUIKit.CreateComicText(
                box, "Symbol", symbol,
                14, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(sym.rectTransform);

            return btn;
        }

        // ──────────────────────────────────────────────
        // 상태 동기화 & 콜백
        // ──────────────────────────────────────────────

        private void RefreshAllWidgets()
        {
            if (!_built) return;
            GameSettings.EnsureLoaded();

            _suppressCallbacks = true;
            try
            {
                if (_masterSlider != null) _masterSlider.SetValueWithoutNotify(GameSettings.MasterVolume);
                if (_masterValueText != null)
                {
                    _masterValueText.text = GameSettings.IsMuted
                        ? "음소거"
                        : Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + "%";
                    _masterValueText.color = GameSettings.IsMuted
                        ? NyangrakUIKit.AlleyCrimson
                        : NyangrakUIKit.StreetOrange;
                }

                ApplyToggleVisual(_muteButtonFill, _muteButtonText, GameSettings.IsMuted,
                    onLabel: "● 음소거", offLabel: "○ 켜짐",
                    onColor: NyangrakUIKit.AlleyCrimson, offColor: ToggleOffColor);

                if (_sfxSlider != null) _sfxSlider.SetValueWithoutNotify(GameSettings.SfxVolume);
                if (_sfxValueText != null)
                {
                    _sfxValueText.text = Mathf.RoundToInt(GameSettings.SfxVolume * 100f) + "%";
                }

                if (_sensSlider != null) _sensSlider.SetValueWithoutNotify(GameSettings.MouseSensitivityScale);
                if (_sensValueText != null)
                {
                    _sensValueText.text = GameSettings.MouseSensitivityScale.ToString("0.00") + "×";
                }

                if (_qualityValueText != null) _qualityValueText.text = GameSettings.CurrentQualityLabel;
                if (_shadowValueText != null) _shadowValueText.text = GameSettings.CurrentShadowLabel;
                if (_aaValueText != null) _aaValueText.text = GameSettings.CurrentAntiAliasingLabel;
                if (_displayModeValueText != null) _displayModeValueText.text = GameSettings.CurrentDisplayModeLabel;
                if (_resolutionValueText != null) _resolutionValueText.text = GameSettings.CurrentResolutionLabel;
                if (_fpsCapValueText != null) _fpsCapValueText.text = GameSettings.CurrentFpsCapLabel;

                ApplyToggleVisual(_postProcFill, _postProcText, GameSettings.PostProcessingEnabled,
                    onLabel: "● ON", offLabel: "○ OFF",
                    onColor: NyangrakUIKit.JadeMint, offColor: ToggleOffColor);

                ApplyToggleVisual(_vsyncFill, _vsyncText, GameSettings.VSyncEnabled,
                    onLabel: "● ON", offLabel: "○ OFF",
                    onColor: NyangrakUIKit.JadeMint, offColor: ToggleOffColor);
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private void RefreshContextButtons()
        {
            bool fromTitle = _gm != null && _gm.StateBeforePause == GameState.Title;
            string pauseKey = GetPauseKeyLabel();

            if (_modeTagText != null)
            {
                _modeTagText.text = fromTitle ? "SYSTEM // OPTIONS" : "SYSTEM // PAUSE";
            }

            if (_resumeButtonText != null)
            {
                _resumeButtonText.text = fromTitle ? $"닫기 [{pauseKey}]" : $"계속하기 [{pauseKey}]";
            }

            if (_restartButton != null)
            {
                _restartButton.interactable = !fromTitle;
            }
        }

        private static void ApplyToggleVisual(
            Image fill,
            Text label,
            bool isOn,
            string onLabel,
            string offLabel,
            Color onColor,
            Color offColor)
        {
            if (fill != null) fill.color = isOn ? onColor : offColor;
            if (label != null)
            {
                label.text = isOn ? onLabel : offLabel;
                label.color = isOn && onColor == NyangrakUIKit.JadeMint
                    ? NyangrakUIKit.InkBlack
                    : NyangrakUIKit.PaperCream;
            }
        }

        private void OnMasterVolumeChanged(float value)
        {
            if (_suppressCallbacks) return;
            GameSettings.SetMasterVolume(value);
            PlayPreviewTick();
        }

        private void OnSfxVolumeChanged(float value)
        {
            if (_suppressCallbacks) return;
            GameSettings.SetSfxVolume(value);
            PlayPreviewTick();
        }

        private void OnMuteToggleClicked()
        {
            GameSettings.SetMuted(!GameSettings.IsMuted);
            if (!GameSettings.IsMuted) PlayPreviewTick();
        }

        private void OnSensitivityChanged(float value)
        {
            if (_suppressCallbacks) return;
            GameSettings.SetMouseSensitivityScale(value);
        }

        private void StepWithSound(System.Action action)
        {
            action?.Invoke();
            PlayPreviewTick();
        }

        private void PlayPreviewTick()
        {
            if (Time.unscaledTime - _lastSfxPreviewTime < sfxPreviewCooldown) return;
            _lastSfxPreviewTime = Time.unscaledTime;
            SoundManager.Instance?.PlayUiHover();
        }

        private void OnResumeClicked()
        {
            if (_gm == null) _gm = GameManager.Instance;
            _gm?.CloseOptions();
        }

        private void OnRestartClicked()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;
            SoundManager.Instance?.PlayShopClose();
            _gm.RestartGame();
        }

        private void OnResetDefaultsClicked()
        {
            GameSettings.ResetToDefaults();
            SoundManager.Instance?.PlayShopBuy();
            ShowToast("모든 설정을 기본값으로 복원했습니다.");
        }

        private void OnQuitClicked()
        {
            if (!_quitArmed)
            {
                _quitArmed = true;
                _quitArmTimer = quitConfirmTimeout;
                if (_quitButtonText != null) _quitButtonText.text = "정말 종료?";
                if (_quitButtonFill != null) _quitButtonFill.color = new Color(0.75f, 0.08f, 0.14f, 1f);
                SoundManager.Instance?.PlayUiDeny();
                ShowToast("한 번 더 클릭하면 게임이 종료됩니다.");
                return;
            }

            if (_gm == null) _gm = GameManager.Instance;
            if (_gm != null)
            {
                _gm.QuitGame();
            }
            else
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private void DisarmQuitConfirm()
        {
            _quitArmed = false;
            _quitArmTimer = 0f;
            if (_quitButtonText != null) _quitButtonText.text = "게임 종료";
            if (_quitButtonFill != null) _quitButtonFill.color = NyangrakUIKit.AlleyCrimson;
        }

        private void ShowToast(string message)
        {
            if (_toastText == null || _toastCg == null) return;
            _toastText.text = message;
            _toastTimer = toastDuration;
            _toastCg.alpha = 1f;
        }

        private static void SetLeftTop(RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(width, height);
        }

        private static void SetLeftMiddle(RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(width, height);
        }
    }
}
