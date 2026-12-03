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
        public float magnetSpeed = 11f;
        public float spinSpeed = 200f;
        public float bobHeight = 0.12f;
        public float bobSpeed = 2.2f;

        private Vector3 _basePosition;
        private float _bobPhase;
        private float _spinAngle;
        private Transform _player;
        private bool _magnetized;
        private bool _collected;

        private void Awake()
        {
            // 어떤 프리팹에서 생성되든 플레이어 이동을 막지 않도록 트리거로 통일한다.
            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null) colliders[i].isTrigger = true;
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
            _bobPhase = Random.Range(0f, Mathf.PI * 2f);
            _spinAngle = transform.eulerAngles.y;
        }

        private void Update()
        {
            if (_collected) return;

            bool magnetized = TryMagnet();
            if (_collected) return;

            if (!magnetized)
            {
                _bobPhase += bobSpeed * Time.deltaTime;
                float bob = Mathf.Sin(_bobPhase) * bobHeight;
                transform.position = _basePosition + Vector3.up * bob;
            }

            _spinAngle = Mathf.Repeat(_spinAngle + spinSpeed * Time.deltaTime, 360f);
            transform.rotation = Quaternion.Euler(20f, _spinAngle, 0f);
        }

        private bool TryMagnet()
        {
            Transform player = ResolvePlayer();
            if (player == null) return false;

            // 수평 거리 기준: 머리 위 높이 차이 때문에 자석이 늦게 걸리지 않도록.
            Vector3 flatDelta = player.position - transform.position;
            flatDelta.y = 0f;
            float playerDistance = flatDelta.magnitude;

            if (!_magnetized && playerDistance > magnetRadius) return false;

            _magnetized = true;

            // 가까울수록 조금 느려지며 플레이어 몸통 쪽으로 빨려 들어간다.
            Vector3 target = player.position + Vector3.up * 0.9f;
            float speed = Mathf.Lerp(
                magnetSpeed,
                magnetSpeed * 0.35f,
                Mathf.Clamp01(playerDistance / Mathf.Max(0.01f, magnetRadius)));

            transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);

            Vector3 collectDelta = player.position - transform.position;
            collectDelta.y = 0f;
            if (collectDelta.magnitude <= collectRadius)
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
            if (other.GetComponentInParent<PlayerController>() == null) return;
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
    }
}
