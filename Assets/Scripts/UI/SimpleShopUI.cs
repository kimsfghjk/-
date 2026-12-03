using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// 암거래상 '양말이'의 간이 상점 (3버튼 팝업).
    /// GameManager 상태/재화 이벤트에 맞춰 패널 표시와 버튼 문구를 자동 갱신한다.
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
        private PanelTarget _panelTarget;
        private bool _refreshQueued;

        private void Awake()
        {
            ApplyFonts();
            _panelTarget = new PanelTarget(shopPanel, transform);
        }

        private void Start()
        {
            _gm = GameManager.Instance;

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

            ApplyFonts();
            Subscribe();
            RefreshUI();

            // 씬 편집 중 패널이 켜져 있어도 실제 게임 상태에 맞춰 시작한다.
            if (_gm != null) _panelTarget.Set(_gm.CurrentState == GameState.Shop);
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

        /// <summary>
        /// shopPanel이 이 컴포넌트를 포함하면 SetActive(false) 시 스크립트가 함께 꺼져
        /// 상점을 다시 열 수 없게 되므로 CanvasGroup으로 표시/숨김을 처리한다.
        /// </summary>
        private sealed class PanelTarget
        {
            private readonly GameObject _go;
            private readonly CanvasGroup _group;

            public PanelTarget(GameObject go, Transform self)
            {
                _go = go;
                if (go == null) return;

                bool containsSelf = go.transform == self || self.IsChildOf(go.transform);
                if (!containsSelf) return;

                _group = go.GetComponent<CanvasGroup>();
                if (_group == null) _group = go.AddComponent<CanvasGroup>();
            }

            public void Set(bool visible)
            {
                if (_go == null) return;

                if (_group != null)
                {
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
            _panelTarget.Set(state == GameState.Shop);
            RefreshUI();

            if (state == GameState.Playing && EventSystem.current != null)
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
        // 표시/갱신
        // ──────────────────────────────────────────────

        private void RefreshUI()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            int caps = _gm.BottleCaps;

            if (bottleCapBalanceText != null)
            {
                bottleCapBalanceText.text = $"보유 병뚜껑: {caps}개";
            }

            bool hasPollock = _gm.HasPollockWeapon;
            bool allyMaxed = _gm.AllyCount >= GameManager.MaxAllyCount;

            UpdatePollockButton(hasPollock, caps);
            UpdateAllyButton(allyMaxed, caps);
            UpdateTunaButton(caps);
        }

        private void UpdatePollockButton(bool owned, int caps)
        {
            if (pollockButtonText != null)
            {
                pollockButtonText.text = owned
                    ? "북어포 몽둥이 [장착 완료]"
                    : $"북어포 몽둥이 장착 ({pollockPrice}개)\n평타 데미지 +50% & 사거리↑";
            }

            SetButtonState(pollockButton, interactable: !owned && caps >= pollockPrice);
        }

        private void UpdateAllyButton(bool maxed, int caps)
        {
            if (allyButtonText != null)
            {
                allyButtonText.text = maxed
                    ? "[최대 영입 완료]"
                    : $"부하 고양이 영입 ({allyPrice}개)\n냥떼 습격 {_gm.AllyCount}/{GameManager.MaxAllyCount}마리";
            }

            SetButtonState(allyButton, interactable: !maxed && caps >= allyPrice);
        }

        private void UpdateTunaButton(int caps)
        {
            if (tunaButtonText != null)
            {
                tunaButtonText.text = $"참치캔 구매 ({tunaPrice}개)\n체력 50% 회복 (보유: {_gm.TunaCans}개)";
            }

            SetButtonState(tunaButton, interactable: caps >= tunaPrice);
        }

        private static void SetButtonState(Button button, bool interactable)
        {
            if (button != null) button.interactable = interactable;
        }

        // ──────────────────────────────────────────────
        // 버튼 콜백
        // ──────────────────────────────────────────────

        private void OnBuyPollock()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            _gm.TryBuyPollockWeapon(pollockPrice);
            RefreshUI();
        }

        private void OnBuyAlly()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            _gm.TryBuyAllyCat(allyPrice);
            RefreshUI();
        }

        private void OnBuyTuna()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            _gm.TryBuyTunaCan(tunaPrice);
            RefreshUI();
        }

        private void OnClose()
        {
            if (_gm == null) _gm = GameManager.Instance;
            if (_gm == null) return;

            _gm.CloseShop();
        }
    }
}
