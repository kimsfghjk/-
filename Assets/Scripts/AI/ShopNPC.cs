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
        public string interactMessage = "[G] 양말이 간이 암시장 열기";
        public float turnSpeed = 6f;

        [Header("참조")]
        public CatProceduralAnimator animator;
        public Transform player;

        private Transform _playerTransform;
        private PlayerController _playerController;
        private bool _promptVisible;
        private float _nextPlayerSearchTime;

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
                return;
            }

            float dist = _playerTransform != null
                ? FlatDistance(_playerTransform.position)
                : float.MaxValue;
            bool playerNear = dist <= interactRange;
            bool playerBusy = _playerController != null && !CanInteract(_playerController);

            if (state == GameState.Playing)
            {
                SetPrompt(playerNear && !playerBusy);
            }
            else
            {
                SetPrompt(false);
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
            SetPrompt(false);
        }

        private void SetPrompt(bool visible)
        {
            if (_promptVisible == visible) return;
            _promptVisible = visible;
            GameManager.Instance?.SetInteractPrompt(visible, visible ? interactMessage : string.Empty);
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
