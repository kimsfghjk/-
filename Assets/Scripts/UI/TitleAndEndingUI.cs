using UnityEngine;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// 타이틀 / 클리어 / 게임오버 화면을 GameManager 상태에 맞춰 전환한다.
    /// 네오서울 스트리트 코믹 스타일(페르소나5 · 하이파이 러시 · 스트리트 파이터6)로
    /// Awake에서 한 번만 다시 그린다. 기존 직렬화 필드는 그대로 유지한다.
    /// </summary>
    public class TitleAndEndingUI : MonoBehaviour
    {
        [Header("Title")]
        public GameObject titlePanel;
        public Button startButton;

        [Header("Victory")]
        public GameObject victoryPanel;
        public Text victoryStatsText;
        public Button victoryRestartButton;

        [Header("Game Over")]
        public GameObject gameOverPanel;
        public Button gameOverRestartButton;

        [Header("Style")]
        public Color victoryAccent = new Color(1f, 0.84f, 0.35f);
        public float statsCountUpDuration = 0.9f;

        private GameManager _gm;
        private bool _subscribed;

        private NyangrakUIKit.UIPanelTarget _titleTarget;
        private NyangrakUIKit.UIPanelTarget _victoryTarget;
        private NyangrakUIKit.UIPanelTarget _gameOverTarget;

        private float _statsTimer;
        private float _victoryTime;
        private int _victoryCaps;
        private int _victoryAllies;
        private int _victoryKills;

        // ── 네오서울 스타일 런타임 참조 ──
        private bool _styled;
        private float _uiTime;

        private RectTransform _titleSticker;
        private Vector2 _titleStickerBase;
        private RectTransform _titleCtaWrap;
        private Vector2 _titleCtaBase;
        private Image _titleCtaGlow;

        private RectTransform _titleSlabRt;
        private RectTransform _titleContentRt;
        private RectTransform _titleTapeTopRt;
        private RectTransform _titleTapeBottomRt;
        private Vector2 _lastPanelSize;
        private float _shearShift;
        private float _titleContentTopPad = 66f;

        private const float TitleSlabSkew = -0.11f;
        private const float TitleSlabFallbackWidth = 820f;
        private const float TitleContentDesignWidth = 646f;
        private const float TitleContentDesignHeight = 900f;

        private RectTransform _victorySplash;
        private RectTransform _gameOverSplash;
        private float _victoryPop = 1f;
        private float _gameOverPop = 1f;

        private Text _statTimeValue;
        private Text _statCapsValue;
        private Text _statAllyValue;
        private Text _statKillValue;

        private void Awake()
        {
            CachePanels();
            BuildNeoSeoulScreens();
            ApplyFonts();
        }

        private void Start()
        {
            _gm = GameManager.Instance;

            RegisterButtonListeners();

            Subscribe();

            if (_gm != null)
            {
                ApplyState(_gm.CurrentState);
            }
            else
            {
                // GameManager가 아직 없다면 타이틀만 보여준다.
                _titleTarget.Set(true);
                _victoryTarget.Set(false);
                _gameOverTarget.Set(false);
            }
        }

        private void RegisterButtonListeners()
        {
            if (startButton != null)
            {
                startButton.onClick.RemoveListener(OnStartClicked);
                startButton.onClick.AddListener(OnStartClicked);
            }

            if (victoryRestartButton != null)
            {
                victoryRestartButton.onClick.RemoveListener(OnRestartClicked);
                victoryRestartButton.onClick.AddListener(OnRestartClicked);
            }

            if (gameOverRestartButton != null)
            {
                gameOverRestartButton.onClick.RemoveListener(OnRestartClicked);
                gameOverRestartButton.onClick.AddListener(OnRestartClicked);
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

            if (startButton != null) startButton.onClick.RemoveListener(OnStartClicked);
            if (victoryRestartButton != null) victoryRestartButton.onClick.RemoveListener(OnRestartClicked);
            if (gameOverRestartButton != null) gameOverRestartButton.onClick.RemoveListener(OnRestartClicked);
        }

        // ──────────────────────────────────────────────
        // 초기화
        // ──────────────────────────────────────────────

        private void ApplyFonts()
        {
            Font font = FontHelper.GetKoreanFont();
            if (font == null) return;

            AssignFonts(GetComponentsInChildren<Text>(true), font);

            if (titlePanel != null && titlePanel != gameObject && !titlePanel.transform.IsChildOf(transform))
            {
                AssignFonts(titlePanel.GetComponentsInChildren<Text>(true), font);
            }

            if (victoryPanel != null && victoryPanel != gameObject && !victoryPanel.transform.IsChildOf(transform))
            {
                AssignFonts(victoryPanel.GetComponentsInChildren<Text>(true), font);
            }

            if (gameOverPanel != null && gameOverPanel != gameObject && !gameOverPanel.transform.IsChildOf(transform))
            {
                AssignFonts(gameOverPanel.GetComponentsInChildren<Text>(true), font);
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

        private void CachePanels()
        {
            _titleTarget = new NyangrakUIKit.UIPanelTarget(titlePanel, transform);
            _victoryTarget = new NyangrakUIKit.UIPanelTarget(victoryPanel, transform);
            _gameOverTarget = new NyangrakUIKit.UIPanelTarget(gameOverPanel, transform);
        }

        private void Subscribe()
        {
            if (_subscribed) return;

            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            _gm.OnStateChanged += ApplyState;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;

            if (_gm != null)
            {
                _gm.OnStateChanged -= ApplyState;
            }

            _subscribed = false;
        }

        // ──────────────────────────────────────────────
        // 상태 전환
        // ──────────────────────────────────────────────

        private void ApplyState(GameState state)
        {
            _titleTarget.Set(state == GameState.Title);
            _victoryTarget.Set(state == GameState.Victory);
            _gameOverTarget.Set(state == GameState.GameOver);

            if (state == GameState.Victory)
            {
                PrepareVictoryStats();
            }

            if (state == GameState.GameOver)
            {
                _gameOverPop = 0f;
            }
        }

        // ──────────────────────────────────────────────
        // 네오서울 타이틀 / 엔딩 빌드
        // ──────────────────────────────────────────────

        /// <summary>구간 수 단일 진실원: GameManager가 있으면 실제 값을, 없으면 설정 기본값을 쓴다.</summary>
        private static int GetTotalZones()
        {
            return GameManager.Instance != null
                ? GameManager.Instance.TotalZones
                : NyangrakGameplayRules.DefaultTotalZones;
        }

        private void BuildNeoSeoulScreens()
        {
            if (_styled) return;
            _styled = true;

            BuildTitleScreen();
            BuildVictoryScreen();
            BuildGameOverScreen();
        }

        private static void HideLegacyChildren(GameObject panel)
        {
            if (panel == null) return;
            Transform t = panel.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                GameObject child = t.GetChild(i).gameObject;
                if (child != null && child.activeSelf) child.SetActive(false);
            }
        }

        private void BuildTitleScreen()
        {
            if (titlePanel == null) return;

            HideLegacyChildren(titlePanel);

            RectTransform panelRt = titlePanel.transform as RectTransform;

            Image panelBg = titlePanel.GetComponent<Image>();
            if (panelBg == null) panelBg = titlePanel.AddComponent<Image>();
            panelBg.sprite = NyangrakUIKit.GetWhiteSprite();
            panelBg.type = Image.Type.Simple;
            // 오른쪽 56%의 라이브 3D 네온 골목이 비치도록 아주 옅은 틴트만 남긴다.
            panelBg.color = new Color(0.03f, 0.03f, 0.06f, 0.22f);
            panelBg.raycastTarget = true;

            if (panelRt == null) return;

            NyangrakUIKit.StretchFull(panelRt);

            // ── 왼쪽 대각선 잉크 슬래브 ──
            RectTransform slab = NyangrakUIKit.CreateRect(panelRt, "NeoSeoul_TitleSlab");
            slab.anchorMin = new Vector2(0f, 0f);
            slab.anchorMax = new Vector2(0f, 1f);
            slab.pivot = new Vector2(0f, 0.5f);
            slab.sizeDelta = new Vector2(TitleSlabFallbackWidth, 0f);
            slab.anchoredPosition = Vector2.zero;
            _titleSlabRt = slab;

            Image slabFill = NyangrakUIKit.AddSolidImage(slab, new Color(0.09f, 0.10f, 0.145f, 0.94f));
            NyangrakUIKit.ApplySkew(slabFill, TitleSlabSkew);

            RectTransform halftone = NyangrakUIKit.CreateRect(slab, "HalftoneWash");
            NyangrakUIKit.StretchFull(halftone);
            Image halftoneImg = NyangrakUIKit.AddSolidImage(halftone, new Color(1f, 1f, 1f, 0.5f), NyangrakUIKit.GetHalftoneSprite());
            NyangrakUIKit.ApplySkew(halftoneImg, TitleSlabSkew);

            AddRightEdgeStripe(slab, "SlashOrange", 14f, 0f, NyangrakUIKit.StreetOrange);
            AddRightEdgeStripe(slab, "SlashYellow", 6f, 16f, NyangrakUIKit.HazardYellow);
            _titleTapeTopRt = AddCautionTape(slab, "TapeTop", true, false, 14f, 0f);
            _titleTapeBottomRt = AddCautionTape(slab, "TapeBottom", false, false, 14f, 0f);

            RectTransform content = NyangrakUIKit.CreateRect(slab, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(0f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.sizeDelta = new Vector2(TitleContentDesignWidth, TitleContentDesignHeight);
            content.anchoredPosition = new Vector2(78f, -66f);
            _titleContentRt = content;

            // 패널 실제 크기를 기준으로 슬래브 폭/시어 보정을 즉시 계산한다.
            RefreshTitleSlabLayout(true);

            // ── 상단 배지 행: 나비 스티커 + 장르 태그 ──
            RectTransform badgeRow = CreateTopRow(content, "BadgeRow", 122f, 94f);

            RectTransform sticker = NyangrakUIKit.CreatePortraitFrame(
                badgeRow, "NabiSticker", 122f, NyangrakResourcePaths.PortraitNabi, NyangrakUIKit.StreetOrange, out _);
            sticker.anchorMin = new Vector2(0f, 0.5f);
            sticker.anchorMax = new Vector2(0f, 0.5f);
            sticker.pivot = new Vector2(0.5f, 0.5f);
            sticker.anchoredPosition = new Vector2(61f, 0f);
            sticker.localRotation = Quaternion.Euler(0f, 0f, -4f);
            _titleSticker = sticker;
            _titleStickerBase = sticker.anchoredPosition;

            RectTransform genreTag = NyangrakUIKit.CreateComicBox(
                badgeRow, "GenreTag", new Vector2(492f, 40f),
                NyangrakUIKit.InkBlack, NyangrakUIKit.HazardYellow,
                -0.14f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            SetLeftTop(genreTag, 140f, -10f, 492f, 40f);
            Text genreText = NyangrakUIKit.CreateComicText(
                genreTag, "Label", "NEO-SEOUL ALLEY ACTION // 2026",
                15, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(genreText.rectTransform, 14f, 2f, 14f, 2f);

            Text genreSub = NyangrakUIKit.CreateComicText(
                badgeRow, "GenreSub", $"3D 뒷골목 {GetTotalZones()}구간 쿵푸 액션 · 2단 점프 & 벽달리기",
                14, FontStyle.Normal, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(genreSub.rectTransform, 146f, -62f, 500f, 26f);

            // ── 히어로 타이틀: 거대 냥락 + 테이프 배너 ──
            RectTransform heroBlock = CreateTopRow(content, "HeroTitleBlock", 170f, 256f);

            Text echo = NyangrakUIKit.CreateComicText(
                heroBlock, "TitleEcho", "냥락", 88, FontStyle.Bold,
                NyangrakUIKit.StreetOrange, TextAnchor.UpperLeft, true, false);
            SetLeftTop(echo.rectTransform, 9f, -9f, 420f, 112f);
            ThickenOutline(echo, 3.2f);

            Text hero = NyangrakUIKit.CreateComicText(
                heroBlock, "HeroTitle", "냥락", 88, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.UpperLeft, true, true);
            SetLeftTop(hero.rectTransform, 0f, 0f, 420f, 112f);
            ThickenOutline(hero, 3.4f);

            RectTransform banner = NyangrakUIKit.CreateComicBox(
                heroBlock, "TitleBanner", new Vector2(452f, 44f),
                NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack,
                -0.12f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            SetLeftTop(banner, 6f, -118f, 452f, 44f);
            Text bannerText = NyangrakUIKit.CreateComicText(
                banner, "Label", "실외기 뒷골목 · 골목대장 쟁탈전",
                22, FontStyle.Bold, NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(bannerText.rectTransform, 12f, 2f, 12f, 2f);

            // ── 조작 키캡 스트립 (2 x 3) ──
            RectTransform grid = CreateTopRow(content, "KeycapGrid", 146f, 472f);
            BuildKeycapGrid(grid);

            // ── 출격 CTA ──
            RectTransform ctaWrap = NyangrakUIKit.CreateRect(content, "CtaWrap");
            ctaWrap.anchorMin = new Vector2(0f, 1f);
            ctaWrap.anchorMax = new Vector2(0f, 1f);
            ctaWrap.pivot = new Vector2(0.5f, 0.5f);
            ctaWrap.sizeDelta = new Vector2(360f, 82f);
            ctaWrap.anchoredPosition = new Vector2(180f, -711f);
            _titleCtaWrap = ctaWrap;
            _titleCtaBase = ctaWrap.anchoredPosition;

            RectTransform glowRt = NyangrakUIKit.CreateRect(ctaWrap, "CtaGlow");
            NyangrakUIKit.StretchFull(glowRt, -10f, -10f, -10f, -10f);
            _titleCtaGlow = NyangrakUIKit.AddSolidImage(glowRt, new Color(1f, 0.83f, 0.17f, 0.22f));
            NyangrakUIKit.ApplySkew(_titleCtaGlow, -0.14f);

            Button cta = NyangrakUIKit.CreateComicButton(
                ctaWrap, "Btn_Start", new Vector2(360f, 82f),
                NyangrakUIKit.StreetOrange, NyangrakUIKit.PaperCream,
                "출격하기!  ▶", 32, -0.14f, out Text ctaLabel);
            if (ctaLabel != null) ThickenOutline(ctaLabel, 2.2f);

            RectTransform ctaRt = cta.transform as RectTransform;
            if (ctaRt != null)
            {
                ctaRt.anchorMin = new Vector2(0.5f, 0.5f);
                ctaRt.anchorMax = new Vector2(0.5f, 0.5f);
                ctaRt.pivot = new Vector2(0.5f, 0.5f);
                ctaRt.anchoredPosition = Vector2.zero;
            }
            startButton = cta;

            // ── 하단 팁 스트립 ──
            RectTransform tip = NyangrakUIKit.CreateComicBox(
                content, "TipStrip", new Vector2(646f, 56f),
                new Color(0.05f, 0.055f, 0.08f, 0.9f), NyangrakUIKit.InkBlack,
                -0.06f, 2.5f, new Vector2(4f, -4f), false,
                out _, out _);
            SetLeftTop(tip, 0f, -808f, 646f, 56f);
            Text tipText = NyangrakUIKit.CreateComicText(
                tip, "Label",
                $"<color=#FFD42B>TIP</color> // 2단 점프와 벽 달리기로 실외기 위 황금 병뚜껑을 챙기고, {GetTotalZones()}구간 뚱호까지 돌파하라!",
                15, FontStyle.Bold, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, false);
            NyangrakUIKit.StretchFull(tipText.rectTransform, 18f, 4f, 18f, 4f);
            tipText.horizontalOverflow = HorizontalWrapMode.Wrap;
            tipText.verticalOverflow = VerticalWrapMode.Truncate;
            tipText.resizeTextForBestFit = true;
            tipText.resizeTextMinSize = 10;
            tipText.resizeTextMaxSize = 15;
        }

        private void BuildKeycapGrid(RectTransform grid)
        {
            // 조작 안내 키 라벨은 InputActionAsset의 현재 바인딩 표시 문자열을 따라가고,
            // 에셋 조회 실패 시 NyangrakGameplayRules.KeyLabel* 상수로 폴백한다.
            string jumpLabel = NyangrakInput.GetDisplayLabel("Jump", NyangrakGameplayRules.KeyLabelJump);
            string dodgeLabel = NyangrakInput.GetDisplayLabel("Dodge", NyangrakGameplayRules.KeyLabelDodge);
            string flurryLabel = NyangrakInput.GetDisplayLabel("SkillFlurry", NyangrakGameplayRules.KeyLabelFlurry);
            string laserLabel = NyangrakInput.GetDisplayLabel("SkillLaser", NyangrakGameplayRules.KeyLabelLaser);
            string slamLabel = NyangrakInput.GetDisplayLabel("SkillSlam", NyangrakGameplayRules.KeyLabelSlam);
            string parryLabel = NyangrakInput.GetDisplayLabel("SkillParry", NyangrakGameplayRules.KeyLabelParry);
            string hurricaneLabel = NyangrakInput.GetDisplayLabel("SkillHurricane", NyangrakGameplayRules.KeyLabelHurricane);
            string ultimateLabel = NyangrakInput.GetDisplayLabel("SkillUltimate", NyangrakGameplayRules.KeyLabelUltimate);

            string[] icons =
            {
                "key_lmb", "key_rmb", "key_space",
                "key_shift", "key_q", "key_c"
            };
            string[] labels =
            {
                "좌클릭 : 냥권 4연타 (선풍각→촌경)",
                "우클릭 : 학권 비각 / 연계 쓸기",
                $"{jumpLabel} : 2단 점프 · 벽 달리기 · 벽 점프",
                $"{dodgeLabel} : 저스트 회피 (슬로우 반격)",
                $"{flurryLabel}·{laserLabel}·{slamLabel} : 난무 · 레이저 · 배치기",
                $"{parryLabel}·{hurricaneLabel}·{ultimateLabel} : 태극반격 · 용권각 · 냥떼습격"
            };

            for (int i = 0; i < labels.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;

                RectTransform chip = NyangrakUIKit.CreateComicBox(
                    grid, "KeyChip_" + i, new Vector2(310f, 42f),
                    NyangrakUIKit.AsphaltCard, NyangrakUIKit.InkBlack,
                    0f, 2.5f, new Vector2(3f, -3f), false,
                    out _, out _);
                chip.anchorMin = new Vector2(0f, 1f);
                chip.anchorMax = new Vector2(0f, 1f);
                chip.pivot = new Vector2(0.5f, 0.5f);
                chip.anchoredPosition = new Vector2(col * 326f + 155f, -(row * 52f + 21f));

                Image keyIcon = AddIcon(chip, "KeyIcon", icons[i], 26f, NyangrakUIKit.PaperCream);
                SetLeftMiddle(keyIcon.rectTransform, 10f, 0f, 26f, 26f);

                Text chipLabel = NyangrakUIKit.CreateComicText(
                    chip, "Label", labels[i], 14, FontStyle.Bold,
                    NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
                RectTransform labelRt = chipLabel.rectTransform;
                labelRt.anchorMin = Vector2.zero;
                labelRt.anchorMax = Vector2.one;
                labelRt.pivot = new Vector2(0.5f, 0.5f);
                labelRt.offsetMin = new Vector2(44f, 2f);
                labelRt.offsetMax = new Vector2(-8f, -2f);
            }
        }

        private void BuildVictoryScreen()
        {
            if (victoryPanel == null) return;

            HideLegacyChildren(victoryPanel);

            RectTransform panelRt = victoryPanel.transform as RectTransform;

            Image panelBg = victoryPanel.GetComponent<Image>();
            if (panelBg == null) panelBg = victoryPanel.AddComponent<Image>();
            panelBg.sprite = NyangrakUIKit.GetWhiteSprite();
            panelBg.type = Image.Type.Simple;
            panelBg.color = new Color(0.05f, 0.03f, 0.02f, 0.72f);
            panelBg.raycastTarget = true;

            if (panelRt == null) return;

            NyangrakUIKit.StretchFull(panelRt);

            RectTransform splash = NyangrakUIKit.CreateComicBox(
                panelRt, "NeoSeoul_VictorySplash", new Vector2(1420f, 540f),
                new Color(0.075f, 0.08f, 0.115f, 0.97f), NyangrakUIKit.InkBlack,
                -0.08f, 4f, new Vector2(10f, -10f), true,
                out _, out _);
            splash.anchorMin = new Vector2(0.5f, 0.5f);
            splash.anchorMax = new Vector2(0.5f, 0.5f);
            splash.pivot = new Vector2(0.5f, 0.5f);
            splash.anchoredPosition = new Vector2(0f, 12f);
            _victorySplash = splash;

            AddTapeOverlay(splash, "TapeTop", true, false, 1460f);
            AddTapeOverlay(splash, "TapeBottom", false, false, 1460f);

            RectTransform stamp = NyangrakUIKit.CreatePortraitFrame(
                splash, "WinnerStamp", 150f, NyangrakResourcePaths.PortraitNabi, NyangrakUIKit.HazardYellow, out _);
            stamp.anchorMin = new Vector2(0f, 0.5f);
            stamp.anchorMax = new Vector2(0f, 0.5f);
            stamp.pivot = new Vector2(0.5f, 0.5f);
            stamp.anchoredPosition = new Vector2(118f, -18f);
            stamp.localRotation = Quaternion.Euler(0f, 0f, -4f);

            Image crown = AddIcon(splash, "CrownSticker", "icon_crown", 48f, NyangrakUIKit.HazardYellow);
            RectTransform crownRt = crown.rectTransform;
            crownRt.anchorMin = new Vector2(0f, 0.5f);
            crownRt.anchorMax = new Vector2(0f, 0.5f);
            crownRt.pivot = new Vector2(0.5f, 0.5f);
            crownRt.sizeDelta = new Vector2(48f, 48f);
            crownRt.anchoredPosition = new Vector2(178f, 62f);
            crownRt.localRotation = Quaternion.Euler(0f, 0f, 10f);

            RectTransform content = NyangrakUIKit.CreateRect(splash, "Content");
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 0.5f);
            content.offsetMin = new Vector2(232f, 42f);
            content.offsetMax = new Vector2(-70f, -42f);

            RectTransform kingTag = NyangrakUIKit.CreateComicBox(
                content, "KingTag", new Vector2(300f, 36f),
                NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack,
                -0.12f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            SetLeftTop(kingTag, 0f, 0f, 300f, 36f);
            Text kingText = NyangrakUIKit.CreateComicText(
                kingTag, "Label", "★ NEW ALLEY KING ★",
                16, FontStyle.Bold, NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(kingText.rectTransform, 10f, 2f, 10f, 2f);

            Text headline = NyangrakUIKit.CreateComicText(
                content, "Headline", "새로운 골목대장 등극!",
                52, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleLeft, true, true);
            SetLeftTop(headline.rectTransform, 0f, -46f, 1040f, 64f);
            ThickenOutline(headline, 2.6f);

            Text subtitle = NyangrakUIKit.CreateComicText(
                content, "Subtitle", "뚱호가 백기를 들고 항복했다! 실외기 뒷골목은 이제 나비의 것!",
                20, FontStyle.Normal, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(subtitle.rectTransform, 2f, -118f, 1080f, 30f);

            RectTransform statRow = NyangrakUIKit.CreateRect(content, "StatRow");
            statRow.anchorMin = new Vector2(0f, 1f);
            statRow.anchorMax = new Vector2(1f, 1f);
            statRow.pivot = new Vector2(0.5f, 1f);
            statRow.sizeDelta = new Vector2(0f, 112f);
            statRow.anchoredPosition = new Vector2(0f, -166f);

            BuildStatCard(statRow, "StatTime", 0f, NyangrakUIKit.StreetOrange, null, "클리어 시간", out _statTimeValue);
            BuildStatCard(statRow, "StatCaps", 258f, NyangrakUIKit.HazardYellow, "icon_caps", "남은 병뚜껑", out _statCapsValue);
            BuildStatCard(statRow, "StatKill", 516f, NyangrakUIKit.AlleyCrimson, "icon_skull", "처치한 적", out _statKillValue);
            BuildStatCard(statRow, "StatAlly", 774f, NyangrakUIKit.NeonCyan, "icon_swarm", "냥떼 부하", out _statAllyValue);

            Button restart = NyangrakUIKit.CreateComicButton(
                content, "Btn_VictoryRestart", new Vector2(320f, 74f),
                NyangrakUIKit.StreetOrange, NyangrakUIKit.PaperCream,
                "다시 플레이  ▶", 28, -0.14f, out Text restartLabel);
            if (restartLabel != null) ThickenOutline(restartLabel, 2.2f);

            RectTransform restartRt = restart.transform as RectTransform;
            if (restartRt != null)
            {
                SetLeftTop(restartRt, 2f, -306f, 320f, 74f);
            }
            victoryRestartButton = restart;
        }

        private void BuildStatCard(
            RectTransform parent, string name, float x, Color accent,
            string iconName, string label, out Text valueText)
        {
            RectTransform card = NyangrakUIKit.CreateComicBox(
                parent, name, new Vector2(240f, 112f),
                NyangrakUIKit.AsphaltCard, NyangrakUIKit.InkBlack,
                -0.10f, 3f, new Vector2(5f, -5f), true,
                out _, out _);
            SetLeftTop(card, x, 0f, 240f, 112f);

            RectTransform accentBar = NyangrakUIKit.CreateRect(card, "AccentBar");
            accentBar.anchorMin = new Vector2(0f, 1f);
            accentBar.anchorMax = new Vector2(1f, 1f);
            accentBar.pivot = new Vector2(0.5f, 1f);
            accentBar.sizeDelta = new Vector2(-10f, 6f);
            accentBar.anchoredPosition = new Vector2(0f, -7f);
            Image barImg = NyangrakUIKit.AddSolidImage(accentBar, accent);
            NyangrakUIKit.ApplySkew(barImg, -0.10f);

            if (!string.IsNullOrEmpty(iconName))
            {
                Image icon = AddIcon(card, "Icon", iconName, 28f, accent);
                SetLeftTop(icon.rectTransform, 18f, -24f, 28f, 28f);
            }

            float labelX = string.IsNullOrEmpty(iconName) ? 18f : 56f;
            float labelWidth = string.IsNullOrEmpty(iconName) ? 200f : 168f;
            Text labelText = NyangrakUIKit.CreateComicText(
                card, "Label", label, 14, FontStyle.Bold,
                NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, false);
            SetLeftTop(labelText.rectTransform, labelX, -24f, labelWidth, 28f);

            valueText = NyangrakUIKit.CreateComicText(
                card, "Value", "-", 30, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, true);
            SetLeftTop(valueText.rectTransform, 18f, -56f, 206f, 44f);
        }

        private void BuildGameOverScreen()
        {
            if (gameOverPanel == null) return;

            HideLegacyChildren(gameOverPanel);

            RectTransform panelRt = gameOverPanel.transform as RectTransform;

            Image panelBg = gameOverPanel.GetComponent<Image>();
            if (panelBg == null) panelBg = gameOverPanel.AddComponent<Image>();
            panelBg.sprite = NyangrakUIKit.GetWhiteSprite();
            panelBg.type = Image.Type.Simple;
            panelBg.color = new Color(0.08f, 0.015f, 0.025f, 0.78f);
            panelBg.raycastTarget = true;

            if (panelRt == null) return;

            NyangrakUIKit.StretchFull(panelRt);

            RectTransform splash = NyangrakUIKit.CreateComicBox(
                panelRt, "NeoSeoul_GameOverSplash", new Vector2(1080f, 440f),
                new Color(0.09f, 0.045f, 0.06f, 0.97f), NyangrakUIKit.InkBlack,
                -0.08f, 4f, new Vector2(10f, -10f), true,
                out _, out _);
            splash.anchorMin = new Vector2(0.5f, 0.5f);
            splash.anchorMax = new Vector2(0.5f, 0.5f);
            splash.pivot = new Vector2(0.5f, 0.5f);
            splash.anchoredPosition = Vector2.zero;
            _gameOverSplash = splash;

            AddTapeOverlay(splash, "TapeTop", true, true, 1120f);
            AddTapeOverlay(splash, "TapeBottom", false, true, 1120f);

            RectTransform content = NyangrakUIKit.CreateRect(splash, "Content");
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 0.5f);
            content.offsetMin = new Vector2(48f, 46f);
            content.offsetMax = new Vector2(-48f, -46f);

            RectTransform skullPlate = NyangrakUIKit.CreateComicBox(
                content, "SkullPlate", new Vector2(58f, 58f),
                NyangrakUIKit.AlleyCrimson, NyangrakUIKit.InkBlack,
                0f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            SetLeftTop(skullPlate, 0f, 0f, 58f, 58f);
            Image skull = AddIcon(skullPlate, "Skull", "icon_skull", 38f, NyangrakUIKit.PaperCream);
            RectTransform skullRt = skull.rectTransform;
            skullRt.anchorMin = new Vector2(0.5f, 0.5f);
            skullRt.anchorMax = new Vector2(0.5f, 0.5f);
            skullRt.pivot = new Vector2(0.5f, 0.5f);
            skullRt.sizeDelta = new Vector2(38f, 38f);
            skullRt.anchoredPosition = Vector2.zero;

            RectTransform koTag = NyangrakUIKit.CreateComicBox(
                content, "KoTag", new Vector2(288f, 40f),
                NyangrakUIKit.AlleyCrimson, NyangrakUIKit.InkBlack,
                -0.12f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            SetLeftTop(koTag, 74f, -9f, 288f, 40f);
            Text koText = NyangrakUIKit.CreateComicText(
                koTag, "Label", "K.O. // KNOCKED OUT",
                17, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(koText.rectTransform, 12f, 2f, 12f, 2f);

            Text headline = NyangrakUIKit.CreateComicText(
                content, "Headline", "골목에서 쫓겨났다...",
                54, FontStyle.Bold, NyangrakUIKit.AlleyCrimson, TextAnchor.MiddleLeft, true, true);
            SetLeftTop(headline.rectTransform, 0f, -76f, 900f, 68f);
            ThickenOutline(headline, 2.6f);

            Text advice = NyangrakUIKit.CreateComicText(
                content, "Advice", "양말이 암시장에서 북어포 몽둥이와 참치캔을 챙겨 다시 도전하자!",
                20, FontStyle.Normal, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(advice.rectTransform, 2f, -150f, 960f, 30f);

            Button retry = NyangrakUIKit.CreateComicButton(
                content, "Btn_Retry", new Vector2(320f, 74f),
                NyangrakUIKit.AlleyCrimson, NyangrakUIKit.PaperCream,
                "다시 도전  ▶", 28, -0.14f, out Text retryLabel);
            if (retryLabel != null) ThickenOutline(retryLabel, 2.2f);

            RectTransform retryRt = retry.transform as RectTransform;
            if (retryRt != null)
            {
                SetLeftTop(retryRt, 2f, -206f, 320f, 74f);
            }
            gameOverRestartButton = retry;
        }

        // ──────────────────────────────────────────────
        // 스트리트 코믹 빌더 헬퍼
        // ──────────────────────────────────────────────

        /// <summary>
        /// 패널 크기(4:3 · 16:9 · 21:9)에 맞춰 타이틀 슬래브 폭과 시어 보정값을 다시 계산한다.
        /// 슬래브는 화면 왼쪽에 붙어 있고 콘텐츠는 그 안에서 고정 폭으로 배치되므로
        /// 어떤 종횡비에서도 잘림/빈틈이 생기지 않는다.
        /// </summary>
        private void RefreshTitleSlabLayout(bool force = false)
        {
            if (_titleSlabRt == null) return;

            RectTransform panelRt = titlePanel != null ? titlePanel.transform as RectTransform : null;
            if (panelRt == null) return;

            Vector2 panelSize = panelRt.rect.size;
            if (panelSize.x < 1f || panelSize.y < 1f) return;

            if (!force &&
                Mathf.Abs(panelSize.x - _lastPanelSize.x) < 0.5f &&
                Mathf.Abs(panelSize.y - _lastPanelSize.y) < 0.5f)
            {
                return;
            }

            _lastPanelSize = panelSize;

            // skewX = -0.11 → 상/하단 모서리가 좌우로 밀리는 절대량.
            _shearShift = Mathf.Abs(panelSize.y * 0.5f * TitleSlabSkew);

            // 상단 배지 행이 기울어진 슬래브 위쪽 모서리에 닿지 않도록 세로 여백을 확보한다.
            _titleContentTopPad = 66f + Mathf.Clamp(_shearShift - 40f, 0f, 40f);

            float slabWidth = Mathf.Clamp(panelSize.x * 0.52f, 680f, 900f);
            _titleSlabRt.sizeDelta = new Vector2(slabWidth, 0f);

            // 슬래브 왼쪽을 시어량만큼 화면 밖으로 밀면, 기울어진 하단 모서리가
            // 정확히 화면 왼쪽 끝(x=0)에 닿아 빈틈이 생기지 않는다.
            _titleSlabRt.anchoredPosition = new Vector2(-_shearShift, 0f);

            if (_titleContentRt != null)
            {
                // 콘텐츠는 디자인 기준 크기(646x900)를 유지한다. 화면이 작아지면(4:3) 슬래브 안에
                // 들어가도록 균일 스케일만 줄여 잘림 없이 표시한다.
                _titleContentRt.sizeDelta = new Vector2(TitleContentDesignWidth, TitleContentDesignHeight);
                _titleContentRt.anchoredPosition = new Vector2(_shearShift + 22f, -_titleContentTopPad);

                float availableWidth = Mathf.Max(1f, slabWidth - _shearShift * 2f - 40f);
                float availableHeight = Mathf.Max(1f, panelSize.y - _titleContentTopPad - 20f);
                float fitScale = Mathf.Min(1f, Mathf.Min(
                    availableWidth / TitleContentDesignWidth,
                    availableHeight / TitleContentDesignHeight));
                _titleContentRt.localScale = new Vector3(fitScale, fitScale, 1f);
            }

            // 상/하단 테이프는 시어 이동량만큼 x를 보정해 슬래브의 기울어진 모서리에 맞춘다.
            if (_titleTapeTopRt != null)
            {
                _titleTapeTopRt.anchoredPosition = new Vector2(-_shearShift, 0f);
            }
            if (_titleTapeBottomRt != null)
            {
                _titleTapeBottomRt.anchoredPosition = new Vector2(_shearShift, 0f);
            }
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_titleSlabRt == null) return;
            RefreshTitleSlabLayout(false);
        }

        private static RectTransform CreateTopRow(RectTransform parent, string name, float height, float topOffset)
        {
            RectTransform rt = NyangrakUIKit.CreateRect(parent, name);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(0f, height);
            rt.anchoredPosition = new Vector2(0f, -topOffset);
            return rt;
        }

        private static void SetLeftTop(RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(x, y);
        }

        private static void SetLeftMiddle(RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(x, y);
        }

        private static Image AddIcon(Transform parent, string name, string iconName, float size, Color tint)
        {
            RectTransform rt = NyangrakUIKit.CreateRect(parent, name);
            rt.sizeDelta = new Vector2(size, size);
            Sprite sprite = NyangrakUIKit.LoadIcon(iconName);
            Image img = NyangrakUIKit.AddSolidImage(
                rt, tint, sprite != null ? sprite : NyangrakUIKit.GetWhiteSprite());
            img.preserveAspect = true;
            return img;
        }

        private static void ThickenOutline(Text text, float distance)
        {
            if (text == null) return;
            Outline outline = text.GetComponent<Outline>();
            if (outline != null) outline.effectDistance = new Vector2(distance, -distance);
        }

        private static void AddRightEdgeStripe(RectTransform slab, string name, float width, float inset, Color color)
        {
            RectTransform rt = NyangrakUIKit.CreateRect(slab, name);
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(width, 0f);
            rt.anchoredPosition = new Vector2(-inset, 0f);
            Image img = NyangrakUIKit.AddSolidImage(rt, color);
            NyangrakUIKit.ApplySkew(img, -0.11f);
        }

        /// <summary>슬래브 상/하단에 14px 경고 테이프를 붙인다. 시어(shear)만큼 x를 보정해 모서리에 맞춘다.</summary>
        private static RectTransform AddCautionTape(
            RectTransform parent, string name, bool top, bool crimson, float thickness, float xShift)
        {
            RectTransform rt = NyangrakUIKit.CreateRect(parent, name);
            rt.anchorMin = new Vector2(0f, top ? 1f : 0f);
            rt.anchorMax = new Vector2(1f, top ? 1f : 0f);
            rt.pivot = new Vector2(0.5f, top ? 1f : 0f);
            rt.sizeDelta = new Vector2(0f, thickness);
            rt.anchoredPosition = new Vector2(xShift, 0f);

            Image img = NyangrakUIKit.AddSolidImage(
                rt, Color.white, NyangrakUIKit.GetHazardStripeSprite(crimson));
            img.type = Image.Type.Tiled;
            return rt;
        }

        /// <summary>스플래시 상/하단 모서리를 덮는 테이프. 패널보다 살짝 넓게 그려 시어진 모서리를 가린다.</summary>
        private static void AddTapeOverlay(
            RectTransform parent, string name, bool top, bool crimson, float width)
        {
            RectTransform rt = NyangrakUIKit.CreateRect(parent, name);
            rt.anchorMin = new Vector2(0.5f, top ? 1f : 0f);
            rt.anchorMax = new Vector2(0.5f, top ? 1f : 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, 14f);
            rt.anchoredPosition = Vector2.zero;

            Image img = NyangrakUIKit.AddSolidImage(
                rt, Color.white, NyangrakUIKit.GetHazardStripeSprite(crimson));
            img.type = Image.Type.Tiled;
        }

        // ──────────────────────────────────────────────
        // 클리어 화면
        // ──────────────────────────────────────────────

        private void PrepareVictoryStats()
        {
            if (_gm == null) _gm = GameManager.Instance;

            _victoryTime = _gm != null ? _gm.ElapsedPlayTime : 0f;
            _victoryCaps = _gm != null ? _gm.BottleCaps : 0;
            _victoryAllies = _gm != null ? _gm.AllyCount : 0;
            _victoryKills = _gm != null ? _gm.TotalEnemiesDefeated : 0;

            _statsTimer = 0f;
            _victoryPop = 0f;

            // 패널이 보이는 상태라면 0부터 카운트업, 아니면 최종 값을 바로 표시한다.
            bool visible = _victoryTarget != null && _victoryTarget.IsVisible;
            WriteVictoryStats(visible && statsCountUpDuration > 0.001f ? 0f : 1f);
        }

        private void Update()
        {
            // GameManager가 늦게 생성되는 경우 재시도.
            if (_gm == null)
            {
                _gm = GameManager.Instance;
                if (_gm != null)
                {
                    Subscribe();
                    ApplyState(_gm.CurrentState);
                }
            }

            // 해상도/종횡비 변경 감지 (OnRectTransformDimensionsChange가 누락되는 경우 대비)
            if (_titleSlabRt != null && titlePanel != null)
            {
                RectTransform panelRt = titlePanel.transform as RectTransform;
                if (panelRt != null)
                {
                    Vector2 size = panelRt.rect.size;
                    if (Mathf.Abs(size.x - _lastPanelSize.x) >= 0.5f ||
                        Mathf.Abs(size.y - _lastPanelSize.y) >= 0.5f)
                    {
                        RefreshTitleSlabLayout(false);
                    }
                }
            }

            float dt = Time.unscaledDeltaTime;
            _uiTime += dt;

            UpdateTitleIdle();
            UpdateVictoryIdle(dt);
            UpdateGameOverIdle(dt);

            if (_victoryTarget == null || !_victoryTarget.IsVisible) return;
            if (_statsTimer >= statsCountUpDuration) return;

            _statsTimer += dt;
            float t = Mathf.Clamp01(_statsTimer / Mathf.Max(0.01f, statsCountUpDuration));
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            WriteVictoryStats(eased);
        }

        private void UpdateTitleIdle()
        {
            if (_titleTarget == null || !_titleTarget.IsVisible) return;

            if (_titleSticker != null)
            {
                float s = Mathf.Sin(_uiTime * 1.7f);
                _titleSticker.anchoredPosition = _titleStickerBase + new Vector2(0f, s * 4f);
                _titleSticker.localRotation = Quaternion.Euler(0f, 0f, -4f + s * 1.3f);
            }

            if (_titleCtaWrap != null)
            {
                float s = Mathf.Sin(_uiTime * 2.1f + 0.8f);
                _titleCtaWrap.anchoredPosition = _titleCtaBase + new Vector2(0f, s * 3.5f);

                if (_titleCtaGlow != null)
                {
                    Color glow = NyangrakUIKit.HazardYellow;
                    glow.a = 0.16f + 0.14f * (0.5f + 0.5f * s);
                    _titleCtaGlow.color = glow;
                }
            }
        }

        private void UpdateVictoryIdle(float dt)
        {
            if (_victorySplash == null) return;

            bool visible = _victoryTarget != null && _victoryTarget.IsVisible;
            if (!visible)
            {
                _victoryPop = 0f;
                if (_victorySplash.localScale != Vector3.one) _victorySplash.localScale = Vector3.one;
                return;
            }

            if (_victoryPop < 1f)
            {
                _victoryPop = Mathf.Min(1f, _victoryPop + dt / 0.28f);
                float eased = 1f - Mathf.Pow(1f - _victoryPop, 3f);
                float scale = Mathf.Lerp(1.055f, 1f, eased);
                _victorySplash.localScale = new Vector3(scale, scale, 1f);
            }
            else if (_victorySplash.localScale != Vector3.one)
            {
                _victorySplash.localScale = Vector3.one;
            }
        }

        private void UpdateGameOverIdle(float dt)
        {
            if (_gameOverSplash == null) return;

            bool visible = _gameOverTarget != null && _gameOverTarget.IsVisible;
            if (!visible)
            {
                _gameOverPop = 0f;
                if (_gameOverSplash.localScale != Vector3.one) _gameOverSplash.localScale = Vector3.one;
                return;
            }

            if (_gameOverPop < 1f)
            {
                _gameOverPop = Mathf.Min(1f, _gameOverPop + dt / 0.28f);
                float eased = 1f - Mathf.Pow(1f - _gameOverPop, 3f);
                float scale = Mathf.Lerp(1.055f, 1f, eased);
                _gameOverSplash.localScale = new Vector3(scale, scale, 1f);
            }
            else if (_gameOverSplash.localScale != Vector3.one)
            {
                _gameOverSplash.localScale = Vector3.one;
            }
        }

        /// <summary>progress 0~1 비율로 4개의 스탯 카드를 카운트업 한다.</summary>
        private void WriteVictoryStats(float progress)
        {
            float displayed = _victoryTime * progress;
            int caps = Mathf.RoundToInt(_victoryCaps * progress);
            int allies = Mathf.RoundToInt(_victoryAllies * progress);
            int kills = Mathf.RoundToInt(_victoryKills * progress);

            bool hasNeoStatCards = _statTimeValue != null || _statCapsValue != null ||
                                   _statKillValue != null || _statAllyValue != null;

            if (_statTimeValue != null) _statTimeValue.text = FormatClock(displayed);
            if (_statCapsValue != null) _statCapsValue.text = caps + "개";
            if (_statKillValue != null) _statKillValue.text = kills + "마리";
            if (_statAllyValue != null) _statAllyValue.text = allies + "마리";

            // 네오서울 카드가 표시 중이면 숨겨진 레거시 텍스트는 매 프레임 갱신하지 않는다.
            if (!hasNeoStatCards && victoryStatsText != null)
            {
                victoryStatsText.text =
                    "골목대장 등극!\n클리어 " + FormatClock(displayed) +
                    " · 병뚜껑 " + caps + "개 · 처치 " + kills + "마리 · 부하 " + allies + "마리";
                victoryStatsText.color = Color.Lerp(Color.white, victoryAccent, 0.35f);
            }
        }

        private static string FormatClock(float seconds)
        {
            if (seconds < 0f) seconds = 0f;
            int totalTenths = Mathf.RoundToInt(seconds * 10f);
            int minutes = totalTenths / 600;
            int tenths = totalTenths % 600;
            return string.Format("{0:00}:{1:00.0}", minutes, tenths / 10f);
        }

        // ──────────────────────────────────────────────
        // 버튼 콜백
        // ──────────────────────────────────────────────

        private void OnStartClicked()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null)
            {
                Debug.LogWarning("[TitleAndEndingUI] GameManager.Instance가 없어 게임을 시작할 수 없습니다.");
                return;
            }

            _gm.StartGame();
        }

        private void OnRestartClicked()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null)
            {
                Debug.LogWarning("[TitleAndEndingUI] GameManager.Instance가 없어 재시작할 수 없습니다.");
                return;
            }

            _gm.RestartGame();
        }
    }
}
