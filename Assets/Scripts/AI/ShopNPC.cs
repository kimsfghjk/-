using UnityEngine;
using UnityEngine.InputSystem;

namespace Nyangrak
{
    /// <summary>
    /// 암거래상 '양말이'. 플레이어가 가까이 오면 G 상호작용 프롬프트를 띄우고,
    /// G로 상점을 열고, 상점 상태에서는 G/Esc로 닫는다.
    /// </summary>
    public class ShopNPC : MonoBehaviour
    {
        public float interactRange = 3.6f;
        public string interactMessage = "[G] 양말이 간이 암시장 열기";
        public float turnSpeed = 6f;

        [Header("참조")]
        public CatProceduralAnimator animator;
        public Transform player;

        private Transform _playerTransform;
        private bool _promptVisible;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<CatProceduralAnimator>(true);
        }

        private void Update()
        {
            EnsurePlayer();

            GameManager gm = GameManager.Instance;
            GameState state = gm != null ? gm.CurrentState : GameState.Playing;

            float dist = _playerTransform != null
                ? FlatDistance(_playerTransform.position)
                : float.MaxValue;
            bool playerNear = dist <= interactRange;

            // 상점이 아닌 상태에서는 범위 안에 있을 때만 프롬프트를 켠다.
            // Shop 상태에서는 GameManager.OpenShop이 프롬프트를 끄므로 건드리지 않는다.
            if (state == GameState.Playing)
            {
                SetPrompt(playerNear);
            }
            else
            {
                SetPrompt(false);
            }

            if (state == GameState.Shop)
            {
                bool gPressed = Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;
                bool escPressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
                if (gPressed || escPressed)
                {
                    _promptVisible = false; // 다음 프레임에 범위 내라면 프롬프트를 다시 켠다.
                    gm?.CloseShop();
                }
                return;
            }

            if (state != GameState.Playing) return;

            if (playerNear)
            {
                if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
                {
                    gm?.OpenShop();
                }
            }

            if (animator != null) animator.SetMoveSpeed(0f);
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
            if (_playerTransform != null) return;

            GameManager gm = GameManager.Instance;
            if (player != null) _playerTransform = player;
            else if (gm != null && gm.player != null) _playerTransform = gm.player.transform;
            else
            {
                PlayerController found = FindAnyObjectByType<PlayerController>();
                if (found != null) _playerTransform = found.transform;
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
