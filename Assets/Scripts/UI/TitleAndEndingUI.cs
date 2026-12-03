using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Nyangrak
{
    /// <summary>
    /// 타이틀 화면 / 클리어 화면 / 게임오버 화면을 GameManager 상태에 맞춰 전환한다.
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

        private PanelTarget _titleTarget;
        private PanelTarget _victoryTarget;
        private PanelTarget _gameOverTarget;

        private float _statsTimer;
        private float _victoryTime;
        private int _victoryCaps;
        private int _victoryAllies;

        private void Awake()
        {
            ApplyFonts();
            CachePanels();
        }

        private void Start()
        {
            _gm = GameManager.Instance;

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

            ApplyFonts();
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
            _titleTarget = new PanelTarget(titlePanel, transform);
            _victoryTarget = new PanelTarget(victoryPanel, transform);
            _gameOverTarget = new PanelTarget(gameOverPanel, transform);
        }

        /// <summary>
        /// 패널이 이 컴포넌트를 포함하면 SetActive(false) 시 스크립트가 함께 꺼져
        /// 다시 켤 수 없게 되므로 CanvasGroup으로 표시/숨김을 처리한다.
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

            public bool IsVisible
            {
                get
                {
                    if (_go == null) return false;
                    return _group != null ? _group.alpha > 0.5f : _go.activeSelf;
                }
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

            _statsTimer = 0f;

            // 패널이 보이는 상태라면 0초부터 카운트업, 아니면 최종 값을 바로 표시한다.
            WriteVictoryStats(_victoryTarget != null && _victoryTarget.IsVisible ? 0f : _victoryTime);
        }

        private void Update()
        {
            if (_victoryTarget == null || !_victoryTarget.IsVisible) return;
            if (victoryStatsText == null) return;
            if (_statsTimer >= statsCountUpDuration) return;

            _statsTimer += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_statsTimer / Mathf.Max(0.01f, statsCountUpDuration));
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            WriteVictoryStats(_victoryTime * eased);
        }

        private void WriteVictoryStats(float displayedTime)
        {
            if (victoryStatsText == null) return;

            int minutes = Mathf.FloorToInt(displayedTime / 60f);
            float seconds = displayedTime - minutes * 60f;

            StringBuilder sb = new StringBuilder(160);
            sb.Append("<b>골목대장 등극!</b>\n\n");
            sb.Append($"클리어 시간 : {minutes:00}분 {seconds:00.0}초\n");
            sb.Append($"남은 병뚜껑 : {_victoryCaps}개\n");
            sb.Append($"냥떼 부하 : {_victoryAllies}마리\n\n");
            sb.Append("새로운 골목의 왕은 나비다!");

            victoryStatsText.text = sb.ToString();
            victoryStatsText.color = Color.Lerp(Color.white, victoryAccent, 0.35f);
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
