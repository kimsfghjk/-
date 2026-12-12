using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// 바닥에 떨어진 병뚜껑 픽업.
    /// 제자리에서 회전/부유하다가 플레이어가 가까워지면 자석처럼 끌려가
    /// 자동으로 획득된다. 별도 인스펙터 연결 없이 동작한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class BottleCapPickup : MonoBehaviour
    {
        [Header("획득")]
        public int capAmount = 10;

        [Header("자석 / 부유 연출")]
        [Tooltip("이 거리 안에 플레이어가 들어오면 자석처럼 끌려온다.")]
        public float magnetRadius = 3.5f;
        [Tooltip("이 거리 안으로 들어오면 즉시 획득 처리한다.")]
        public float collectRadius = 1.0f;
        public float magnetSpeed = 10.5f;
        public float spinSpeed = 200f;
        public float bobHeight = 0.12f;
        public float bobSpeed = 2.2f;
        [Tooltip("자석에 붙은 뒤 초당 가속되는 끌림 속도.")]
        [SerializeField] private float magnetAcceleration = 8f;
        [Tooltip("플레이어 발 기준 수직 획득 판정 허용 오차.")]
        [SerializeField] private float collectVerticalTolerance = 1.8f;
        [Tooltip("자석 목표 지점이 되는 플레이어 가슴 높이 오프셋.")]
        [SerializeField] private float targetChestHeight = 0.9f;

        private Vector3 _basePosition;
        private float _bobPhase;
        private float _spinAngle;
        private Transform _player;
        private IDamageable _playerDamageable;
        private float _magnetTime;
        private bool _magnetized;
        private bool _collected;
        private bool _basePositionCaptured;

        private void Awake()
        {
            // 어떤 프리팹에서 생성되든 플레이어 이동을 막지 않도록 트리거로 통일한다.
            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null) continue;

                // MeshCollider는 convex가 아니면 트리거 이벤트를 받지 못한다.
                // (읽기 불가 메시는 convex 전환이 불가능하므로 실패해도 무시한다.)
                if (col is MeshCollider meshCollider && !meshCollider.convex)
                {
                    try
                    {
                        meshCollider.convex = true;
                    }
                    catch
                    {
                        // 읽기 불가 메시: 트리거 설정만 유지한다.
                    }
                }
                col.isTrigger = true;
            }

            // CharacterController/정적 콜라이더 어느 쪽과 닿아도 Trigger 이벤트가 오도록.
            if (!TryGetComponent(out Rigidbody body))
            {
                body = gameObject.AddComponent<Rigidbody>();
            }

            body.isKinematic = true;
            body.useGravity = false;
        }

        private void Start()
        {
            // 스폰 위치를 기준으로 둥둥 떠다닌다. (Instantiate 직후 위치가 확정된 뒤 캡처)
            _basePosition = transform.position;
            _basePositionCaptured = true;
            _bobPhase = Random.Range(0f, Mathf.PI * 2f);
            _spinAngle = transform.eulerAngles.y;
        }

        private void Update()
        {
            if (_collected) return;

            bool magnetized = TryMagnet();
            if (_collected) return;

            // 한 번 자석에 붙은 뒤에는(상점/일시정지로 잠시 멈춰도) 원위치로 스냅되지 않게 한다.
            if (!magnetized && !_magnetized)
            {
                if (_basePositionCaptured)
                {
                    _bobPhase += bobSpeed * Time.deltaTime;
                    float bob = Mathf.Sin(_bobPhase) * bobHeight;
                    transform.position = _basePosition + Vector3.up * bob;
                }
            }

            _spinAngle = Mathf.Repeat(_spinAngle + spinSpeed * Time.deltaTime, 360f);
            transform.rotation = Quaternion.Euler(20f, _spinAngle, 0f);
        }

        private bool TryMagnet()
        {
            if (!IsGameplayActive()) return _magnetized;

            Transform player = ResolvePlayer();
            if (player == null) return _magnetized;

            if (_playerDamageable == null ||
                (_playerDamageable is UnityEngine.Object playerObj && playerObj == null))
            {
                _playerDamageable = player.GetComponent<IDamageable>();
            }
            if (_playerDamageable != null && !_playerDamageable.IsAlive) return _magnetized;

            // 수평 거리 기준: 머리 위 높이 차이 때문에 자석이 늦게 걸리지 않도록.
            Vector3 flatDelta = player.position - transform.position;
            flatDelta.y = 0f;
            float playerDistance = flatDelta.magnitude;

            if (!_magnetized && playerDistance > magnetRadius) return false;

            _magnetized = true;
            _magnetTime += Time.deltaTime;

            // 끌려오는 속도가 점점 붙어서 손에 빨려 들어오는 느낌을 준다.
            Vector3 target = player.position + Vector3.up * targetChestHeight;
            float speed = magnetSpeed + _magnetTime * magnetAcceleration;
            transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);

            // 3D 거리(Y 포함)로 판정해야 발밑을 스쳐 지나가거나 머리 위에서 줍는 일이 없다.
            Vector3 toChest = player.position + Vector3.up * targetChestHeight - transform.position;
            Vector3 toFeet = player.position - transform.position;
            float vertical = Mathf.Abs(toFeet.y);
            if (vertical <= collectVerticalTolerance &&
                (toChest.magnitude <= collectRadius || toFeet.magnitude <= collectRadius))
            {
                Collect();
            }

            return true;
        }

        private Transform ResolvePlayer()
        {
            if (_player != null) return _player;

            GameManager manager = GameManager.Instance;
            if (manager != null && manager.player != null)
            {
                _player = manager.player.transform;
            }

            return _player;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_collected || other == null) return;
            if (!IsGameplayActive()) return;

            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.IsAlive) return;

            Collect();
        }

        private void Collect()
        {
            if (_collected) return;
            _collected = true;

            Vector3 pickupPosition = transform.position;

            GameManager.Instance?.AddBottleCaps(capAmount);

            VFXHelper.SpawnFloatingText(pickupPosition + Vector3.up, $"+{capAmount} 병뚜껑!", Color.yellow);
            VFXHelper.SpawnHitSpark(pickupPosition, Color.yellow, 8);

            Destroy(gameObject);
        }

        private static bool IsGameplayActive()
        {
            return GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing;
        }
    }
}
