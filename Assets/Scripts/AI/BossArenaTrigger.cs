using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// 보스 구역 진입 트리거. 플레이어가 들어오면 1회만 보스 인트로를 시작한다.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BossArenaTrigger : MonoBehaviour
    {
        public BossAI targetBoss;

        [Tooltip("체크하면 보스 인트로 시작 시 보스 구역 입구를 막아 되돌아가지 못하게 한다.")]
        public bool closeEntranceBehind = false;
        public Collider entranceBlocker;

        private bool _triggered;

        private void Reset()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void Awake()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            ResolveBoss();
        }

        private void Start()
        {
            ResolveBoss();
        }

        private void ResolveBoss()
        {
            if (targetBoss != null) return;

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.boss != null) targetBoss = gm.boss;
            if (targetBoss == null) targetBoss = FindAnyObjectByType<BossAI>();
        }

        private void OnTriggerEnter(Collider other)
        {
            TryTrigger(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryTrigger(other);
        }

        private void TryTrigger(Collider other)
        {
            if (_triggered || other == null) return;

            PlayerController player = other.GetComponent<PlayerController>();
            if (player == null) player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.IsAlive) return;

            if (targetBoss == null) ResolveBoss();
            if (targetBoss == null) return;

            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            if (gm.CurrentState != GameState.Playing) return;

            _triggered = true;

            if (closeEntranceBehind && entranceBlocker != null)
            {
                entranceBlocker.enabled = true;
            }

            gm.TriggerBossIntro(targetBoss);
        }

        private void OnDrawGizmos()
        {
            var col = GetComponent<Collider>();
            if (col == null) return;

            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            if (col is BoxCollider box)
            {
                Gizmos.DrawCube(box.center, box.size);
            }
            else if (col is SphereCollider sphere)
            {
                Gizmos.DrawSphere(sphere.center, sphere.radius);
            }
        }
    }
}
