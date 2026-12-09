using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// 암거래상 '양말이'의 네오서울 암시장 팝업.
    /// GameManager 상태/재화 이벤트에 맞춰 패널 표시와 카드 상태를 자동 갱신한다.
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

        [Header("Prices")]
        public int pollockPrice = 10;
        public int allyPrice = 15;
        public int tunaPrice = 5;

        private GameManager _gm;
        private bool _subscribed;
        private NyangrakUIKit.UIPanelTarget _panelTarget;
        private bool _refreshQueued;
        private int _openedFrame = -1;

        // ── 네오서울 암시장 런타임 참조 ──
        private bool _styled;
        private RectTransform _cardRoot;
        private float _openT = 1f;
        private bool _wasOpen;

        private Text _dialogText;
        private float _dialogTimer;
        private const string DialogIdle = "어이 나비, 오늘 물건 기가 막히다냥~";
        private const string DialogAfterBuy = "좋은 거래다냥! 또 들러라!";

        private RectTransform _walletBadge;
        private float _walletPunch;

        private sealed class ShopItemVisual
        {
            public Text nameText;
            public Text perkText;
            public Text priceText;
            public Image priceFill;
            public Image priceIcon;
        }

        private ShopItemVisual _pollockVisual;
        private ShopItemVisual _allyVisual;
        private ShopItemVisual _tunaVisual;

        private void Awake()
        {
            BuildNeoSeoulShop();
            _panelTarget = new NyangrakUIKit.UIPanelTarget(shopPanel, transform);
            ApplyFonts();
        }

        private void Start()
        {
            _gm = GameManager.Instance;

            RegisterButtonListeners();

            Subscribe();
            RefreshUI();

            // 씬 편집 중 패널이 켜져 있어도 실제 게임 상태에 맞춰 시작한다.
            if (_gm != null) _panelTarget.Set(_gm.CurrentState == GameState.Shop);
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
        }

        private void OnEnable()
        {
            _refreshQueued = false;
            Subscribe();
            if (_gm != null) RefreshUI();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();

            if (pollockButton != null) pollockButton.onClick.RemoveListener(OnBuyPollock);
            if (allyButton != null) allyButton.onClick.RemoveListener(OnBuyAlly);
            if (tunaButton != null) tunaButton.onClick.RemoveListener(OnBuyTuna);
            if (closeButton != null) closeButton.onClick.RemoveListener(OnClose);
        }

        // ──────────────────────────────────────────────
        // 초기화
        // ──────────────────────────────────────────────

        private void ApplyFonts()
        {
            Font font = FontHelper.GetKoreanFont();
            if (font == null) return;

            AssignFonts(GetComponentsInChildren<Text>(true), font);

            // 패널이 이 컴포넌트와 형제/부모 관계로 따로 배치된 경우도 커버한다.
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

        // shopPanel 표시/숨김은 NyangrakUIKit.UIPanelTarget이 담당한다.
        // (패널이 이 컴포넌트를 포함해도 CanvasGroup으로 안전하게 토글)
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
        // 이벤트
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

            // 구매 처리 도중 OnResourcesChanged가 중첩 호출될 수 있으므로
            // 다음 프레임에 한 번만 갱신한다.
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
        // 네오서울 암시장 빌드
        // ──────────────────────────────────────────────

        private void BuildNeoSeoulShop()
        {
            if (_styled) return;
            _styled = true;
            if (shopPanel == null) return;

            HideLegacyChildren(shopPanel);

            RectTransform panelRt = shopPanel.transform as RectTransform;
            if (panelRt == null) return;

            // 전체 화면 딤 오버레이
            NyangrakUIKit.StretchFull(panelRt);
            Image dim = shopPanel.GetComponent<Image>();
            if (dim == null) dim = shopPanel.AddComponent<Image>();
            dim.sprite = NyangrakUIKit.GetWhiteSprite();
            dim.type = Image.Type.Simple;
            dim.color = new Color(0.04f, 0.045f, 0.075f, 0.72f);
            dim.raycastTarget = true;

            // ── 카드 루트 ──
            RectTransform card = NyangrakUIKit.CreateComicBox(
                panelRt, "ShopCardRoot", new Vector2(860f, 600f),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                0f, 4f, new Vector2(8f, -8f), true,
                out _, out _);
            card.anchorMin = new Vector2(0.5f, 0.5f);
            card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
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

            // ── 상인 헤더 ──
            RectTransform header = NyangrakUIKit.CreateRect(card, "MerchantHeader");
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.sizeDelta = new Vector2(-40f, 126f);
            header.anchoredPosition = new Vector2(0f, -20f);

            RectTransform portrait = NyangrakUIKit.CreatePortraitFrame(
                header, "YangmalPortrait", 96f, "portrait_shop_yangmal", NyangrakUIKit.HazardYellow, out _);
            portrait.anchorMin = new Vector2(0f, 0.5f);
            portrait.anchorMax = new Vector2(0f, 0.5f);
            portrait.pivot = new Vector2(0f, 0.5f);
            portrait.anchoredPosition = new Vector2(10f, 0f);
            portrait.sizeDelta = new Vector2(96f, 96f);
            portrait.localRotation = Quaternion.Euler(0f, 0f, -3f);

            RectTransform shopTag = NyangrakUIKit.CreateComicBox(
                header, "ShopTag", new Vector2(238f, 26f),
                NyangrakUIKit.InkBlack, NyangrakUIKit.HazardYellow,
                -0.12f, 2.5f, new Vector2(3f, -3f), false,
                out _, out _);
            SetLeftTop(shopTag, 120f, -2f, 238f, 26f);
            Text shopTagText = NyangrakUIKit.CreateComicText(
                shopTag, "Label", "BLACK MARKET // 암시장",
                12, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleCenter, false, false);
            NyangrakUIKit.StretchFull(shopTagText.rectTransform, 8f, 1f, 8f, 1f);

            Text title = NyangrakUIKit.CreateComicText(
                header, "ShopName", "양말이의 뒷골목 암시장",
                32, FontStyle.Bold, NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, true, true);
            SetLeftTop(title.rectTransform, 120f, -30f, 480f, 42f);
            ThickenOutline(title, 2.2f);

            _dialogText = NyangrakUIKit.CreateComicText(
                header, "MerchantDialog", DialogIdle,
                16, FontStyle.Italic, NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(_dialogText.rectTransform, 120f, -78f, 480f, 24f);

            // 지갑 배지
            RectTransform wallet = NyangrakUIKit.CreateComicBox(
                header, "WalletBadge", new Vector2(196f, 54f),
                new Color(0.16f, 0.13f, 0.05f, 0.98f), NyangrakUIKit.HazardYellow,
                -0.14f, 3f, new Vector2(4f, -4f), false,
                out _, out _);
            wallet.anchorMin = new Vector2(1f, 0.5f);
            wallet.anchorMax = new Vector2(1f, 0.5f);
            wallet.pivot = new Vector2(1f, 0.5f);
            wallet.anchoredPosition = Vector2.zero;
            _walletBadge = wallet;

            Image capIcon = AddIcon(wallet, "CapsIcon", "icon_caps", 28f, NyangrakUIKit.HazardYellow);
            SetLeftMiddle(capIcon.rectTransform, 12f, 0f, 28f, 28f);

            Text walletValue = NyangrakUIKit.CreateComicText(
                wallet, "WalletValue", "0개",
                22, FontStyle.Bold, NyangrakUIKit.HazardYellow, TextAnchor.MiddleRight, false, true);
            RectTransform walletRt = walletValue.rectTransform;
            walletRt.anchorMin = Vector2.zero;
            walletRt.anchorMax = Vector2.one;
            walletRt.pivot = new Vector2(0.5f, 0.5f);
            walletRt.offsetMin = new Vector2(48f, 4f);
            walletRt.offsetMax = new Vector2(-18f, -4f);
            bottleCapBalanceText = walletValue;

            // ── 아이템 카드 3종 ──
            const float itemHeight = 104f;
            const float itemGap = 12f;
            float y = 160f;

            _pollockVisual = BuildItemCard(
                card, "Item_Pollock", y, NyangrakUIKit.StreetOrange, "icon_pollock", out Button pollockBtn);
            pollockButton = pollockBtn;
            pollockButtonText = _pollockVisual.perkText;

            y += itemHeight + itemGap;
            _allyVisual = BuildItemCard(
                card, "Item_Ally", y, NyangrakUIKit.NeonCyan, "icon_swarm", out Button allyBtn);
            allyButton = allyBtn;
            allyButtonText = _allyVisual.perkText;

            y += itemHeight + itemGap;
            _tunaVisual = BuildItemCard(
                card, "Item_Tuna", y, NyangrakUIKit.JadeMint, "icon_tuna", out Button tunaBtn);
            tunaButton = tunaBtn;
            tunaButtonText = _tunaVisual.perkText;

            // GameManager가 없는 편집 상태에서도 빈 카드가 보이지 않도록 기본 문구를 채운다.
            _pollockVisual.nameText.text = "북어포 몽둥이";
            _pollockVisual.perkText.text = "평타 데미지 +50% · 사거리 증가";
            _pollockVisual.priceText.text = pollockPrice + "개";
            _allyVisual.nameText.text = "부하 고양이 영입";
            _allyVisual.perkText.text = "냥떼 습격 0/" + GameManager.MaxAllyCount + "마리 · 부하 고양이 영입";
            _allyVisual.priceText.text = allyPrice + "개";
            _tunaVisual.nameText.text = "참치캔";
            _tunaVisual.perkText.text = "체력 50% 회복 · 보유 0개";
            _tunaVisual.priceText.text = tunaPrice + "개";

            // ── 닫기 버튼 ──
            Button close = NyangrakUIKit.CreateComicButton(
                card, "Btn_CloseShop", new Vector2(260f, 54f),
                NyangrakUIKit.AsphaltLight, NyangrakUIKit.PaperCream,
                "닫기  [G / ESC]", 19, -0.14f, out Text closeLabel);
            RectTransform closeRt = close.transform as RectTransform;
            if (closeRt != null)
            {
                closeRt.anchorMin = new Vector2(0.5f, 1f);
                closeRt.anchorMax = new Vector2(0.5f, 1f);
                closeRt.pivot = new Vector2(0.5f, 1f);
                closeRt.anchoredPosition = new Vector2(0f, -512f);
            }

            Image keyIcon = AddIcon(closeRt, "KeyIcon", "key_g", 24f, NyangrakUIKit.PaperCream);
            SetLeftMiddle(keyIcon.rectTransform, 26f, 0f, 24f, 24f);

            if (closeLabel != null)
            {
                RectTransform labelRt = closeLabel.rectTransform;
                labelRt.offsetMin = new Vector2(58f, 2f);
                labelRt.offsetMax = new Vector2(-12f, -2f);
            }

            closeButton = close;
        }

        private ShopItemVisual BuildItemCard(
            RectTransform card, string name, float topOffset, Color accent, string iconName, out Button button)
        {
            RectTransform root = NyangrakUIKit.CreateRect(card, name);
            root.anchorMin = new Vector2(0.5f, 1f);
            root.anchorMax = new Vector2(0.5f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.sizeDelta = new Vector2(780f, 104f);
            root.anchoredPosition = new Vector2(0f, -topOffset);

            RectTransform shadow = NyangrakUIKit.CreateRect(root, "Shadow");
            NyangrakUIKit.StretchFull(shadow);
            shadow.anchoredPosition = new Vector2(5f, -5f);
            NyangrakUIKit.AddSolidImage(shadow, NyangrakUIKit.InkShadow);

            RectTransform border = NyangrakUIKit.CreateRect(root, "Border");
            NyangrakUIKit.StretchFull(border);
            Image borderImg = NyangrakUIKit.AddSolidImage(border, NyangrakUIKit.InkBlack);

            RectTransform fill = NyangrakUIKit.CreateRect(root, "Fill");
            NyangrakUIKit.StretchFull(fill, 3f, 3f, 3f, 3f);
            Image fillImg = NyangrakUIKit.AddSolidImage(fill, NyangrakUIKit.AsphaltCard, null, true);

            // 좌측 레어도 스트라이프
            RectTransform stripe = NyangrakUIKit.CreateRect(root, "RarityStripe");
            stripe.anchorMin = new Vector2(0f, 0f);
            stripe.anchorMax = new Vector2(0f, 1f);
            stripe.pivot = new Vector2(0f, 0.5f);
            stripe.sizeDelta = new Vector2(10f, -16f);
            stripe.anchoredPosition = new Vector2(3f, 0f);
            NyangrakUIKit.AddSolidImage(stripe, accent);

            // 아이콘 박스
            RectTransform iconBox = NyangrakUIKit.CreateComicBox(
                root, "IconBox", new Vector2(72f, 72f),
                NyangrakUIKit.AsphaltDark, NyangrakUIKit.InkBlack,
                0f, 3f, new Vector2(3f, -3f), false,
                out _, out _);
            iconBox.anchorMin = new Vector2(0f, 0.5f);
            iconBox.anchorMax = new Vector2(0f, 0.5f);
            iconBox.pivot = new Vector2(0.5f, 0.5f);
            iconBox.anchoredPosition = new Vector2(66f, 0f);

            Image itemIcon = AddIcon(iconBox, "ItemIcon", iconName, 44f, accent);
            RectTransform itemIconRt = itemIcon.rectTransform;
            itemIconRt.anchorMin = new Vector2(0.5f, 0.5f);
            itemIconRt.anchorMax = new Vector2(0.5f, 0.5f);
            itemIconRt.pivot = new Vector2(0.5f, 0.5f);
            itemIconRt.sizeDelta = new Vector2(44f, 44f);
            itemIconRt.anchoredPosition = Vector2.zero;

            Text nameText = NyangrakUIKit.CreateComicText(
                root, "ItemName", "", 23, FontStyle.Bold,
                NyangrakUIKit.PaperCream, TextAnchor.MiddleLeft, false, true);
            SetLeftTop(nameText.rectTransform, 116f, -18f, 430f, 32f);

            Text perkText = NyangrakUIKit.CreateComicText(
                root, "ItemPerk", "", 16, FontStyle.Normal,
                NyangrakUIKit.MutedInk, TextAnchor.MiddleLeft, false, false);
            SetLeftTop(perkText.rectTransform, 118f, -52f, 440f, 24f);

            // 가격 태그
            RectTransform pill = NyangrakUIKit.CreateComicBox(
                root, "PriceTag", new Vector2(148f, 56f),
                NyangrakUIKit.AsphaltLight, NyangrakUIKit.InkBlack,
                -0.14f, 3f, new Vector2(4f, -4f), false,
                out Image pillFill, out _);
            pill.anchorMin = new Vector2(1f, 0.5f);
            pill.anchorMax = new Vector2(1f, 0.5f);
            pill.pivot = new Vector2(1f, 0.5f);
            pill.anchoredPosition = new Vector2(-22f, 0f);

            Image pillIcon = AddIcon(pill, "CapsIcon", "icon_caps", 22f, NyangrakUIKit.HazardYellow);
            SetLeftMiddle(pillIcon.rectTransform, 12f, 0f, 22f, 22f);

            Text priceText = NyangrakUIKit.CreateComicText(
                pill, "PriceText", "", 20, FontStyle.Bold,
                NyangrakUIKit.HazardYellow, TextAnchor.MiddleLeft, false, false);
            RectTransform priceRt = priceText.rectTransform;
            priceRt.anchorMin = Vector2.zero;
            priceRt.anchorMax = Vector2.one;
            priceRt.pivot = new Vector2(0.5f, 0.5f);
            priceRt.offsetMin = new Vector2(40f, 2f);
            priceRt.offsetMax = new Vector2(-8f, -2f);

            // 카드 전체가 클릭 대상
            button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = fillImg;
            ColorBlock cb = button.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.1f, 1.1f, 1.06f, 1f);
            cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            cb.disabledColor = new Color(0.5f, 0.5f, 0.54f, 0.85f);
            cb.fadeDuration = 0.08f;
            button.colors = cb;

            UIButtonJuice juice = root.gameObject.AddComponent<UIButtonJuice>();
            juice.highlightBorder = borderImg;
            juice.normalBorderColor = NyangrakUIKit.InkBlack;
            juice.hoverBorderColor = accent;

            ShopItemVisual visual = new ShopItemVisual
            {
                nameText = nameText,
                perkText = perkText,
                priceText = priceText,
                priceFill = pillFill,
                priceIcon = pillIcon
            };
            return visual;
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
        // 표시/갱신
        // ──────────────────────────────────────────────

        private void Update()
        {
            // GameManager가 늦게 생성되는 경우 재시도.
            if (_gm == null)
            {
                _gm = GameManager.Instance;
                if (_gm != null) Subscribe();
            }

            HandleCloseHotkeys();

            float dt = Time.unscaledDeltaTime;
            bool open = _panelTarget != null && _panelTarget.IsVisible;

            if (open && !_wasOpen)
            {
                _openedFrame = Time.frameCount;
                PlayOpenPop();
            }
            _wasOpen = open;

            if (open && _cardRoot != null)
            {
                if (_openT < 1f)
                {
                    _openT = Mathf.Min(1f, _openT + dt / 0.22f);
                    float scale = Mathf.LerpUnclamped(0.92f, 1f, EaseOutBack(_openT));
                    _cardRoot.localScale = new Vector3(scale, scale, 1f);
                }
                else if (_cardRoot.localScale != Vector3.one)
                {
                    _cardRoot.localScale = Vector3.one;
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

            if (_dialogTimer > 0f)
            {
                _dialogTimer -= dt;
                if (_dialogTimer <= 0f && _dialogText != null) _dialogText.text = DialogIdle;
            }
        }

        /// <summary>상점이 열려 있을 때 G / Esc로 직접 닫는다. (여는 G 입력이 즉시 닫지 않도록 프레임 가드)</summary>
        private void HandleCloseHotkeys()
        {
            if (_gm == null || _gm.CurrentState != GameState.Shop) return;

            // 상점을 연 프레임의 G 입력은 무시한다.
            if (_openedFrame == Time.frameCount) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            bool closePressed = kb.gKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame;
            if (!closePressed) return;

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            OnClose();
        }

        private void PlayOpenPop()
        {
            _openT = 0f;
            if (_cardRoot != null) _cardRoot.localScale = new Vector3(0.92f, 0.92f, 1f);

            _dialogTimer = 0f;
            if (_dialogText != null) _dialogText.text = DialogIdle;
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        private void RefreshUI()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            int caps = _gm.BottleCaps;

            if (bottleCapBalanceText != null)
            {
                bottleCapBalanceText.text = caps + "개";
            }

            bool hasPollock = _gm.HasPollockWeapon;
            bool allyMaxed = _gm.AllyCount >= GameManager.MaxAllyCount;

            UpdatePollockCard(hasPollock, caps);
            UpdateAllyCard(allyMaxed, caps);
            UpdateTunaCard(caps);
        }

        private void UpdatePollockCard(bool owned, int caps)
        {
            if (_pollockVisual == null) return;

            _pollockVisual.nameText.text = "북어포 몽둥이";
            _pollockVisual.perkText.text = owned
                ? "장착 중 · 평타 데미지 +50% · 사거리 증가"
                : "평타 데미지 +50% · 사거리 증가";
            if (pollockButtonText != null) pollockButtonText.text = _pollockVisual.perkText.text;

            SetPriceState(_pollockVisual, owned, false, caps >= pollockPrice, pollockPrice + "개");
            if (pollockButton != null) pollockButton.interactable = !owned && caps >= pollockPrice;
        }

        private void UpdateAllyCard(bool maxed, int caps)
        {
            if (_allyVisual == null) return;

            _allyVisual.nameText.text = "부하 고양이 영입";
            _allyVisual.perkText.text = maxed
                ? "냥떼 습격 " + _gm.AllyCount + "/" + GameManager.MaxAllyCount + "마리 · 최대 영입 완료"
                : "냥떼 습격 " + _gm.AllyCount + "/" + GameManager.MaxAllyCount + "마리 · 부하 고양이 영입";
            if (allyButtonText != null) allyButtonText.text = _allyVisual.perkText.text;

            SetPriceState(_allyVisual, false, maxed, caps >= allyPrice, allyPrice + "개");
            if (allyButton != null) allyButton.interactable = !maxed && caps >= allyPrice;
        }

        private void UpdateTunaCard(int caps)
        {
            if (_tunaVisual == null) return;

            _tunaVisual.nameText.text = "참치캔";
            _tunaVisual.perkText.text = "체력 50% 회복 · 보유 " + _gm.TunaCans + "개";
            if (tunaButtonText != null) tunaButtonText.text = _tunaVisual.perkText.text;

            SetPriceState(_tunaVisual, false, false, caps >= tunaPrice, tunaPrice + "개");
            if (tunaButton != null) tunaButton.interactable = caps >= tunaPrice;
        }

        private static void SetPriceState(
            ShopItemVisual visual, bool owned, bool maxed, bool affordable, string priceLabel)
        {
            if (visual == null || visual.priceText == null) return;

            if (maxed || owned)
            {
                if (visual.priceFill != null) visual.priceFill.color = NyangrakUIKit.JadeMint;
                visual.priceText.text = maxed ? "MAX" : "장착 완료";
                visual.priceText.color = NyangrakUIKit.InkBlack;
                visual.priceText.fontSize = maxed ? 22 : 18;

                // 아이콘이 사라지므로 텍스트를 태그 안쪽 가운데로 다시 정렬한다.
                visual.priceText.alignment = TextAnchor.MiddleCenter;
                RectTransform rt = visual.priceText.rectTransform;
                rt.offsetMin = new Vector2(8f, 2f);
                rt.offsetMax = new Vector2(-8f, -2f);

                if (visual.priceIcon != null) visual.priceIcon.gameObject.SetActive(false);
            }
            else if (affordable)
            {
                if (visual.priceFill != null) visual.priceFill.color = NyangrakUIKit.AsphaltLight;
                visual.priceText.text = priceLabel;
                visual.priceText.color = NyangrakUIKit.HazardYellow;
                visual.priceText.fontSize = 20;
                visual.priceText.alignment = TextAnchor.MiddleLeft;
                RectTransform rt = visual.priceText.rectTransform;
                rt.offsetMin = new Vector2(40f, 2f);
                rt.offsetMax = new Vector2(-8f, -2f);
                if (visual.priceIcon != null)
                {
                    visual.priceIcon.gameObject.SetActive(true);
                    visual.priceIcon.color = NyangrakUIKit.HazardYellow;
                }
            }
            else
            {
                if (visual.priceFill != null) visual.priceFill.color = new Color(0.15f, 0.16f, 0.20f, 0.96f);
                visual.priceText.text = priceLabel;
                visual.priceText.color = new Color(0.52f, 0.55f, 0.62f, 1f);
                visual.priceText.fontSize = 20;
                visual.priceText.alignment = TextAnchor.MiddleLeft;
                RectTransform rt = visual.priceText.rectTransform;
                rt.offsetMin = new Vector2(40f, 2f);
                rt.offsetMax = new Vector2(-8f, -2f);
                if (visual.priceIcon != null)
                {
                    visual.priceIcon.gameObject.SetActive(true);
                    visual.priceIcon.color = new Color(0.5f, 0.53f, 0.6f, 1f);
                }
            }
        }

        // ──────────────────────────────────────────────
        // 버튼 콜백
        // ──────────────────────────────────────────────

        private void OnBuyPollock()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            if (_gm.TryBuyPollockWeapon(pollockPrice)) PlayPurchaseFeedback();
            RefreshUI();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private void OnBuyAlly()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            if (_gm.TryBuyAllyCat(allyPrice)) PlayPurchaseFeedback();
            RefreshUI();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private void OnBuyTuna()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            if (_gm.TryBuyTunaCan(tunaPrice)) PlayPurchaseFeedback();
            RefreshUI();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private void PlayPurchaseFeedback()
        {
            _dialogTimer = 1.8f;
            if (_dialogText != null) _dialogText.text = DialogAfterBuy;
            _walletPunch = 1f;
        }

        private void OnClose()
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            _gm.CloseShop();
        }
    }
}
