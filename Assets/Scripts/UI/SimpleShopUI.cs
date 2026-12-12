using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// 암거래상 '양말이'의 네오서울 스트리트-코믹 암시장 대시보드 UI.
    /// 반응형 2컬럼 레이아웃, 호버/키보드 포커스, 지갑 잔액 프리뷰, 스태거 오픈 연출,
    /// 구매 축하 스탬프/토스트, 구매 불가 쉐이크/거절 피드백을 제공한다.
    /// </summary>
    public class SimpleShopUI : MonoBehaviour
    {
        [Header("Panel")]
        public GameObject shopPanel;

        [Header("Balance")]
        public Text bottleCapBalanceText;

        [Header("Products")]
        public Button pollockButton;
        public Text pollockButtonText;
        public Button allyButton;
        public Text allyButtonText;
        public Button tunaButton;
        public Text tunaButtonText;

        [Header("Close")]
        public Button closeButton;

        [Header("Data Asset (단일 진실원)")]
        /// <summary>상점 메타·가격·아이콘·임계값을 담은 데이터 에셋. null이면 ShopCatalogAsset.Load()로 자동 로드한다.</summary>
        [SerializeField] private ShopCatalogAsset catalogAsset;

        [Header("Prices")]
        public int pollockPrice = NyangrakGameplayRules.DefaultPollockPrice;
        public int allyPrice = NyangrakGameplayRules.DefaultAllyPrice;
        public int tunaPrice = NyangrakGameplayRules.DefaultTunaPrice;

        private const float DesignWidth = 1080f;
        private const float DesignHeight = 670f;

        // 데이터 에셋 로드 실패 시에만 사용하는 폴백 상수 (실제 값의 단일 진실원은 ShopCatalogAsset 에셋).
        private const int FallbackOutpostMarketZoneThreshold = 4;
        private const float FallbackTunaRecommendHpRatio = 0.80f;
        private const float FallbackHighHpColorRatio = 0.60f;
        private const float FallbackMidHpColorRatio = 0.30f;
        private const string FallbackShopTitle = "양말이의 뒷골목 암시장";
        private const string FallbackMerchantName = "암거래상 양말이";
        private const string DialogIdle = "어이 나비, 오늘 물건 기가 막히다냥~ 골라봐라냥!";

        private static readonly Color DimTargetColor = new Color(0.03f, 0.035f, 0.06f, 0.78f);
        private static readonly Color CardBrightFill = new Color(0.135f, 0.148f, 0.215f, 0.97f);
        private static readonly Color CardDimFill = new Color(0.095f, 0.10f, 0.14f, 0.94f);
        private static readonly Color CardOwnedFill = new Color(0.095f, 0.16f, 0.155f, 0.97f);
        private static readonly Color UnaffordablePillFill = new Color(0.20f, 0.08f, 0.11f, 0.98f);
        private static readonly Color MutedSlotColor = new Color(0.16f, 0.18f, 0.24f, 1f);

        private GameManager _gm;
        private bool _subscribed;
        private NyangrakUIKit.UIPanelTarget _panelTarget;
        private bool _refreshQueued;
        private int _openedFrame = -1;

        private bool _styled;
        private RectTransform _panelRt;
        private Image _dimImage;
        private Button _backdropButton;
        private Button _topCloseButton;
        private RectTransform _cardRoot;

        private float _openElapsed = 1f;
        private bool _wasOpen;
        private Vector2 _lastPanelSize = new Vector2(-1f, -1f);
        private float _cachedFitScale = 1f;

        // ── 상인 & 말풍선 ──
        private RectTransform _yangmalPortraitRt;
        private float _yangmalBounceT;
        private float _yangmalShakeT;
        private RectTransform _speechBubbleRt;
        private Text _dialogText;
        private float _dialogTimer;
        private float _bubblePopT;
        private bool _showingIdleGreeting = true;
        private string _lastDialogLine = string.Empty;
        private Text _shopTagText;

        // ── 지갑 & 잔액 프리뷰 & 소비 팝업 ──
        private RectTransform _walletBadge;
        private float _walletPunch;
        private float _displayCapsFloat;
        private int _targetCaps;
        private int _lastDisplayedCaps = -1;

        private Image _balancePreviewFill;
        private Image _balancePreviewBorder;
        private Text _balancePreviewText;

        private RectTransform _spendPopupRt;
        private CanvasGroup _spendPopupCg;
        private Text _spendPopupText;
        private float _spendPopupT;
        private Vector2 _spendPopupBasePos;

        // ── 나비 전력 요약 카드 ──
        private Image _loadoutHpFill;
        private Text _loadoutHpText;
        private Text _loadoutWeaponText;
        private Text _loadoutAllyText;
        private Text _loadoutTunaText;
        private Image[] _loadoutAllyPips;
        private float _lastShownHp = -1f;
        private float _lastShownMaxHp = -1f;

        // ── 상점 내부 토스트 리본 ──
        private RectTransform _toastRt;
        private CanvasGroup _toastCg;
        private Text _toastText;
        private float _toastTimer;

        // ── 3종 상품 카드 ──
        private sealed class ShopItemVisual
        {
            public int index;
            public Color accent;
            public RectTransform root;
            public Vector2 basePos;
            public CanvasGroup canvasGroup;
            public Image borderImg;
            public Image fillImg;
            public Image iconImg;
            public Text nameText;
            public Text perkText;
            public Text statusHintText;
            public RectTransform badgeChipRt;
            public Image badgeChipFill;
            public Text badgeChipText;
            public Image priceFill;
            public Image priceIcon;
            public Text priceText;
            public Text subPriceText;
            public Image[] squadBars;
            public Image flashOverlay;
            public RectTransform stampRt;
            public CanvasGroup stampCg;

            public float focusBlend;
            public float shakeT;
            public float denyFlashT;
            public float bumpT;
            public float buyFlashT;
            public float stampT;

            public bool owned;
            public bool maxed;
            public bool affordable;
            public int price;
        }

        private ShopItemVisual[] _cards;
        private ShopItemDefinition[] _itemDefs;
        private int _selectedIndex;

        private sealed class ShopCardHoverRelay : MonoBehaviour, IPointerEnterHandler
        {
            private SimpleShopUI _owner;
            private int _index;

            public void Init(SimpleShopUI owner, int index)
            {
                _owner = owner;
                _index = index;
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                if (_owner != null) _owner.OnCardHover(_index);
            }
        }

        private void Awake()
        {
            SyncCatalogData();
            BuildNeoSeoulShop();
            _panelTarget = new NyangrakUIKit.UIPanelTarget(shopPanel, transform);
            ApplyFonts();
        }

        // ──────────────────────────────────────────────
        // 데이터 에셋 (ShopCatalogAsset) 바인딩
        // ──────────────────────────────────────────────

        /// <summary>카탈로그 에셋을 지연 로드한다. (Inspector 참조 우선, 없으면 Resources 로드)</summary>
        private ShopCatalogAsset Catalog
        {
            get
            {
                if (catalogAsset == null) catalogAsset = ShopCatalogAsset.Load();
                return catalogAsset;
            }
        }

        /// <summary>
        /// 카탈로그가 로드되면 가격 필드(pollockPrice/allyPrice/tunaPrice)를 에셋 값으로 동기화한다.
        /// ShopNPC와 Inspector가 동일한 값을 보도록 Awake에서 1회 실행한다.
        /// </summary>
        private void SyncCatalogData()
        {
            ShopCatalogAsset catalog = Catalog;
            if (catalog == null) return;

            pollockPrice = catalog.GetPrice(ShopItemId.PollockWeapon, pollockPrice);
            allyPrice = catalog.GetPrice(ShopItemId.AllyCat, allyPrice);
            tunaPrice = catalog.GetPrice(ShopItemId.TunaCan, tunaPrice);
        }

        /// <summary>판매 품목 정의 배열. 에셋이 비어 있으면 3종 런타임 폴백 배열을 제공한다.</summary>
        private ShopItemDefinition[] ResolveCatalogItems()
        {
            ShopCatalogAsset catalog = Catalog;
            if (catalog != null && catalog.items != null && catalog.items.Length > 0)
            {
                return catalog.items;
            }
            return BuildFallbackItems();
        }

        /// <summary>에셋이 아직 로드되지 않았을 때 쓰는 3종 런타임 폴백 정의.</summary>
        private static ShopItemDefinition[] BuildFallbackItems()
        {
            return new[]
            {
                new ShopItemDefinition
                {
                    id = ShopItemId.PollockWeapon,
                    objectName = "Item_Pollock",
                    iconName = "icon_pollock",
                    accentColor = NyangrakUIKit.StreetOrange,
                    categoryTagTemplate = "WEAPON · 1회 한정",
                    displayName = "북어포 몽둥이",
                    price = NyangrakGameplayRules.DefaultPollockPrice,
                    defaultPerkTemplate = "평타 데미지 +{pollockBonus}% · 공격 사거리 증가",
                    defaultHintTemplate = "단 1회 구매로 영구 장착"
                },
                new ShopItemDefinition
                {
                    id = ShopItemId.AllyCat,
                    objectName = "Item_Ally",
                    iconName = "icon_swarm",
                    accentColor = NyangrakUIKit.NeonCyan,
                    categoryTagTemplate = "SQUAD · 냥떼 습격 [{ultimate}]",
                    displayName = "부하 고양이 영입",
                    price = NyangrakGameplayRules.DefaultAllyPrice,
                    defaultPerkTemplate = "냥떼 습격 소환 수 +1 · 최대 {maxAllies}마리",
                    defaultHintTemplate = "현재 냥떼 인원수만큼 슬롯이 채워진다"
                },
                new ShopItemDefinition
                {
                    id = ShopItemId.TunaCan,
                    objectName = "Item_Tuna",
                    iconName = "icon_tuna",
                    accentColor = NyangrakUIKit.JadeMint,
                    categoryTagTemplate = "SUPPLY · 전투 중 [{tuna}] 회복",
                    displayName = "참치캔",
                    price = NyangrakGameplayRules.DefaultTunaPrice,
                    defaultPerkTemplate = "체력 {tunaHeal}% 즉시 회복",
                    defaultHintTemplate = "전투 중 [{tuna}]키로 즉시 사용 · 최대 체력의 {tunaHeal}% 회복"
                }
            };
        }

        private ShopItemDefinition GetItemDef(ShopItemId id)
        {
            if (_itemDefs != null)
            {
                for (int i = 0; i < _itemDefs.Length; i++)
                {
                    if (_itemDefs[i] != null && _itemDefs[i].id == id) return _itemDefs[i];
                }
                return null;
            }

            ShopCatalogAsset catalog = Catalog;
            return catalog != null ? catalog.GetItem(id) : null;
        }

        private int GetItemIndex(ShopItemId id)
        {
            if (_itemDefs != null)
            {
                for (int i = 0; i < _itemDefs.Length; i++)
                {
                    if (_itemDefs[i] != null && _itemDefs[i].id == id) return i;
                }
                return 0;
            }

            // 카드 빌드 전(또는 폴백 상태)에는 열거 순서가 곧 인덱스다.
            ShopItemDefinition[] defs = ResolveCatalogItems();
            for (int i = 0; i < defs.Length; i++)
            {
                if (defs[i] != null && defs[i].id == id) return i;
            }
            return 0;
        }

        private ShopItemId GetItemIdAt(int index)
        {
            if (_itemDefs != null && index >= 0 && index < _itemDefs.Length && _itemDefs[index] != null)
            {
                return _itemDefs[index].id;
            }
            return (ShopItemId)Mathf.Clamp(index, 0, 2);
        }

        private ShopItemVisual GetCard(ShopItemId id)
        {
            int index = GetItemIndex(id);
            return _cards != null && index >= 0 && index < _cards.Length ? _cards[index] : null;
        }

        private string GetItemDisplayName(ShopItemId id)
        {
            ShopItemDefinition def = GetItemDef(id);
            return def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : id.ToString();
        }

        private int ItemCount => _cards != null ? _cards.Length : ResolveCatalogItems().Length;

        private string GetShopTitle()
        {
            ShopCatalogAsset catalog = Catalog;
            return catalog != null && !string.IsNullOrEmpty(catalog.shopTitle) ? catalog.shopTitle : FallbackShopTitle;
        }

        private string GetMerchantName()
        {
            ShopCatalogAsset catalog = Catalog;
            return catalog != null && !string.IsNullOrEmpty(catalog.merchantName) ? catalog.merchantName : FallbackMerchantName;
        }

        private string GetMerchantPortraitKey()
        {
            ShopCatalogAsset catalog = Catalog;
            return catalog != null && !string.IsNullOrEmpty(catalog.merchantPortraitKey)
                ? catalog.merchantPortraitKey
                : NyangrakResourcePaths.PortraitShopYangmal;
        }

        private string GetIdleGreeting()
        {
            ShopCatalogAsset catalog = Catalog;
            return catalog != null && !string.IsNullOrEmpty(catalog.greetingDialogue) ? catalog.greetingDialogue : DialogIdle;
        }

        private int GetOutpostMarketZoneThreshold()
        {
            ShopCatalogAsset catalog = Catalog;
            return catalog != null && catalog.outpostMarketZoneThreshold > 0
                ? catalog.outpostMarketZoneThreshold
                : FallbackOutpostMarketZoneThreshold;
        }

        private float GetTunaRecommendHpRatio()
        {
            ShopCatalogAsset catalog = Catalog;
            return catalog != null ? catalog.tunaRecommendHpRatio : FallbackTunaRecommendHpRatio;
        }

        /// <summary>현재 바인딩 기준 단축키 표시 라벨 (InputActionAsset → GameplayRules 상수 폴백).</summary>
        private static string GetShopKeyLabel()
        {
            return NyangrakInput.GetDisplayLabel("Interact", NyangrakGameplayRules.KeyLabelShop);
        }

        private static string GetTunaKeyLabel()
        {
            return NyangrakInput.GetDisplayLabel("UseTuna", NyangrakGameplayRules.KeyLabelTuna);
        }

        private static string GetUltimateKeyLabel()
        {
            return NyangrakInput.GetDisplayLabel("SkillUltimate", NyangrakGameplayRules.KeyLabelUltimate);
        }

        /// <summary>카탈로그 템플릿 문자열의 토큰을 실제 로직 상수/현재 바인딩 라벨로 치환한다.</summary>
        private static string FormatShopTemplate(string template)
        {
            if (string.IsNullOrEmpty(template)) return string.Empty;
            return template
                .Replace("{shop}", GetShopKeyLabel())
                .Replace("{tuna}", GetTunaKeyLabel())
                .Replace("{ultimate}", GetUltimateKeyLabel())
                .Replace("{pollockBonus}", NyangrakGameplayRules.DefaultPollockDamageBonusPercent.ToString())
                .Replace("{tunaHeal}", NyangrakGameplayRules.DefaultTunaHealPercent.ToString())
                .Replace("{maxAllies}", GameManager.MaxAllyCount.ToString());
        }

        private void Start()
        {
            _gm = GameManager.Instance;
            RegisterButtonListeners();
            Subscribe();
            RefreshUI();

            if (_gm != null)
            {
                bool isShop = _gm.CurrentState == GameState.Shop;
                _panelTarget.Set(isShop);
                _wasOpen = isShop;
                if (isShop)
                {
                    _openedFrame = Time.frameCount;
                    PlayOpenPop();
                }
            }
        }

        private void RegisterButtonListeners()
        {
            if (pollockButton != null)
            {
                pollockButton.onClick.RemoveListener(OnBuyPollock);
                pollockButton.onClick.AddListener(OnBuyPollock);
            }

            if (allyButton != null)
            {
                allyButton.onClick.RemoveListener(OnBuyAlly);
                allyButton.onClick.AddListener(OnBuyAlly);
            }

            if (tunaButton != null)
            {
                tunaButton.onClick.RemoveListener(OnBuyTuna);
                tunaButton.onClick.AddListener(OnBuyTuna);
            }

            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(OnClose);
                closeButton.onClick.AddListener(OnClose);
            }

            if (_topCloseButton != null)
            {
                _topCloseButton.onClick.RemoveListener(OnClose);
                _topCloseButton.onClick.AddListener(OnClose);
            }

            if (_backdropButton != null)
            {
                _backdropButton.onClick.RemoveListener(OnBackdropClicked);
                _backdropButton.onClick.AddListener(OnBackdropClicked);
            }
        }

        private void OnEnable()
        {
            _refreshQueued = false;
            Subscribe();
            if (_gm != null) RefreshUI();
        }

        private void OnDisable()
        {
            _refreshQueued = false;
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();

            if (pollockButton != null) pollockButton.onClick.RemoveListener(OnBuyPollock);
            if (allyButton != null) allyButton.onClick.RemoveListener(OnBuyAlly);
            if (tunaButton != null) tunaButton.onClick.RemoveListener(OnBuyTuna);
            if (closeButton != null) closeButton.onClick.RemoveListener(OnClose);
            if (_topCloseButton != null) _topCloseButton.onClick.RemoveListener(OnClose);
            if (_backdropButton != null) _backdropButton.onClick.RemoveListener(OnBackdropClicked);
        }

        // ──────────────────────────────────────────────
        // 초기화 / 폰트 / 이벤트 구독
        // ──────────────────────────────────────────────

        private void ApplyFonts()
        {
            Font font = FontHelper.GetKoreanFont();
            if (font == null) return;

            AssignFonts(GetComponentsInChildren<Text>(true), font);

            if (shopPanel != null && shopPanel != gameObject && !shopPanel.transform.IsChildOf(transform))
            {
                AssignFonts(shopPanel.GetComponentsInChildren<Text>(true), font);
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

        private void Subscribe()
        {
            if (_subscribed) return;

            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            _gm.OnStateChanged += HandleStateChanged;
            _gm.OnResourcesChanged += HandleResourcesChanged;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;

            if (_gm != null)
            {
                _gm.OnStateChanged -= HandleStateChanged;
                _gm.OnResourcesChanged -= HandleResourcesChanged;
            }

            _subscribed = false;
        }

        // ──────────────────────────────────────────────
        // 게임 상태 & 재화 이벤트
        // ──────────────────────────────────────────────

        private void HandleStateChanged(GameState state)
        {
            bool open = state == GameState.Shop;
            _panelTarget.Set(open);
            RefreshUI();

            if (open && !_wasOpen)
            {
                _openedFrame = Time.frameCount;
                PlayOpenPop();
            }
            _wasOpen = open;

            if ((state == GameState.Playing || state == GameState.Shop) && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void HandleResourcesChanged()
        {
            if (!isActiveAndEnabled) return;

            if (_refreshQueued) return;
            _refreshQueued = true;
            StartCoroutine(RefreshNextFrame());
        }

        private IEnumerator RefreshNextFrame()
        {
            yield return null;
            _refreshQueued = false;
            RefreshUI();
        }

        // ──────────────────────────────────────────────
        // 네오서울 2컬럼 대시보드 빌드
        // ──────────────────────────────────────────────

        private void BuildNeoSeoulShop()
        {
            if (_styled) return;
            _styled = true;
            if (shopPanel == null) return;

            HideLegacyChildren(shopPanel);

            _panelRt = shopPanel.transform as RectTransform;
            if (_panelRt == null) return;

            // 전체 화면 딤 배경
            NyangrakUIKit.StretchFull(_panelRt);
            _dimImage = shopPanel.GetComponent<Image>();
            if (_dimImage == null) _dimImage = shopPanel.AddComponent<Image>();
            _dimImage.sprite = NyangrakUIKit.GetWhiteSprite();
            _dimImage.type = Image.Type.Simple;
            _dimImage.color = new Color(DimTargetColor.r, DimTargetColor.g, DimTargetColor.b, 0f);
            _dimImage.raycastTarget = true;

            // 카드 바깥 클릭 시 닫기용 투명 백드롭 버튼
            RectTransform backdropRt = NyangrakUIKit.CreateRect(_panelRt, "BackdropCloseHit");
            NyangrakUIKit.StretchFull(backdropRt);
            Image backdropImg = NyangrakUIKit.AddSolidImage(backdropRt, new Color(0f, 0f, 0f, 0.001f), null, true);
            _backdropButton = backdropRt.gameObject.AddComponent<Button>();
            _backdropButton.targetGraphic = backdropImg;
            _backdropButton.transition = Selectable.Transition.None;

            // ── 메인 대시보드 루트 (1080 x 670) ──
            RectTransform card = NyangrakUIKit.CreateComicBox(
                _panelRt, "ShopCardRoot", new Vector2(DesignWidth, DesignHeight),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                0f, 4f, new Vector2(10f, -10f), true,
                out Image cardFill, out _);
            card.anchorMin = new Vector2(0.5f, 0.5f);
            card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            if (cardFill != null) cardFill.raycastTarget = true; // 카드 내부 클릭이 백드롭으로 새지 않게 차단
            _cardRoot = card;

            // 상단 12px 경고 테이프
            RectTransform tape = NyangrakUIKit.CreateRect(card, "TopCautionTape");
            tape.anchorMin = new Vector2(0f, 1f);
            tape.anchorMax = new Vector2(1f, 1f);
            tape.pivot = new Vector2(0.5f, 1f);
            tape.sizeDelta = new Vector2(-8f, 12f);
            tape.anchoredPosition = new Vector2(0f, -4f);
            Image tapeImg = NyangrakUIKit.AddSolidImage(
                tape, Color.white, NyangrakUIKit.GetHazardStripeSprite(false));
            tapeImg.type = Image.Type.Tiled;

            BuildTopHeader(card);
            BuildLeftColumn(card);
            BuildRightColumn(card);
            BuildFooterBar(card);
            BuildToastRibbon(card);
        }

        private void BuildTopHeader(RectTransform card)
        {
            RectTransform header = NyangrakUIKit.CreateRect(card, "TopHeader");
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.sizeDelta = new Vector2(-48f, 92f);
            header.anchoredPosition = new Vector2(0f, -20f);

            // 좌측: 태그 + 타이틀
            RectTransform shopTag = NyangrakUIKit.CreateComicBox(
                header, "ShopTag", new Vector2(270f, 26f),
                NyangrakUIKit.InkBlack, NyangrakUIKit.HazardYellow,
                -0.12f, 2.5f, new Vector2(3f, -3f), false,
                out _, out _);
            SetLeftTop(shopTag, 4f, -4f, 270f, 26f);

            Image tagIcon = AddIcon(shopTag, "TagIcon", "icon_shop", 15f, NyangrakUIKit.HazardYellow);
            SetLeftMiddle(tagIcon.rectTransform, 10f, 0f, 15f, 15f);

            _shopTagText = NyangrakUIKit.CreateComicText(
                shopTag, "Label", BuildShopTagLabel(),
                12, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleLeft, false, false);
            RectTransform tagTextRt = _shopTagText.rectTransform;
            tagTextRt.anchorMin = Vector2.zero;
            tagTextRt.anchorMax = Vector2.one;
            tagTextRt.pivot = new Vector2(0.5f, 0.5f);
            tagTextRt.offsetMin = new Vector2(30f, 1f);
            tagTextRt.offsetMax = new Vector2(-8f, -1f);

            Text title = NyangrakUIKit.CreateComicText(
                header, "ShopName", GetShopTitle(),
                30, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, true);
            SetLeftTop(title.rectTransform, 4f, -36f, 490f, 44f);
            ThickenOutline(title, 2.2f);

            // 우측 상단 보조 닫기 '×' 버튼
            _topCloseButton = NyangrakUIKit.CreateComicButton(
                header, "Btn_TopClose", new Vector2(40f, 40f),
                NyangrakUIKit.AsphaltLight, NyangrakUIKit.PaperCream,
                "×", 22, -0.10f, out Text topCloseLbl);
            RectTransform topCloseRt = _topCloseButton.transform as RectTransform;
            if (topCloseRt != null)
            {
                topCloseRt.anchorMin = new Vector2(1f, 1f);
                topCloseRt.anchorMax = new Vector2(1f, 1f);
                topCloseRt.pivot = new Vector2(1f, 1f);
                topCloseRt.anchoredPosition = new Vector2(-2f, -4f);
            }
            if (topCloseLbl != null) NyangrakUIKit.StretchFull(topCloseLbl.rectTransform, 2f, 2f, 2f, 2f);

            // 지갑 배지
            RectTransform wallet = NyangrakUIKit.CreateComicBox(
                header, "WalletBadge", new Vector2(226f, 50f),
                new Color(0.15f, 0.125f, 0.05f, 0.98f), NyangrakUIKit.HazardYellow,
                -0.14f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            wallet.anchorMin = new Vector2(1f, 1f);
            wallet.anchorMax = new Vector2(1f, 1f);
            wallet.pivot = new Vector2(1f, 1f);
            wallet.anchoredPosition = new Vector2(-56f, -4f);
            _walletBadge = wallet;

            Image capIcon = AddIcon(wallet, "CapsIcon", "icon_caps", 26f, NyangrakUIKit.HazardYellow);
            SetLeftMiddle(capIcon.rectTransform, 14f, 0f, 26f, 26f);

            Text walletLabel = NyangrakUIKit.CreateComicText(
                wallet, "WalletCaption", "보유",
                12, FontStyle.Bold, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, false);
            SetLeftMiddle(walletLabel.rectTransform, 46f, 0f, 38f, 24f);

            Text walletValue = NyangrakUIKit.CreateComicText(
                wallet, "WalletValue", "0개",
                23, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleRight, false, true);
            RectTransform walletRt = walletValue.rectTransform;
            walletRt.anchorMin = Vector2.zero;
            walletRt.anchorMax = Vector2.one;
            walletRt.pivot = new Vector2(0.5f, 0.5f);
            walletRt.offsetMin = new Vector2(82f, 4f);
            walletRt.offsetMax = new Vector2(-18f, -4f);
            bottleCapBalanceText = walletValue;

            // 지갑 소비 플로팅 팝업 (-10개 등, 재사용)
            RectTransform spendRt = NyangrakUIKit.CreateRect(header, "SpendPopup");
            spendRt.anchorMin = new Vector2(1f, 1f);
            spendRt.anchorMax = new Vector2(1f, 1f);
            spendRt.pivot = new Vector2(1f, 1f);
            spendRt.sizeDelta = new Vector2(150f, 28f);
            _spendPopupBasePos = new Vector2(-64f, -4f);
            spendRt.anchoredPosition = _spendPopupBasePos;
            _spendPopupRt = spendRt;
            _spendPopupCg = spendRt.gameObject.AddComponent<CanvasGroup>();
            _spendPopupCg.alpha = 0f;
            _spendPopupCg.interactable = false;
            _spendPopupCg.blocksRaycasts = false;
            _spendPopupText = NyangrakUIKit.CreateComicText(
                spendRt, "Label", "-10개",
                20, FontStyle.Bold, NyangrakUIKit.AlleyCrimson, TextAnchor.MiddleRight, true, true);
            NyangrakUIKit.StretchFull(_spendPopupText.rectTransform);

            // 잔액 프리뷰 태그
            RectTransform previewRt = NyangrakUIKit.CreateComicBox(
                header, "BalancePreviewTag", new Vector2(286f, 26f),
                new Color(0.08f, 0.09f, 0.13f, 0.96f), NyangrakUIKit.InkBlack,
                -0.10f, 2f, new Vector2(2f, -2f), false,
                out _balancePreviewFill, out _balancePreviewBorder);
            previewRt.anchorMin = new Vector2(1f, 1f);
            previewRt.anchorMax = new Vector2(1f, 1f);
            previewRt.pivot = new Vector2(1f, 1f);
            previewRt.anchoredPosition = new Vector2(-56f, -60f);

            _balancePreviewText = NyangrakUIKit.CreateComicText(
                previewRt, "PreviewText", "거래 후 잔액 → 0개",
                13, FontStyle.Bold, NyangrakUIKit.JadeMint, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(_balancePreviewText.rectTransform, 10f, 1f, 10f, 1f);

            // 헤더 하단 구분선
            RectTransform divider = NyangrakUIKit.CreateRect(card, "HeaderDivider");
            divider.anchorMin = new Vector2(0f, 1f);
            divider.anchorMax = new Vector2(1f, 1f);
            divider.pivot = new Vector2(0.5f, 1f);
            divider.sizeDelta = new Vector2(-48f, 2f);
            divider.anchoredPosition = new Vector2(0f, -114f);
            NyangrakUIKit.AddSolidImage(divider, new Color(1f, 0.83f, 0.17f, 0.35f));
        }

        private void BuildLeftColumn(RectTransform card)
        {
            RectTransform leftCol = NyangrakUIKit.CreateRect(card, "LeftColumn");
            SetLeftTop(leftCol, 24f, -124f, 328f, 466f);

            // ── 1. 상인 양말이 카드 ──
            RectTransform merchantPanel = NyangrakUIKit.CreateComicBox(
                leftCol, "MerchantPanel", new Vector2(328f, 290f),
                NyangrakUIKit.AsphaltCard, NyangrakUIKit.InkBlack,
                0f, 3.5f, new Vector2(5f, -5f), true,
                out _, out _);
            SetLeftTop(merchantPanel, 0f, 0f, 328f, 290f);

            RectTransform portrait = NyangrakUIKit.CreatePortraitFrame(
                merchantPanel, "YangmalPortrait", 136f, GetMerchantPortraitKey(), NyangrakUIKit.HazardYellow, out _);
            portrait.anchorMin = new Vector2(0.5f, 1f);
            portrait.anchorMax = new Vector2(0.5f, 1f);
            portrait.pivot = new Vector2(0.5f, 1f);
            portrait.anchoredPosition = new Vector2(0f, -12f);
            portrait.sizeDelta = new Vector2(136f, 136f);
            portrait.localRotation = Quaternion.Euler(0f, 0f, -2.5f);
            _yangmalPortraitRt = portrait;

            RectTransform nameplate = NyangrakUIKit.CreateComicBox(
                merchantPanel, "YangmalNameplate", new Vector2(188f, 28f),
                NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack,
                -0.14f, 2.5f, new Vector2(3f, -3f), false,
                out _, out _);
            nameplate.anchorMin = new Vector2(0.5f, 1f);
            nameplate.anchorMax = new Vector2(0.5f, 1f);
            nameplate.pivot = new Vector2(0.5f, 1f);
            nameplate.anchoredPosition = new Vector2(0f, -142f);

            Text nameplateText = NyangrakUIKit.CreateComicText(
                nameplate, "Label", GetMerchantName(),
                14, FontStyle.Bold, NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(nameplateText.rectTransform, 8f, 1f, 8f, 1f);

            // 코믹 말풍선
            RectTransform bubble = NyangrakUIKit.CreateComicBox(
                merchantPanel, "SpeechBubble", new Vector2(304f, 96f),
                new Color(0.07f, 0.08f, 0.12f, 0.98f), NyangrakUIKit.HazardYellow,
                0f, 2.5f, new Vector2(3f, -3f), false,
                out _, out _);
            bubble.anchorMin = new Vector2(0.5f, 1f);
            bubble.anchorMax = new Vector2(0.5f, 1f);
            bubble.pivot = new Vector2(0.5f, 0.5f);
            bubble.anchoredPosition = new Vector2(0f, -230f);
            _speechBubbleRt = bubble;

            // 말풍선 꼭지 (초상화 방향 포인터)
            RectTransform pointer = NyangrakUIKit.CreateRect(bubble, "SpeechPointer");
            pointer.anchorMin = new Vector2(0.5f, 1f);
            pointer.anchorMax = new Vector2(0.5f, 1f);
            pointer.pivot = new Vector2(0.5f, 0.5f);
            pointer.sizeDelta = new Vector2(12f, 12f);
            pointer.anchoredPosition = new Vector2(0f, 1f);
            pointer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            NyangrakUIKit.AddSolidImage(pointer, NyangrakUIKit.HazardYellow);

            _dialogText = NyangrakUIKit.CreateComicText(
                bubble, "MerchantDialog", GetIdleGreeting(),
                14, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            _dialogText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _dialogText.verticalOverflow = VerticalWrapMode.Truncate;
            NyangrakUIKit.StretchFull(_dialogText.rectTransform, 12f, 8f, 12f, 8f);

            // ── 2. 나비 현재 전력 요약 카드 ──
            RectTransform loadout = NyangrakUIKit.CreateComicBox(
                leftCol, "LoadoutCard", new Vector2(328f, 166f),
                NyangrakUIKit.AsphaltCard, NyangrakUIKit.InkBlack,
                0f, 3.5f, new Vector2(5f, -5f), true,
                out _, out _);
            SetLeftTop(loadout, 0f, -300f, 328f, 166f);

            NyangrakUIKit.CreatePortraitFrame(
                loadout, "NabiMiniPortrait", 36f, NyangrakResourcePaths.PortraitNabi, NyangrakUIKit.NeonCyan, out _);
            RectTransform nabiPortRt = loadout.Find("NabiMiniPortrait") as RectTransform;
            if (nabiPortRt != null) SetLeftTop(nabiPortRt, 12f, -8f, 36f, 36f);

            Text loadoutTitle = NyangrakUIKit.CreateComicText(
                loadout, "LoadoutTitle", "나비 현재 전력",
                15, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(loadoutTitle.rectTransform, 56f, -7f, 134f, 22f);

            _loadoutHpText = NyangrakUIKit.CreateComicText(
                loadout, "HpValueText", "HP 100 / 100",
                13, FontStyle.Bold, NyangrakUIKit.JadeMint, TextAnchor.MiddleRight, false, false);
            SetLeftTop(_loadoutHpText.rectTransform, 190f, -7f, 124f, 22f);

            // 라이브 HP 미니 바
            RectTransform hpTrack = NyangrakUIKit.CreateComicBox(
                loadout, "HpMiniBar", new Vector2(258f, 12f),
                new Color(0.06f, 0.065f, 0.10f, 1f), NyangrakUIKit.InkBlack,
                -0.14f, 2f, new Vector2(2f, -2f), false,
                out _, out _);
            SetLeftTop(hpTrack, 56f, -31f, 258f, 12f);

            RectTransform hpFillRt = NyangrakUIKit.CreateRect(hpTrack, "FillBar");
            NyangrakUIKit.StretchFull(hpFillRt, 2f, 2f, 2f, 2f);
            _loadoutHpFill = NyangrakUIKit.AddSolidImage(hpFillRt, NyangrakUIKit.JadeMint);
            _loadoutHpFill.type = Image.Type.Filled;
            _loadoutHpFill.fillMethod = Image.FillMethod.Horizontal;
            _loadoutHpFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _loadoutHpFill.fillAmount = 1f;
            NyangrakUIKit.ApplySkew(_loadoutHpFill, -0.14f);

            // 구분선
            RectTransform loadoutDiv = NyangrakUIKit.CreateRect(loadout, "Divider");
            SetLeftTop(loadoutDiv, 12f, -51f, 304f, 2f);
            NyangrakUIKit.AddSolidImage(loadoutDiv, new Color(1f, 1f, 1f, 0.12f));

            // 상태 3행 (무기 / 부하 / 회복)
            _loadoutWeaponText = BuildLoadoutRow(loadout, "Row_Weapon", -58f, "무기", "맨손 (기본)");

            _loadoutAllyText = BuildLoadoutRow(loadout, "Row_Ally", -92f, "부하", $"냥떼 2 / {GameManager.MaxAllyCount}마리");
            _loadoutAllyText.rectTransform.sizeDelta = new Vector2(148f, 28f);

            _loadoutAllyPips = new Image[GameManager.MaxAllyCount];
            for (int i = 0; i < GameManager.MaxAllyCount; i++)
            {
                RectTransform pipRt = NyangrakUIKit.CreateRect(loadout, "AllyPip_" + i);
                SetLeftTop(pipRt, 214f + i * 20f, -101f, 16f, 11f);
                Image pipImg = NyangrakUIKit.AddSolidImage(pipRt, MutedSlotColor);
                NyangrakUIKit.ApplySkew(pipImg, -0.18f);
                _loadoutAllyPips[i] = pipImg;
            }

            _loadoutTunaText = BuildLoadoutRow(loadout, "Row_Tuna", -126f, "회복", $"참치캔 x1  ([{GetTunaKeyLabel()}]키 사용)");
            _loadoutTunaText.color = NyangrakUIKit.JadeMint;
        }

        private static Text BuildLoadoutRow(RectTransform parent, string name, float yOffset, string label, string defaultValue)
        {
            Text keyTxt = NyangrakUIKit.CreateComicText(
                parent, name + "_Key", label,
                13, FontStyle.Bold, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, false);
            SetLeftTop(keyTxt.rectTransform, 14f, yOffset, 42f, 28f);

            Text valTxt = NyangrakUIKit.CreateComicText(
                parent, name + "_Val", defaultValue,
                14, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, false);
            SetLeftTop(valTxt.rectTransform, 58f, yOffset, 256f, 28f);
            return valTxt;
        }

        private void BuildRightColumn(RectTransform card)
        {
            RectTransform rightCol = NyangrakUIKit.CreateRect(card, "RightColumn");
            SetLeftTop(rightCol, 372f, -124f, 684f, 466f);

            ShopItemDefinition[] defs = ResolveCatalogItems();
            _itemDefs = defs;
            int quickBuyMax = Mathf.Min(defs.Length, 4);

            // 섹션 서브헤더
            Text sectionTitle = NyangrakUIKit.CreateComicText(
                rightCol, "SectionHeader", $"DARK ALLEY ARSENAL // 클릭 또는 [1~{quickBuyMax}] 키로 즉시 거래",
                12, FontStyle.Bold, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, false);
            SetLeftTop(sectionTitle.rectTransform, 4f, -2f, 460f, 24f);

            Text sectionHint = NyangrakUIKit.CreateComicText(
                rightCol, "SectionHint", "▶ 보유 병뚜껑 기준 실시간 반영",
                12, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleRight, false, false);
            SetLeftTop(sectionHint.rectTransform, 464f, -2f, 216f, 24f);

            // 카탈로그 품목 수만큼 쇼케이스 카드를 동적으로 생성한다.
            _cards = new ShopItemVisual[defs.Length];
            const float cardHeight = 132f;
            const float cardGap = 12f;
            float y = 34f;

            for (int i = 0; i < defs.Length; i++)
            {
                _cards[i] = BuildItemCard(rightCol, i, defs[i], y, cardHeight, out Button button);
                y += cardHeight + cardGap;

                switch (defs[i].id)
                {
                    case ShopItemId.PollockWeapon:
                        pollockButton = button;
                        pollockButtonText = _cards[i].perkText;
                        break;
                    case ShopItemId.AllyCat:
                        allyButton = button;
                        allyButtonText = _cards[i].perkText;
                        break;
                    case ShopItemId.TunaCan:
                        tunaButton = button;
                        tunaButtonText = _cards[i].perkText;
                        break;
                }
            }

            // 에디터/비플레이 상태 초기 텍스트
            for (int i = 0; i < defs.Length; i++)
            {
                SetInitialCardText(defs[i], _cards[i]);
            }
        }

        /// <summary>카드 빌드 직후 표시할 정적 기본 텍스트(가격·효과)를 품목 ID 기준으로 채운다.</summary>
        private void SetInitialCardText(ShopItemDefinition def, ShopItemVisual card)
        {
            if (def == null || card == null || card.priceText == null) return;

            switch (def.id)
            {
                case ShopItemId.PollockWeapon:
                    card.perkText.text = $"평타 데미지 +{NyangrakGameplayRules.DefaultPollockDamageBonusPercent}% · 공격 사거리 증가 · 미장착";
                    if (card.statusHintText != null) card.statusHintText.text = "단 1회 구매로 영구 장착";
                    card.priceText.text = pollockPrice + "개";
                    break;

                case ShopItemId.AllyCat:
                    card.perkText.text = "냥떼 습격 소환 수 +1 · 현재 0/" + GameManager.MaxAllyCount + "마리";
                    card.priceText.text = allyPrice + "개";
                    break;

                default: // ShopItemId.TunaCan
                    card.perkText.text = $"체력 {NyangrakGameplayRules.DefaultTunaHealPercent}% 즉시 회복 · 현재 보유 0개";
                    if (card.statusHintText != null)
                    {
                        card.statusHintText.text = $"전투 중 [{GetTunaKeyLabel()}]키로 즉시 사용 · 최대 체력 {NyangrakGameplayRules.DefaultTunaHealPercent}% 회복";
                    }
                    card.priceText.text = tunaPrice + "개";
                    break;
            }
        }

        private ShopItemVisual BuildItemCard(
            RectTransform parent,
            int index,
            ShopItemDefinition def,
            float topOffset,
            float height,
            out Button button)
        {
            Color accent = def.accentColor;
            string objName = string.IsNullOrEmpty(def.objectName) ? $"Item_Card_{index}" : def.objectName;
            string iconName = string.IsNullOrEmpty(def.iconName) ? "icon_caps" : def.iconName;
            string categoryTag = FormatShopTemplate(def.categoryTagTemplate);
            if (string.IsNullOrEmpty(categoryTag)) categoryTag = "ITEM";
            string itemTitle = string.IsNullOrEmpty(def.displayName) ? "상품" : def.displayName;
            bool isSquadCard = def.id == ShopItemId.AllyCat;
            RectTransform root = NyangrakUIKit.CreateRect(parent, objName);
            root.anchorMin = new Vector2(0f, 1f);
            root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(684f, height);
            Vector2 basePos = new Vector2(342f, -(topOffset + height * 0.5f));
            root.anchoredPosition = basePos;

            CanvasGroup cg = root.gameObject.AddComponent<CanvasGroup>();

            // 하드 섀도우
            RectTransform shadow = NyangrakUIKit.CreateRect(root, "Shadow");
            NyangrakUIKit.StretchFull(shadow);
            shadow.anchoredPosition = new Vector2(5f, -5f);
            NyangrakUIKit.AddSolidImage(shadow, NyangrakUIKit.InkShadow);

            // 테두리 & 배경
            RectTransform border = NyangrakUIKit.CreateRect(root, "Border");
            NyangrakUIKit.StretchFull(border);
            Image borderImg = NyangrakUIKit.AddSolidImage(border, NyangrakUIKit.InkBlack);

            RectTransform fill = NyangrakUIKit.CreateRect(root, "Fill");
            NyangrakUIKit.StretchFull(fill, 3.5f, 3.5f, 3.5f, 3.5f);
            Image fillImg = NyangrakUIKit.AddSolidImage(fill, CardBrightFill, null, true);

            // 하프톤 도트 질감
            RectTransform halftone = NyangrakUIKit.CreateRect(fill, "Halftone");
            NyangrakUIKit.StretchFull(halftone);
            NyangrakUIKit.AddSolidImage(halftone, new Color(1f, 1f, 1f, 0.35f), NyangrakUIKit.GetHalftoneSprite());

            // 좌측 레어도 스트라이프
            RectTransform stripe = NyangrakUIKit.CreateRect(root, "RarityStripe");
            stripe.anchorMin = new Vector2(0f, 0f);
            stripe.anchorMax = new Vector2(0f, 1f);
            stripe.pivot = new Vector2(0f, 0.5f);
            stripe.sizeDelta = new Vector2(10f, -14f);
            stripe.anchoredPosition = new Vector2(3.5f, 0f);
            NyangrakUIKit.AddSolidImage(stripe, accent);

            // 좌측 상단 단축키 번호 배지 [1], [2], [3]
            RectTransform keyBadge = NyangrakUIKit.CreateComicBox(
                root, "HotkeyBadge", new Vector2(32f, 22f),
                NyangrakUIKit.InkBlack, accent,
                -0.14f, 2f, new Vector2(2f, -2f), false,
                out _, out _);
            SetLeftTop(keyBadge, 20f, -8f, 32f, 22f);
            Text keyText = NyangrakUIKit.CreateComicText(
                keyBadge, "KeyNum", (index + 1).ToString(),
                13, FontStyle.Bold, accent, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(keyText.rectTransform, 2f, 1f, 2f, 1f);

            // 아이콘 박스
            RectTransform iconBox = NyangrakUIKit.CreateComicBox(
                root, "IconBox", new Vector2(78f, 78f),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                0f, 3f, new Vector2(3f, -3f), false,
                out _, out _);
            iconBox.anchorMin = new Vector2(0f, 0.5f);
            iconBox.anchorMax = new Vector2(0f, 0.5f);
            iconBox.pivot = new Vector2(0.5f, 0.5f);
            iconBox.anchoredPosition = new Vector2(74f, -4f);

            Image itemIcon = AddIcon(iconBox, "ItemIcon", iconName, 48f, accent);
            RectTransform itemIconRt = itemIcon.rectTransform;
            itemIconRt.anchorMin = new Vector2(0.5f, 0.5f);
            itemIconRt.anchorMax = new Vector2(0.5f, 0.5f);
            itemIconRt.pivot = new Vector2(0.5f, 0.5f);
            itemIconRt.sizeDelta = new Vector2(48f, 48f);
            itemIconRt.anchoredPosition = Vector2.zero;

            // 상단 카테고리 태그
            Text tagText = NyangrakUIKit.CreateComicText(
                root, "CategoryTag", categoryTag,
                12, FontStyle.Bold, accent, TextAnchor.MiddleLeft, false, false);
            SetLeftTop(tagText.rectTransform, 130f, -12f, 220f, 22f);

            // 추천 / 장착 / 보유 칩 배지
            RectTransform chipRt = NyangrakUIKit.CreateComicBox(
                root, "StatusChip", new Vector2(124f, 22f),
                NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack,
                -0.14f, 2f, new Vector2(2f, -2f), false,
                out Image chipFill, out _);
            SetLeftTop(chipRt, 356f, -12f, 124f, 22f);
            Text chipText = NyangrakUIKit.CreateComicText(
                chipRt, "ChipText", "",
                12, FontStyle.Bold, NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(chipText.rectTransform, 6f, 1f, 6f, 1f);

            // 아이템 제목
            Text nameText = NyangrakUIKit.CreateComicText(
                root, "ItemName", itemTitle,
                23, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(nameText.rectTransform, 130f, -38f, 350f, 30f);

            // 효과 설명
            Text perkText = NyangrakUIKit.CreateComicText(
                root, "ItemPerk", "",
                15, FontStyle.Normal, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, false);
            SetLeftTop(perkText.rectTransform, 130f, -72f, 354f, 24f);

            // 하단 상태 힌트 또는 5슬롯 스쿼드 바
            Text statusHintText = null;
            Image[] squadBars = null;

            if (isSquadCard)
            {
                squadBars = new Image[GameManager.MaxAllyCount];
                for (int i = 0; i < GameManager.MaxAllyCount; i++)
                {
                    RectTransform slotRt = NyangrakUIKit.CreateRect(root, "SquadSlot_" + i);
                    SetLeftTop(slotRt, 130f + i * 54f, -104f, 48f, 12f);
                    Image slotImg = NyangrakUIKit.AddSolidImage(slotRt, MutedSlotColor);
                    NyangrakUIKit.ApplySkew(slotImg, -0.18f);
                    squadBars[i] = slotImg;
                }
            }
            else
            {
                statusHintText = NyangrakUIKit.CreateComicText(
                    root, "StatusHint", "",
                    12, FontStyle.Bold, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, false);
                SetLeftTop(statusHintText.rectTransform, 130f, -100f, 354f, 20f);
            }

            // 우측 가격/CTA 배지
            RectTransform pill = NyangrakUIKit.CreateComicBox(
                root, "PriceTag", new Vector2(162f, 74f),
                NyangrakUIKit.AsphaltLight, NyangrakUIKit.InkBlack,
                -0.12f, 3f, new Vector2(4f, -4f), false,
                out Image pillFill, out _);
            pill.anchorMin = new Vector2(1f, 0.5f);
            pill.anchorMax = new Vector2(1f, 0.5f);
            pill.pivot = new Vector2(1f, 0.5f);
            pill.anchoredPosition = new Vector2(-18f, 0f);

            Image pillIcon = AddIcon(pill, "CapsIcon", "icon_caps", 22f, NyangrakUIKit.HazardYellow);
            SetLeftTop(pillIcon.rectTransform, 14f, -14f, 22f, 22f);

            Text priceText = NyangrakUIKit.CreateComicText(
                pill, "PriceText", "",
                21, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleLeft, false, false);
            RectTransform priceRt = priceText.rectTransform;
            priceRt.anchorMin = new Vector2(0f, 1f);
            priceRt.anchorMax = new Vector2(1f, 1f);
            priceRt.pivot = new Vector2(0.5f, 1f);
            priceRt.offsetMin = new Vector2(42f, -42f);
            priceRt.offsetMax = new Vector2(-8f, -8f);

            Text subPriceText = NyangrakUIKit.CreateComicText(
                pill, "SubPriceText", "클릭 / 구매",
                12, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleCenter, false, false);
            RectTransform subRt = subPriceText.rectTransform;
            subRt.anchorMin = new Vector2(0f, 0f);
            subRt.anchorMax = new Vector2(1f, 0f);
            subRt.pivot = new Vector2(0.5f, 0f);
            subRt.offsetMin = new Vector2(6f, 6f);
            subRt.offsetMax = new Vector2(-6f, 28f);

            // 구매 플래시 오버레이
            RectTransform flashRt = NyangrakUIKit.CreateRect(root, "FlashOverlay");
            NyangrakUIKit.StretchFull(flashRt, 3f, 3f, 3f, 3f);
            Image flashImg = NyangrakUIKit.AddSolidImage(flashRt, new Color(1f, 0.94f, 0.65f, 0f));

            // "거래 성사!" 축하 스탬프 오버레이
            RectTransform stampRt = NyangrakUIKit.CreateComicBox(
                root, "DealStamp", new Vector2(146f, 40f),
                NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack,
                -0.14f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            stampRt.anchorMin = new Vector2(0.5f, 0.5f);
            stampRt.anchorMax = new Vector2(0.5f, 0.5f);
            stampRt.pivot = new Vector2(0.5f, 0.5f);
            stampRt.anchoredPosition = new Vector2(108f, 6f);
            stampRt.localRotation = Quaternion.Euler(0f, 0f, 10f);
            CanvasGroup stampCg = stampRt.gameObject.AddComponent<CanvasGroup>();
            stampCg.alpha = 0f;
            stampCg.interactable = false;
            stampCg.blocksRaycasts = false;
            Text stampText = NyangrakUIKit.CreateComicText(
                stampRt, "StampLabel", "★ 거래 성사!",
                18, FontStyle.Bold, NyangrakUIKit.InkBlack, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(stampText.rectTransform, 6f, 2f, 6f, 2f);

            // 버튼 + 호버 릴레이 (항상 interactable = true 로 유지해 거절 피드백 제공)
            button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = fillImg;
            button.transition = Selectable.Transition.None;
            button.interactable = true;

            ShopCardHoverRelay relay = root.gameObject.AddComponent<ShopCardHoverRelay>();
            relay.Init(this, index);

            return new ShopItemVisual
            {
                index = index,
                accent = accent,
                root = root,
                basePos = basePos,
                canvasGroup = cg,
                borderImg = borderImg,
                fillImg = fillImg,
                iconImg = itemIcon,
                nameText = nameText,
                perkText = perkText,
                statusHintText = statusHintText,
                badgeChipRt = chipRt,
                badgeChipFill = chipFill,
                badgeChipText = chipText,
                priceFill = pillFill,
                priceIcon = pillIcon,
                priceText = priceText,
                subPriceText = subPriceText,
                squadBars = squadBars,
                flashOverlay = flashImg,
                stampRt = stampRt,
                stampCg = stampCg
            };
        }

        private void BuildFooterBar(RectTransform card)
        {
            RectTransform footer = NyangrakUIKit.CreateRect(card, "FooterBar");
            SetLeftTop(footer, 24f, -600f, 1032f, 52f);

            RectTransform hintPill = NyangrakUIKit.CreateComicBox(
                footer, "ShortcutHintPill", new Vector2(768f, 44f),
                new Color(0.065f, 0.075f, 0.11f, 0.94f), NyangrakUIKit.InkBlack,
                -0.10f, 2.5f, new Vector2(3f, -3f), false,
                out _, out _);
            SetLeftMiddle(hintPill, 0f, 0f, 768f, 44f);

            int quickBuyMax = Mathf.Min(ItemCount, 4);
            Text hintText = NyangrakUIKit.CreateComicText(
                hintPill, "HintText",
                $"[1~{quickBuyMax}] 빠른 구매  ·  [↑↓ / WS] 선택  ·  [Enter / Space] 구매  ·  [{GetShopKeyLabel()} / ESC] 닫기",
                14, FontStyle.Bold, NyangrakUIKit.MutedInk, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(hintText.rectTransform, 14f, 2f, 14f, 2f);

            Button close = NyangrakUIKit.CreateComicButton(
                footer, "Btn_CloseShop", new Vector2(244f, 48f),
                NyangrakUIKit.AsphaltLight, NyangrakUIKit.PaperCream,
                $"상점 나가기 [{GetShopKeyLabel()}/ESC]", 17, -0.14f, out Text closeLabel);
            RectTransform closeRt = close.transform as RectTransform;
            if (closeRt != null)
            {
                closeRt.anchorMin = new Vector2(1f, 0.5f);
                closeRt.anchorMax = new Vector2(1f, 0.5f);
                closeRt.pivot = new Vector2(1f, 0.5f);
                closeRt.anchoredPosition = Vector2.zero;
            }

            Image keyIcon = AddIcon(closeRt, "KeyIcon", "key_g", 22f, NyangrakUIKit.PaperCream);
            SetLeftMiddle(keyIcon.rectTransform, 16f, 0f, 22f, 22f);

            if (closeLabel != null)
            {
                RectTransform labelRt = closeLabel.rectTransform;
                labelRt.offsetMin = new Vector2(44f, 2f);
                labelRt.offsetMax = new Vector2(-10f, -2f);
            }

            closeButton = close;
        }

        private void BuildToastRibbon(RectTransform card)
        {
            RectTransform toast = NyangrakUIKit.CreateComicBox(
                card, "PurchaseToastRibbon", new Vector2(680f, 40f),
                NyangrakUIKit.InkBlack, NyangrakUIKit.HazardYellow,
                -0.14f, 3f, new Vector2(5f, -5f), false,
                out _, out _);
            toast.anchorMin = new Vector2(0.5f, 1f);
            toast.anchorMax = new Vector2(0.5f, 1f);
            toast.pivot = new Vector2(0.5f, 0.5f);
            toast.anchoredPosition = new Vector2(0f, -114f);

            _toastRt = toast;
            _toastCg = toast.gameObject.AddComponent<CanvasGroup>();
            _toastCg.alpha = 0f;
            _toastCg.interactable = false;
            _toastCg.blocksRaycasts = false;

            Image starIcon = AddIcon(toast, "StarIcon", "icon_star", 20f, NyangrakUIKit.HazardYellow);
            SetLeftMiddle(starIcon.rectTransform, 18f, 0f, 20f, 20f);

            _toastText = NyangrakUIKit.CreateComicText(
                toast, "ToastText", "",
                15, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, false, true);
            NyangrakUIKit.StretchFull(_toastText.rectTransform, 44f, 2f, 18f, 2f);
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

        // ──────────────────────────────────────────────
        // 매 프레임 애니메이션 & 입력 처리
        // ──────────────────────────────────────────────

        private void Update()
        {
            if (_gm == null)
            {
                _gm = GameManager.Instance;
                if (_gm != null) Subscribe();
            }

            HandleShopKeyboard();

            float dt = Time.unscaledDeltaTime;
            bool open = _panelTarget != null && _panelTarget.IsVisible;

            if (open && !_wasOpen)
            {
                _openedFrame = Time.frameCount;
                PlayOpenPop();
            }
            _wasOpen = open;

            if (!open) return;

            UpdateFitScale();
            UpdateOpenAndDimAnimation(dt);
            UpdateRollingWallet(dt);
            UpdateSpendPopup(dt);
            UpdateMerchantAnimations(dt);
            UpdateDialogTimer(dt);
            UpdateToast(dt);
            UpdateLiveHpIfChanged();
            UpdateCardsAnimation(dt);
        }

        private void UpdateFitScale()
        {
            if (_panelRt == null) return;
            Vector2 size = _panelRt.rect.size;
            if (size == _lastPanelSize) return;
            _lastPanelSize = size;
            _cachedFitScale = ComputeFitScale(size);
        }

        private static float ComputeFitScale(Vector2 rectSize)
        {
            if (rectSize.x <= 1f || rectSize.y <= 1f) return 1f;
            float sx = (rectSize.x - 48f) / DesignWidth;
            float sy = (rectSize.y - 48f) / DesignHeight;
            return Mathf.Clamp(Mathf.Min(sx, sy), 0.55f, 1.05f);
        }

        private void UpdateOpenAndDimAnimation(float dt)
        {
            _openElapsed += dt;

            if (_dimImage != null)
            {
                float dimT = Mathf.Clamp01(_openElapsed / 0.16f);
                float alpha = Mathf.Lerp(0f, DimTargetColor.a, EaseOutCubic(dimT));
                Color c = DimTargetColor;
                c.a = alpha;
                if (_dimImage.color != c) _dimImage.color = c;
            }

            if (_cardRoot != null)
            {
                float popT = Mathf.Clamp01(_openElapsed / 0.22f);
                float popScale = popT < 1f ? Mathf.LerpUnclamped(0.92f, 1f, EaseOutBack(popT)) : 1f;
                float finalScale = popScale * _cachedFitScale;
                _cardRoot.localScale = new Vector3(finalScale, finalScale, 1f);
            }
        }

        private void UpdateRollingWallet(float dt)
        {
            if (_lastDisplayedCaps != _targetCaps)
            {
                float speed = Mathf.Max(24f, Mathf.Abs(_targetCaps - _displayCapsFloat) * 11f);
                _displayCapsFloat = Mathf.MoveTowards(_displayCapsFloat, _targetCaps, speed * dt);
                int shown = Mathf.RoundToInt(_displayCapsFloat);
                if (shown != _lastDisplayedCaps)
                {
                    _lastDisplayedCaps = shown;
                    if (bottleCapBalanceText != null) bottleCapBalanceText.text = shown + "개";
                }
            }

            if (_walletPunch > 0f)
            {
                _walletPunch = Mathf.Max(0f, _walletPunch - dt * 3.6f);
                if (_walletBadge != null)
                {
                    float punch = 1f + 0.16f * _walletPunch * Mathf.Sin(_walletPunch * Mathf.PI);
                    _walletBadge.localScale = new Vector3(punch, punch, 1f);
                }
            }
        }

        private void UpdateSpendPopup(float dt)
        {
            if (_spendPopupT <= 0f || _spendPopupRt == null || _spendPopupCg == null) return;

            _spendPopupT = Mathf.Max(0f, _spendPopupT - dt / 0.75f);
            float progress = 1f - _spendPopupT;
            _spendPopupRt.anchoredPosition = _spendPopupBasePos + new Vector2(0f, EaseOutCubic(progress) * 34f);
            _spendPopupCg.alpha = _spendPopupT > 0.35f ? 1f : _spendPopupT / 0.35f;
        }

        private void UpdateMerchantAnimations(float dt)
        {
            if (_yangmalPortraitRt != null)
            {
                float t = Time.unscaledTime;
                float swayAngle = -2.5f + Mathf.Sin(t * 2.2f) * 1.8f;
                float bobY = -12f + Mathf.Sin(t * 2.9f) * 2.5f;
                float bounceY = 0f;
                float shakeX = 0f;

                if (_yangmalBounceT > 0f)
                {
                    _yangmalBounceT = Mathf.Max(0f, _yangmalBounceT - dt * 2.6f);
                    bounceY = Mathf.Sin(_yangmalBounceT * Mathf.PI) * 10f;
                }

                if (_yangmalShakeT > 0f)
                {
                    _yangmalShakeT = Mathf.Max(0f, _yangmalShakeT - dt * 3.2f);
                    shakeX = Mathf.Sin(_yangmalShakeT * Mathf.PI * 6f) * 7f * _yangmalShakeT;
                }

                _yangmalPortraitRt.anchoredPosition = new Vector2(shakeX, bobY + bounceY);
                _yangmalPortraitRt.localRotation = Quaternion.Euler(0f, 0f, swayAngle);
            }

            if (_bubblePopT > 0f && _speechBubbleRt != null)
            {
                _bubblePopT = Mathf.Max(0f, _bubblePopT - dt * 4.5f);
                float pop = 1f + 0.055f * Mathf.Sin(_bubblePopT * Mathf.PI);
                _speechBubbleRt.localScale = new Vector3(pop, pop, 1f);
            }
        }

        private void UpdateDialogTimer(float dt)
        {
            if (_dialogTimer <= 0f) return;

            _dialogTimer -= dt;
            if (_dialogTimer <= 0f)
            {
                _dialogTimer = 0f;
                ShowContextualPitch(_selectedIndex);
            }
        }

        private void UpdateToast(float dt)
        {
            if (_toastTimer <= 0f || _toastCg == null || _toastRt == null) return;

            _toastTimer = Mathf.Max(0f, _toastTimer - dt);
            if (_toastTimer <= 0f)
            {
                _toastCg.alpha = 0f;
                return;
            }

            float alpha = _toastTimer < 0.25f ? (_toastTimer / 0.25f) : 1f;
            _toastCg.alpha = alpha;

            float elapsed = 2.0f - _toastTimer;
            float scale = elapsed < 0.16f ? Mathf.LerpUnclamped(0.88f, 1f, EaseOutBack(elapsed / 0.16f)) : 1f;
            _toastRt.localScale = new Vector3(scale, scale, 1f);
        }

        private void UpdateLiveHpIfChanged()
        {
            if (_gm == null || _gm.player == null) return;
            float hp = _gm.player.CurrentHP;
            float maxHp = Mathf.Max(1f, _gm.player.MaxHP);
            if (Mathf.Approximately(hp, _lastShownHp) && Mathf.Approximately(maxHp, _lastShownMaxHp)) return;

            _lastShownHp = hp;
            _lastShownMaxHp = maxHp;
            ApplyLoadoutHp(hp, maxHp);
        }

        private void UpdateCardsAnimation(float dt)
        {
            if (_cards == null) return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f);

            for (int i = 0; i < _cards.Length; i++)
            {
                ShopItemVisual card = _cards[i];
                if (card == null || card.root == null) continue;

                bool isFocused = i == _selectedIndex;
                float targetFocus = isFocused ? 1f : 0f;
                card.focusBlend = Mathf.MoveTowards(card.focusBlend, targetFocus, dt * 10f);

                // 오픈 스태거
                float staggerStart = i * 0.045f;
                float openT = Mathf.Clamp01((_openElapsed - staggerStart) / 0.20f);
                float openEase = EaseOutCubic(openT);
                card.canvasGroup.alpha = openEase;
                float slideX = (1f - openEase) * 28f;

                // 쉐이크 & 범프
                float shakeX = 0f;
                if (card.shakeT > 0f)
                {
                    card.shakeT = Mathf.Max(0f, card.shakeT - dt / 0.28f);
                    shakeX = Mathf.Sin(card.shakeT * Mathf.PI * 6f) * 9f * card.shakeT;
                }

                float bumpScale = 1f;
                if (card.bumpT > 0f)
                {
                    card.bumpT = Mathf.Max(0f, card.bumpT - dt / 0.22f);
                    bumpScale += Mathf.Sin(card.bumpT * Mathf.PI) * 0.035f;
                }

                if (card.denyFlashT > 0f)
                {
                    card.denyFlashT = Mathf.Max(0f, card.denyFlashT - dt / 0.28f);
                }

                // 구매 플래시
                if (card.buyFlashT > 0f)
                {
                    card.buyFlashT = Mathf.Max(0f, card.buyFlashT - dt / 0.32f);
                    if (card.flashOverlay != null)
                    {
                        card.flashOverlay.color = new Color(1f, 0.94f, 0.65f, card.buyFlashT * 0.55f);
                    }
                    bumpScale += Mathf.Sin(card.buyFlashT * Mathf.PI) * 0.055f;
                }
                else if (card.flashOverlay != null && card.flashOverlay.color.a > 0f)
                {
                    card.flashOverlay.color = new Color(1f, 0.94f, 0.65f, 0f);
                }

                // 거래 성사 스탬프
                if (card.stampT > 0f && card.stampCg != null && card.stampRt != null)
                {
                    card.stampT = Mathf.Max(0f, card.stampT - dt / 0.90f);
                    float elapsed = 1f - card.stampT;
                    float stampScale = elapsed < 0.16f ? Mathf.Lerp(1.4f, 1f, EaseOutCubic(elapsed / 0.16f)) : 1f;
                    card.stampRt.localScale = new Vector3(stampScale, stampScale, 1f);
                    card.stampCg.alpha = card.stampT > 0.35f ? 1f : card.stampT / 0.35f;
                }

                card.root.anchoredPosition = new Vector2(card.basePos.x + slideX + shakeX, card.basePos.y);
                float finalScale = Mathf.Lerp(1f, 1.02f, card.focusBlend) * bumpScale;
                card.root.localScale = new Vector3(finalScale, finalScale, 1f);

                // 보더 컬러 (거절 플래시 > 보유/최대 > 포커스 > 기본 잉크)
                if (card.borderImg != null)
                {
                    Color baseBorder = (card.owned || card.maxed)
                        ? NyangrakUIKit.JadeMint
                        : Color.Lerp(NyangrakUIKit.InkBlack, card.accent, card.focusBlend);
                    if (card.denyFlashT > 0f)
                    {
                        baseBorder = Color.Lerp(baseBorder, NyangrakUIKit.AlleyCrimson, card.denyFlashT);
                    }
                    card.borderImg.color = baseBorder;
                }

                // 부하 고양이 카드 다음 슬롯 펄스 (품목 ID 기준 판정)
                bool isAllyCard = _itemDefs != null && i < _itemDefs.Length
                    && _itemDefs[i] != null && _itemDefs[i].id == ShopItemId.AllyCat;
                if (isAllyCard && card.squadBars != null && _gm != null)
                {
                    int allyCount = _gm.AllyCount;
                    for (int s = 0; s < card.squadBars.Length; s++)
                    {
                        if (card.squadBars[s] == null) continue;
                        if (s < allyCount)
                        {
                            card.squadBars[s].color = NyangrakUIKit.NeonCyan;
                        }
                        else if (s == allyCount && !card.maxed && card.affordable)
                        {
                            Color nextCol = isFocused
                                ? Color.Lerp(new Color(0.55f, 0.45f, 0.12f, 1f), NyangrakUIKit.HazardYellow, pulse)
                                : new Color(0.55f, 0.46f, 0.14f, 0.85f);
                            card.squadBars[s].color = nextCol;
                        }
                        else
                        {
                            card.squadBars[s].color = MutedSlotColor;
                        }
                    }
                }
            }
        }

        // ──────────────────────────────────────────────
        // 키보드 & 마우스 상호작용 (New Input System)
        // ──────────────────────────────────────────────

        private void HandleShopKeyboard()
        {
            if (_gm == null || _gm.CurrentState != GameState.Shop) return;
            if (_openedFrame == Time.frameCount) return;

            // 모든 상점 입력은 NyangrakInput(InputActionAsset) 경유로만 처리한다.
            if (NyangrakInput.ShopClosePressed)
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                OnClose();
                return;
            }

            if (NyangrakInput.ShopNavigateUpPressed)
            {
                MoveFocus(-1);
                return;
            }

            if (NyangrakInput.ShopNavigateDownPressed)
            {
                MoveFocus(1);
                return;
            }

            if (NyangrakInput.ShopConfirmPressed)
            {
                TryBuyByIndex(_selectedIndex);
                return;
            }

            if (_cards != null)
            {
                for (int i = 0; i < _cards.Length; i++)
                {
                    if (!NyangrakInput.ShopQuickBuyPressed(i)) continue;
                    SetFocusIndex(i, playHoverSound: false, updatePitch: false);
                    TryBuyByIndex(i);
                    break;
                }
            }
        }

        private void MoveFocus(int delta)
        {
            int next = (_selectedIndex + delta + ItemCount) % ItemCount;
            SetFocusIndex(next, playHoverSound: true, updatePitch: true);
        }

        private void OnCardHover(int index)
        {
            if (_gm != null && _gm.CurrentState != GameState.Shop) return;
            bool changed = _selectedIndex != index;
            SetFocusIndex(index, playHoverSound: changed, updatePitch: changed || _showingIdleGreeting);
        }

        private void SetFocusIndex(int index, bool playHoverSound, bool updatePitch)
        {
            index = Mathf.Clamp(index, 0, ItemCount - 1);
            if (_selectedIndex != index)
            {
                _selectedIndex = index;
                if (playHoverSound) SoundManager.Instance?.PlayUiHover();
            }

            UpdateBalancePreview();

            if (updatePitch && _dialogTimer <= 0f)
            {
                ShowContextualPitch(_selectedIndex);
            }
        }

        // ──────────────────────────────────────────────
        // 오픈 연출 & UI 전체 갱신
        // ──────────────────────────────────────────────

        private void PlayOpenPop()
        {
            _openElapsed = 0f;
            if (_panelRt != null)
            {
                _lastPanelSize = _panelRt.rect.size;
                _cachedFitScale = ComputeFitScale(_lastPanelSize);
            }

            if (_dimImage != null)
            {
                _dimImage.color = new Color(DimTargetColor.r, DimTargetColor.g, DimTargetColor.b, 0f);
            }

            if (_cardRoot != null)
            {
                float startScale = 0.92f * _cachedFitScale;
                _cardRoot.localScale = new Vector3(startScale, startScale, 1f);
            }

            if (_cards != null)
            {
                for (int i = 0; i < _cards.Length; i++)
                {
                    ShopItemVisual c = _cards[i];
                    if (c == null) continue;
                    if (c.canvasGroup != null) c.canvasGroup.alpha = 0f;
                    if (c.root != null) c.root.anchoredPosition = c.basePos + new Vector2(28f, 0f);
                    c.shakeT = 0f;
                    c.denyFlashT = 0f;
                    c.bumpT = 0f;
                    c.buyFlashT = 0f;
                    c.stampT = 0f;
                    if (c.stampCg != null) c.stampCg.alpha = 0f;
                    if (c.flashOverlay != null) c.flashOverlay.color = new Color(1f, 0.94f, 0.65f, 0f);
                }
            }

            // 오픈 시 지갑 잔액 즉시 스냅
            if (_gm != null)
            {
                _targetCaps = _gm.BottleCaps;
                _displayCapsFloat = _targetCaps;
                _lastDisplayedCaps = _targetCaps;
                if (bottleCapBalanceText != null) bottleCapBalanceText.text = _targetCaps + "개";
            }

            // 토스트 & 소비 팝업 초기화
            _toastTimer = 0f;
            if (_toastCg != null) _toastCg.alpha = 0f;
            _spendPopupT = 0f;
            if (_spendPopupCg != null) _spendPopupCg.alpha = 0f;

            // 첫 구매 가능 항목 자동 포커스
            _selectedIndex = ChooseDefaultFocusIndex();
            if (_cards != null)
            {
                for (int i = 0; i < _cards.Length; i++)
                {
                    if (_cards[i] != null) _cards[i].focusBlend = (i == _selectedIndex) ? 1f : 0f;
                }
            }

            _dialogTimer = 0f;
            _showingIdleGreeting = true;
            SetMerchantDialog(GetIdleGreeting(), NyangrakUIKit.PaperCream, pop: false);
            UpdateBalancePreview();

            SoundManager.Instance?.PlayShopOpen();
        }

        private int ChooseDefaultFocusIndex()
        {
            if (_gm == null) return 0;
            int caps = _gm.BottleCaps;
            if (!_gm.HasPollockWeapon && caps >= pollockPrice) return GetItemIndex(ShopItemId.PollockWeapon);
            if (_gm.AllyCount < GameManager.MaxAllyCount && caps >= allyPrice) return GetItemIndex(ShopItemId.AllyCat);
            if (caps >= tunaPrice) return GetItemIndex(ShopItemId.TunaCan);
            return 0;
        }

        /// <summary>
        /// 현재 구간에 맞춘 상점 태그 라벨을 만든다. (출장 구간에서는 '출장 암거래소'로 표기)
        /// 출장 시작 구간은 ShopCatalogAsset.outpostMarketZoneThreshold에서 읽는다.
        /// </summary>
        private string BuildShopTagLabel()
        {
            int zone = _gm != null ? _gm.CurrentZoneIndex : 0;
            string suffix = zone >= GetOutpostMarketZoneThreshold() ? " 출장" : string.Empty;
            return $"BLACK MARKET // {zone}구간{suffix} 암거래소";
        }

        private void RefreshUI()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            // 상점 태그 라벨은 상점이 열릴 때마다 현재 구간에 맞춰 갱신한다.
            if (_shopTagText != null)
            {
                string tagLabel = BuildShopTagLabel();
                if (_shopTagText.text != tagLabel) _shopTagText.text = tagLabel;
            }

            int caps = _gm.BottleCaps;
            _targetCaps = caps;

            // 상점이 닫혀 있거나 첫 초기화 시 즉시 텍스트 동기화
            bool open = _panelTarget != null && _panelTarget.IsVisible;
            if (!open || _lastDisplayedCaps < 0)
            {
                _displayCapsFloat = caps;
                _lastDisplayedCaps = caps;
                if (bottleCapBalanceText != null) bottleCapBalanceText.text = caps + "개";
            }

            bool hasPollock = _gm.HasPollockWeapon;
            bool allyMaxed = _gm.AllyCount >= GameManager.MaxAllyCount;
            float hpRatio = GetPlayerHpRatio();

            UpdatePollockCard(hasPollock, caps);
            UpdateAllyCard(allyMaxed, caps);
            UpdateTunaCard(caps, hpRatio);

            UpdateLoadoutSummary(hasPollock, _gm.AllyCount, _gm.TunaCans);
            UpdateBalancePreview();
        }

        private float GetPlayerHpRatio()
        {
            if (_gm == null || _gm.player == null || _gm.player.MaxHP <= 0f) return 1f;
            return Mathf.Clamp01(_gm.player.CurrentHP / _gm.player.MaxHP);
        }

        private void UpdatePollockCard(bool owned, int caps)
        {
            ShopItemVisual card = GetCard(ShopItemId.PollockWeapon);
            if (card == null) return;

            bool affordable = caps >= pollockPrice;
            card.owned = owned;
            card.maxed = false;
            card.affordable = affordable;
            card.price = pollockPrice;

            card.nameText.text = GetItemDisplayName(ShopItemId.PollockWeapon);
            card.perkText.text = owned
                ? $"평타 데미지 +{NyangrakGameplayRules.DefaultPollockDamageBonusPercent}% · 공격 사거리 증가 · ★ 장착 중"
                : $"평타 데미지 +{NyangrakGameplayRules.DefaultPollockDamageBonusPercent}% · 공격 사거리 증가 · 미장착";
            if (pollockButtonText != null) pollockButtonText.text = card.perkText.text;

            if (card.statusHintText != null)
            {
                card.statusHintText.text = owned
                    ? "보유 상태: ★ 영구 장착 완료 (기본 공격 강화 적용)"
                    : "보유 상태: 미장착 · 단 1회 구매로 영구 강화";
                card.statusHintText.color = owned ? NyangrakUIKit.JadeMint : NyangrakUIKit.MutedInk;
            }

            if (owned)
            {
                SetChipBadge(card, true, "★ 장착 중", NyangrakUIKit.JadeMint, NyangrakUIKit.InkBlack);
            }
            else if (affordable)
            {
                SetChipBadge(card, true, "★ 추천!", NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack);
            }
            else
            {
                SetChipBadge(card, false, string.Empty, Color.clear, Color.clear);
            }

            ApplyCardVisualState(card, owned, false, affordable, pollockPrice, caps);
            if (pollockButton != null) pollockButton.interactable = true;
        }

        private void UpdateAllyCard(bool maxed, int caps)
        {
            ShopItemVisual card = GetCard(ShopItemId.AllyCat);
            if (card == null) return;

            bool affordable = caps >= allyPrice;
            card.owned = false;
            card.maxed = maxed;
            card.affordable = affordable;
            card.price = allyPrice;

            card.nameText.text = GetItemDisplayName(ShopItemId.AllyCat);
            card.perkText.text = "냥떼 습격 소환 수 +1 · 현재 " + _gm.AllyCount + "/" + GameManager.MaxAllyCount + "마리";
            if (allyButtonText != null) allyButtonText.text = card.perkText.text;

            if (maxed)
            {
                SetChipBadge(card, true, "★ 풀스쿼드", NyangrakUIKit.JadeMint, NyangrakUIKit.InkBlack);
            }
            else if (affordable)
            {
                SetChipBadge(card, true, "+1마리 영입", NyangrakUIKit.NeonCyan, NyangrakUIKit.InkBlack);
            }
            else
            {
                SetChipBadge(card, false, string.Empty, Color.clear, Color.clear);
            }

            ApplyCardVisualState(card, false, maxed, affordable, allyPrice, caps);
            if (allyButton != null) allyButton.interactable = true;
        }

        private void UpdateTunaCard(int caps, float hpRatio)
        {
            ShopItemVisual card = GetCard(ShopItemId.TunaCan);
            if (card == null) return;

            bool affordable = caps >= tunaPrice;
            card.owned = false;
            card.maxed = false;
            card.affordable = affordable;
            card.price = tunaPrice;

            card.nameText.text = GetItemDisplayName(ShopItemId.TunaCan);
            card.perkText.text = $"체력 {NyangrakGameplayRules.DefaultTunaHealPercent}% 즉시 회복 · 현재 보유 " + _gm.TunaCans + "개";
            if (tunaButtonText != null) tunaButtonText.text = card.perkText.text;

            if (card.statusHintText != null)
            {
                card.statusHintText.text = $"전투 중 [{GetTunaKeyLabel()}]키로 즉시 사용 · 최대 체력의 {NyangrakGameplayRules.DefaultTunaHealPercent}% 회복";
                card.statusHintText.color = NyangrakUIKit.MutedInk;
            }

            if (hpRatio <= GetTunaRecommendHpRatio() && affordable)
            {
                SetChipBadge(card, true, "★ 체력 추천!", NyangrakUIKit.HazardYellow, NyangrakUIKit.InkBlack);
            }
            else
            {
                SetChipBadge(card, true, "보유 x" + _gm.TunaCans, NyangrakUIKit.AsphaltLight, NyangrakUIKit.PaperCream);
            }

            ApplyCardVisualState(card, false, false, affordable, tunaPrice, caps);
            if (tunaButton != null) tunaButton.interactable = true;
        }

        private static void SetChipBadge(ShopItemVisual card, bool visible, string text, Color fillColor, Color textColor)
        {
            if (card.badgeChipRt == null) return;
            if (card.badgeChipRt.gameObject.activeSelf != visible)
            {
                card.badgeChipRt.gameObject.SetActive(visible);
            }
            if (!visible) return;
            if (card.badgeChipFill != null) card.badgeChipFill.color = fillColor;
            if (card.badgeChipText != null)
            {
                card.badgeChipText.text = text;
                card.badgeChipText.color = textColor;
            }
        }

        private static void ApplyCardVisualState(
            ShopItemVisual card, bool owned, bool maxed, bool affordable, int price, int caps)
        {
            if (card == null || card.priceText == null) return;

            if (owned || maxed)
            {
                if (card.fillImg != null) card.fillImg.color = CardOwnedFill;
                if (card.iconImg != null) card.iconImg.color = card.accent;

                if (card.priceFill != null) card.priceFill.color = NyangrakUIKit.JadeMint;
                if (card.priceIcon != null) card.priceIcon.gameObject.SetActive(false);

                card.priceText.text = maxed ? "★ MAX" : "★ 장착 완료";
                card.priceText.color = NyangrakUIKit.InkBlack;
                card.priceText.fontSize = maxed ? 20 : 17;
                card.priceText.alignment = TextAnchor.MiddleCenter;
                RectTransform rt = card.priceText.rectTransform;
                rt.offsetMin = new Vector2(8f, -42f);
                rt.offsetMax = new Vector2(-8f, -8f);

                if (card.subPriceText != null)
                {
                    card.subPriceText.text = "강화 완료";
                    card.subPriceText.color = NyangrakUIKit.InkBlack;
                }
            }
            else if (affordable)
            {
                if (card.fillImg != null) card.fillImg.color = CardBrightFill;
                if (card.iconImg != null) card.iconImg.color = card.accent;

                if (card.priceFill != null) card.priceFill.color = NyangrakUIKit.AsphaltLight;
                if (card.priceIcon != null)
                {
                    card.priceIcon.gameObject.SetActive(true);
                    card.priceIcon.color = NyangrakUIKit.HazardYellow;
                }

                card.priceText.text = price + "개";
                card.priceText.color = NyangrakUIKit.HazardYellow;
                card.priceText.fontSize = 21;
                card.priceText.alignment = TextAnchor.MiddleLeft;
                RectTransform rt = card.priceText.rectTransform;
                rt.offsetMin = new Vector2(42f, -42f);
                rt.offsetMax = new Vector2(-8f, -8f);

                if (card.subPriceText != null)
                {
                    card.subPriceText.text = "클릭 / 구매";
                    card.subPriceText.color = NyangrakUIKit.PaperCream;
                }
            }
            else
            {
                int shortBy = Mathf.Max(1, price - caps);
                if (card.fillImg != null) card.fillImg.color = CardDimFill;
                if (card.iconImg != null)
                {
                    Color muted = card.accent;
                    muted.a = 0.45f;
                    card.iconImg.color = muted;
                }

                if (card.priceFill != null) card.priceFill.color = UnaffordablePillFill;
                if (card.priceIcon != null)
                {
                    card.priceIcon.gameObject.SetActive(true);
                    card.priceIcon.color = new Color(0.70f, 0.36f, 0.42f, 1f);
                }

                card.priceText.text = price + "개";
                card.priceText.color = new Color(0.82f, 0.55f, 0.60f, 1f);
                card.priceText.fontSize = 21;
                card.priceText.alignment = TextAnchor.MiddleLeft;
                RectTransform rt = card.priceText.rectTransform;
                rt.offsetMin = new Vector2(42f, -42f);
                rt.offsetMax = new Vector2(-8f, -8f);

                if (card.subPriceText != null)
                {
                    card.subPriceText.text = shortBy + "개 부족";
                    card.subPriceText.color = NyangrakUIKit.AlleyCrimson;
                }
            }
        }

        private void UpdateLoadoutSummary(bool hasPollock, int allyCount, int tunaCans)
        {
            if (_gm != null && _gm.player != null)
            {
                _lastShownHp = _gm.player.CurrentHP;
                _lastShownMaxHp = Mathf.Max(1f, _gm.player.MaxHP);
                ApplyLoadoutHp(_lastShownHp, _lastShownMaxHp);
            }
            else
            {
                ApplyLoadoutHp(100f, 100f);
            }

            if (_loadoutWeaponText != null)
            {
                _loadoutWeaponText.text = hasPollock
                    ? $"★ 북어포 몽둥이 (+{NyangrakGameplayRules.DefaultPollockDamageBonusPercent}%)"
                    : "맨손 (기본)";
                _loadoutWeaponText.color = hasPollock ? NyangrakUIKit.StreetOrange : NyangrakUIKit.PaperCream;
            }

            if (_loadoutAllyText != null)
            {
                _loadoutAllyText.text = "냥떼 " + allyCount + " / " + GameManager.MaxAllyCount + "마리";
                _loadoutAllyText.color = allyCount >= GameManager.MaxAllyCount
                    ? NyangrakUIKit.JadeMint
                    : NyangrakUIKit.NeonCyan;
            }

            if (_loadoutAllyPips != null)
            {
                for (int i = 0; i < _loadoutAllyPips.Length; i++)
                {
                    if (_loadoutAllyPips[i] == null) continue;
                    _loadoutAllyPips[i].color = i < allyCount ? NyangrakUIKit.NeonCyan : MutedSlotColor;
                }
            }

            if (_loadoutTunaText != null)
            {
                _loadoutTunaText.text = $"참치캔 x{tunaCans}  ([{GetTunaKeyLabel()}]키 사용)";
                _loadoutTunaText.color = tunaCans > 0 ? NyangrakUIKit.JadeMint : NyangrakUIKit.MutedInk;
            }
        }

        private void ApplyLoadoutHp(float hp, float maxHp)
        {
            float ratio = Mathf.Clamp01(hp / Mathf.Max(1f, maxHp));

            // HP 색상 임계값은 ShopCatalogAsset.highHpColorRatio / midHpColorRatio에서 읽는다.
            ShopCatalogAsset catalog = Catalog;
            float highRatio = catalog != null ? catalog.highHpColorRatio : FallbackHighHpColorRatio;
            float midRatio = catalog != null ? catalog.midHpColorRatio : FallbackMidHpColorRatio;
            Color hpColor = ratio > highRatio
                ? NyangrakUIKit.JadeMint
                : (ratio > midRatio ? NyangrakUIKit.StreetOrange : NyangrakUIKit.AlleyCrimson);

            if (_loadoutHpFill != null)
            {
                _loadoutHpFill.fillAmount = ratio;
                _loadoutHpFill.color = hpColor;
            }

            if (_loadoutHpText != null)
            {
                _loadoutHpText.text = "HP " + Mathf.CeilToInt(hp) + " / " + Mathf.RoundToInt(maxHp);
                _loadoutHpText.color = hpColor;
            }
        }

        private void UpdateBalancePreview()
        {
            if (_balancePreviewText == null || _gm == null || _cards == null) return;

            int idx = Mathf.Clamp(_selectedIndex, 0, _cards.Length - 1);
            ShopItemVisual card = _cards[idx];
            if (card == null) return;

            int caps = _gm.BottleCaps;
            if (card.owned || card.maxed)
            {
                _balancePreviewText.text = "이미 최대 강화 완료 ★";
                _balancePreviewText.color = NyangrakUIKit.JadeMint;
                if (_balancePreviewBorder != null) _balancePreviewBorder.color = NyangrakUIKit.JadeMint;
            }
            else if (caps >= card.price)
            {
                _balancePreviewText.text = "거래 후 잔액 → " + (caps - card.price) + "개";
                _balancePreviewText.color = NyangrakUIKit.JadeMint;
                if (_balancePreviewBorder != null) _balancePreviewBorder.color = NyangrakUIKit.HazardYellow;
            }
            else
            {
                _balancePreviewText.text = "병뚜껑 " + (card.price - caps) + "개 부족!";
                _balancePreviewText.color = NyangrakUIKit.AlleyCrimson;
                if (_balancePreviewBorder != null) _balancePreviewBorder.color = NyangrakUIKit.AlleyCrimson;
            }
        }

        private void ShowContextualPitch(int index)
        {
            if (_gm == null) return;

            _showingIdleGreeting = false;
            string line;
            switch (GetItemIdAt(index))
            {
                case ShopItemId.PollockWeapon:
                    line = _gm.HasPollockWeapon
                        ? "북어포 손맛 죽이지 않냥? 이제 뚱호 뚝배기 깨러 가자냥!"
                        : $"전설의 말린 북어포다냥! 평타 데미지가 {NyangrakGameplayRules.DefaultPollockDamageMultiplier:0.#}배에 사거리까지 확 늘어난다냥!";
                    break;
                case ShopItemId.AllyCat:
                    line = _gm.AllyCount >= GameManager.MaxAllyCount
                        ? $"정예 부하 {GameManager.MaxAllyCount}마리 풀스쿼드 완성이다냥! 골목 접수 시간문제다냥!"
                        : $"든든한 골목 식구다냥! [{GetUltimateKeyLabel()}] 냥떼 습격 때 한 마리 더 우르르 몰려간다냥!";
                    break;
                default: // ShopItemId.TunaCan
                    line = GetPlayerHpRatio() <= GetTunaRecommendHpRatio()
                        ? $"어이구 꽤 맞았구냥~ 참치캔 챙겨둬라냥! 전투 중 [{GetTunaKeyLabel()}]키로 체력 {NyangrakGameplayRules.DefaultTunaHealPercent}% 회복!"
                        : "특제 참치캔이다냥! 보스전 전에 넉넉히 챙겨두면 든든하다냥~";
                    break;
            }

            SetMerchantDialog(line, NyangrakUIKit.PaperCream, pop: true);
        }

        private void SetMerchantDialog(string line, Color color, bool pop, bool forcePop = false)
        {
            if (_dialogText == null) return;
            bool changed = _lastDialogLine != line;
            _lastDialogLine = line;
            _dialogText.text = line;
            _dialogText.color = color;
            if (pop && (changed || forcePop)) _bubblePopT = 1f;
        }

        // ──────────────────────────────────────────────
        // 구매 & 닫기 처리
        // ──────────────────────────────────────────────

        private void OnBuyPollock() => TryBuyByItem(ShopItemId.PollockWeapon);
        private void OnBuyAlly() => TryBuyByItem(ShopItemId.AllyCat);
        private void OnBuyTuna() => TryBuyByItem(ShopItemId.TunaCan);

        /// <summary>버튼 콜백용: 품목 ID로 인덱스를 찾아 구매를 시도한다.</summary>
        private void TryBuyByItem(ShopItemId id) => TryBuyByIndex(GetItemIndex(id));

        private void TryBuyByIndex(int index)
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            _selectedIndex = Mathf.Clamp(index, 0, ItemCount - 1);
            ShopItemVisual card = _cards != null && _selectedIndex >= 0 && _selectedIndex < _cards.Length
                ? _cards[_selectedIndex]
                : null;
            int caps = _gm.BottleCaps;

            // 구매 처리는 매직 인덱스가 아닌 품목 ID로 디스패치한다.
            switch (GetItemIdAt(_selectedIndex))
            {
                case ShopItemId.PollockWeapon:
                    if (_gm.HasPollockWeapon)
                    {
                        PlayDenyFeedback(card, "북어포는 이미 손에 쥐고 있잖냥~ 다른 물건도 골라봐!", alreadyMaxed: true);
                    }
                    else if (caps < pollockPrice)
                    {
                        int shortBy = pollockPrice - caps;
                        PlayDenyFeedback(card, $"어이 나비, 병뚜껑이 {shortBy}개 모자라다냥! 골목 좀 더 털고 와!", alreadyMaxed: false);
                    }
                    else if (_gm.TryBuyPollockWeapon(pollockPrice))
                    {
                        PlayPurchaseFeedback(
                            card, pollockPrice,
                            "크~ 좋은 안목이다냥! 북어포 장착 완료! 한 방 먹여줘라냥!",
                            $"★ {GetItemDisplayName(ShopItemId.PollockWeapon)} 장착 완료! 평타 데미지 +{NyangrakGameplayRules.DefaultPollockDamageBonusPercent}% & 사거리 증가");
                    }
                    break;

                case ShopItemId.AllyCat:
                    if (_gm.AllyCount >= GameManager.MaxAllyCount)
                    {
                        PlayDenyFeedback(card, $"부하는 {GameManager.MaxAllyCount}마리가 최대다냥! 이미 최강 냥떼다냥!", alreadyMaxed: true);
                    }
                    else if (caps < allyPrice)
                    {
                        int shortBy = allyPrice - caps;
                        PlayDenyFeedback(card, $"어이 나비, 병뚜껑이 {shortBy}개 모자라다냥! 골목 좀 더 털고 와!", alreadyMaxed: false);
                    }
                    else if (_gm.TryBuyAllyCat(allyPrice))
                    {
                        PlayPurchaseFeedback(
                            card, allyPrice,
                            $"새 부하 고양이 합류 완료다냥! [{GetUltimateKeyLabel()}]키로 골목 냥떼를 보여줘라!",
                            $"★ {GetItemDisplayName(ShopItemId.AllyCat)} 완료! 냥떼 습격 {_gm.AllyCount}/{GameManager.MaxAllyCount}마리");
                    }
                    break;

                default: // ShopItemId.TunaCan
                    if (caps < tunaPrice)
                    {
                        int shortBy = tunaPrice - caps;
                        PlayDenyFeedback(card, $"어이 나비, 병뚜껑이 {shortBy}개 모자라다냥! 골목 좀 더 털고 와!", alreadyMaxed: false);
                    }
                    else if (_gm.TryBuyTunaCan(tunaPrice))
                    {
                        PlayPurchaseFeedback(
                            card, tunaPrice,
                            $"참치캔 챙겼다냥! 위급할 때 [{GetTunaKeyLabel()}]키 잊지 마라냥!",
                            $"★ {GetItemDisplayName(ShopItemId.TunaCan)} 구매 완료! 현재 보유 {_gm.TunaCans}개 ([{GetTunaKeyLabel()}]키로 체력 {NyangrakGameplayRules.DefaultTunaHealPercent}% 회복)");
                    }
                    break;
            }

            RefreshUI();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private void PlayPurchaseFeedback(ShopItemVisual card, int cost, string dialogLine, string toastMessage)
        {
            // GameManager.TryBuy...가 이미 PlayShopBuy()를 호출하므로 여기서 중복 재생하지 않는다.
            _dialogTimer = 2.2f;
            _showingIdleGreeting = false;
            SetMerchantDialog(dialogLine, NyangrakUIKit.HazardYellow, pop: true, forcePop: true);

            _yangmalBounceT = 1f;
            _walletPunch = 1f;

            if (_spendPopupText != null && _spendPopupCg != null && _spendPopupRt != null)
            {
                _spendPopupText.text = "-" + cost + "개";
                _spendPopupRt.anchoredPosition = _spendPopupBasePos;
                _spendPopupCg.alpha = 1f;
                _spendPopupT = 1f;
            }

            if (_toastText != null && _toastCg != null && _toastRt != null)
            {
                _toastText.text = toastMessage;
                _toastRt.localScale = new Vector3(0.88f, 0.88f, 1f);
                _toastCg.alpha = 1f;
                _toastTimer = 2.0f;
            }

            if (card != null)
            {
                card.buyFlashT = 1f;
                card.stampT = 1f;
                if (card.stampCg != null) card.stampCg.alpha = 1f;
                if (card.stampRt != null) card.stampRt.localScale = new Vector3(1.4f, 1.4f, 1f);
            }
        }

        private void PlayDenyFeedback(ShopItemVisual card, string dialogLine, bool alreadyMaxed)
        {
            SoundManager.Instance?.PlayUiDeny();

            _dialogTimer = 1.8f;
            _showingIdleGreeting = false;
            SetMerchantDialog(dialogLine, NyangrakUIKit.AlleyCrimson, pop: true, forcePop: true);
            _yangmalShakeT = 1f;

            if (card != null)
            {
                if (alreadyMaxed)
                {
                    card.bumpT = 1f;
                }
                else
                {
                    card.shakeT = 1f;
                    card.denyFlashT = 1f;
                }
            }
        }

        private void OnBackdropClicked()
        {
            if (_openedFrame == Time.frameCount) return;
            OnClose();
        }

        private void OnClose()
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            if (_gm.CurrentState == GameState.Shop)
            {
                SoundManager.Instance?.PlayShopClose();
            }
            _gm.CloseShop();
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        private static float EaseOutCubic(float t)
        {
            float u = 1f - t;
            return 1f - u * u * u;
        }
    }
}
