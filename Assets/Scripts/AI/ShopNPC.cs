using UnityEngine;
using UnityEngine.InputSystem;

namespace Nyangrak
{
    /// <summary>
    /// 암거래상 '양말이'. 플레이어가 가까이 오면 G 상호작용 프롬프트를 띄우고,
    /// G로 상점을 연다. 상점 닫기는 SimpleShopUI가 담당한다(중복 처리 방지).
    /// </summary>
    public class ShopNPC : MonoBehaviour
    {
        private const float MissingPlayerSearchInterval = 0.5f;

        public float interactRange = 3.6f;
        public string interactMessage = $"[{NyangrakGameplayRules.KeyLabelShop}] 양말이 간이 암시장 열기";
        public float turnSpeed = 6f;

        [Header("참조")]
        public CatProceduralAnimator animator;
        public Transform player;

        private Transform _playerTransform;
        private PlayerController _playerController;
        private bool _promptVisible;
        private float _nextPlayerSearchTime;

        private string _lastPromptText = string.Empty;

        // 프롬프트 문자열은 병뚜껑/최저가가 바뀔 때만 다시 만든다.
        private string _cachedPromptText;
        private int _cachedCaps = int.MinValue;
        private int _cachedMinPrice = int.MinValue;

        // 가격은 SimpleShopUI의 Inspector 값을 그대로 따라간다(씬에 없으면 기본 가격 폴백).
        // 상수 복사본을 두지 않아 상점 UI 가격 변경이 "거래 가능!" 프롬프트와 항상 동기화된다.
        private SimpleShopUI _shopUI;
        private bool _shopUIResolved;

        private int PollockPrice => ResolveShopUI() != null ? _shopUI.pollockPrice : NyangrakGameplayRules.DefaultPollockPrice;
        private int AllyPrice => ResolveShopUI() != null ? _shopUI.allyPrice : NyangrakGameplayRules.DefaultAllyPrice;
        private int TunaPrice => ResolveShopUI() != null ? _shopUI.tunaPrice : NyangrakGameplayRules.DefaultTunaPrice;

        /// <summary>SimpleShopUI를 한 번만 찾아 캐시한다(비활성 상점 UI도 포함).</summary>
        private SimpleShopUI ResolveShopUI()
        {
            if (_shopUIResolved) return _shopUI;
            _shopUIResolved = true;
            _shopUI = FindAnyObjectByType<SimpleShopUI>(FindObjectsInactive.Include);
            return _shopUI;
        }

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<CatProceduralAnimator>(true);
        }

        private void Update()
        {
            EnsurePlayer();

            GameManager gm = GameManager.Instance;
            GameState state = gm != null ? gm.CurrentState : GameState.Playing;

            // 상점 상태에서는 GameManager.OpenShop이 이미 프롬프트를 껐다.
            // SetInteractPrompt를 다시 호출하면 중복 이벤트가 되므로 내부 상태만 맞춘다.
            if (state == GameState.Shop)
            {
                _promptVisible = false;
                _lastPromptText = string.Empty;
                return;
            }

            float dist = _playerTransform != null
                ? FlatDistance(_playerTransform.position)
                : float.MaxValue;
            bool playerNear = dist <= interactRange;
            bool playerBusy = _playerController != null && !CanInteract(_playerController);

            if (state == GameState.Playing && playerNear && !playerBusy)
            {
                SetPrompt(true, BuildPromptText(gm));
            }
            else
            {
                SetPrompt(false, string.Empty);
            }

            if (state != GameState.Playing) return;

            if (playerNear && !playerBusy)
            {
                if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
                {
                    gm?.OpenShop();
                }
            }

            if (animator != null) animator.SetMoveSpeed(0f);
        }

        private static bool CanInteract(PlayerController controller)
        {
            if (!controller.IsAlive) return false;
            if (controller.IsWallRunning) return false;
            if (controller.CurrentState == PlayerState.Skill) return false;
            if (controller.CurrentState == PlayerState.Attack) return false;
            return true;
        }

        private void LateUpdate()
        {
            if (_playerTransform == null) return;

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.CurrentState == GameState.Shop) return;

            if (FlatDistance(_playerTransform.position) > interactRange * 1.35f) return;

            Vector3 dir = _playerTransform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                Quaternion.LookRotation(dir),
                Mathf.Clamp01(turnSpeed * Time.deltaTime));
        }

        private void OnDisable()
        {
            SetPrompt(false, string.Empty);
            _lastPromptText = string.Empty;
        }

        private void SetPrompt(bool visible, string text)
        {
            if (!visible)
            {
                _lastPromptText = string.Empty;
                if (!_promptVisible) return;

                _promptVisible = false;
                GameManager.Instance?.SetInteractPrompt(false, string.Empty);
                return;
            }

            // 표시 상태와 문구가 그대로면 이벤트를 다시 쏘지 않는다(매 프레임 스팸 방지).
            if (_promptVisible && _lastPromptText == text) return;

            _promptVisible = true;
            _lastPromptText = text;
            GameManager.Instance?.SetInteractPrompt(true, text);
        }

        /// <summary>
        /// 현재 병뚜껑/보유 상태를 반영한 상호작용 문구. 값이 그대로면 캐시를 돌려주어
        /// 근접 중 매 프레임 문자열을 새로 만들지 않는다.
        /// </summary>
        private string BuildPromptText(GameManager gm)
        {
            if (gm == null) return interactMessage;

            int caps = gm.BottleCaps;
            int minPrice = MinAvailablePrice(gm);

            if (_cachedPromptText != null && _cachedCaps == caps && _cachedMinPrice == minPrice)
            {
                return _cachedPromptText;
            }

            _cachedCaps = caps;
            _cachedMinPrice = minPrice;
            string keyLabel = NyangrakGameplayRules.KeyLabelShop;
            _cachedPromptText = caps >= minPrice
                ? $"[{keyLabel}] 양말이 암시장 열기 · 병뚜껑 {caps}개 (거래 가능!)"
                : $"[{keyLabel}] 양말이 암시장 열기 · 병뚜껑 {caps}개";
            return _cachedPromptText;
        }

        /// <summary>지금 재고가 있는 아이템 중 가장 싼 가격.</summary>
        private int MinAvailablePrice(GameManager gm)
        {
            int min = TunaPrice;
            if (!gm.HasPollockWeapon && PollockPrice < min) min = PollockPrice;
            if (gm.AllyCount < GameManager.MaxAllyCount && AllyPrice < min) min = AllyPrice;
            return min;
        }

        private void EnsurePlayer()
        {
            if (_playerTransform != null)
            {
                if (_playerController == null) _playerController = _playerTransform.GetComponent<PlayerController>();
                return;
            }

            if (Time.time < _nextPlayerSearchTime) return;
            _nextPlayerSearchTime = Time.time + MissingPlayerSearchInterval;

            GameManager gm = GameManager.Instance;
            if (player != null) _playerTransform = player;
            else if (gm != null && gm.player != null) _playerTransform = gm.player.transform;
            else
            {
                PlayerController found = FindAnyObjectByType<PlayerController>();
                if (found != null) _playerTransform = found.transform;
            }

            if (_playerTransform != null)
            {
                _playerController = _playerTransform.GetComponent<PlayerController>();
            }
        }

        private float FlatDistance(Vector3 worldPos)
        {
            Vector3 d = worldPos - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.35f, 0.85f, 1f, 0.85f);
            Gizmos.DrawWireSphere(transform.position, interactRange);
        }
    }
}
