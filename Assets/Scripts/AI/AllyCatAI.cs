using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace Nyangrak
{
    /// <summary>
    /// F키 '냥떼 습격'으로 소환되는 박스 투구 부하 고양이.
    /// 가장 가까운 적(일반 적 우선, 없으면 활성 보스)에게 돌진해 연타하고 시간이 끝나면 퇴장한다.
    /// </summary>
    public class AllyCatAI : MonoBehaviour
    {
        [Header("기획서 스펙")]
        public float duration = 5f;
        public float moveSpeed = 8.5f;
        public float attackRange = 1.8f;
        public float attackInterval = 0.45f;
        public float attackDamage = 12f;

        [Header("참조")]
        public CatProceduralAnimator animator;

        [Header("행동 튜닝")]
        public float turnSpeed = 16f;
        public float targetRefreshInterval = 0.35f;
        public float spawnHopHeight = 0.6f;

        private NavMeshAgent _agent;
        private Transform _target;
        private IDamageable _targetDamageable;
        private EnemyAI _targetEnemy;
        private BossAI _targetBoss;

        private float _lifeTimer;
        private float _nextTargetSearch;
        private float _nextAttackTime;
        private bool _initialized;
        private bool _leaving;
        private int _punchToggle;
        private float _fallbackMoveAmount;

        // 부하 고양이는 공격 대상이 아니므로 IDamageable을 구현하지 않는다.
        // (플레이어 히트박스가 아군을 맞아도 피해가 들어가지 않는다.)
        public bool IsAlive => !_leaving;

        private bool AgentReady => _agent != null && _agent.enabled && _agent.isOnNavMesh;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<CatProceduralAnimator>(true);
            _agent = GetComponent<NavMeshAgent>();

            if (_agent != null)
            {
                _agent.updateRotation = false;
                _agent.speed = moveSpeed;
                _agent.stoppingDistance = Mathf.Max(0.1f, attackRange * 0.75f);
            }
        }

        private void OnEnable()
        {
            _nextAttackTime = 0f;
            _nextTargetSearch = 0f;
        }

        /// <summary>소환 직후 호출. 호출되지 않아도 기본 5초 뒤 자동 퇴장한다.</summary>
        public void Initialize(float duration = 5f)
        {
            this.duration = Mathf.Max(0.5f, duration);
            _lifeTimer = 0f;
            _leaving = false;
            _initialized = true;

            if (animator != null)
            {
                animator.ClearLoopAction();
                animator.PlayAction(CatAnimationAction.Jump, 0.35f);
            }

            // 소환된 자리에서 살짝 튀어오르는 연출 (NavMeshAgent가 있으면 에이전트가 위치를 지배하므로 생략)
            if (_agent == null) StartCoroutine(SpawnHopRoutine());
        }

        private IEnumerator SpawnHopRoutine()
        {
            Vector3 start = transform.position;
            float t = 0f;
            const float HopTime = 0.28f;

            while (t < HopTime)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / HopTime);
                Vector3 pos = start;
                pos.y += Mathf.Sin(p * Mathf.PI) * spawnHopHeight;
                transform.position = pos;
                yield return null;
            }

            transform.position = start;
        }

        private void Update()
        {
            if (_leaving) return;

            float dt = Time.deltaTime;

            if (!_initialized)
            {
                // Initialize가 호출되지 않은 경우에도 5초 뒤 퇴장.
                _lifeTimer += dt;
                if (_lifeTimer >= duration) Leave();
                return;
            }

            if (!IsGameplayActive())
            {
                StopMoving();
                UpdateLocomotionAnim();
                return;
            }

            _lifeTimer += dt;
            if (_lifeTimer >= duration)
            {
                Leave();
                return;
            }

            if (Time.time >= _nextTargetSearch || !IsTargetValid())
            {
                _nextTargetSearch = Time.time + targetRefreshInterval;
                AcquireTarget();
            }

            if (_target == null)
            {
                StopMoving();
                UpdateLocomotionAnim();
                return;
            }

            Vector3 toTarget = _target.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;

            FaceDirection(toTarget, dt);

            if (dist > attackRange)
            {
                Charge(toTarget);
            }
            else
            {
                StopMoving();
                if (Time.time >= _nextAttackTime)
                {
                    _nextAttackTime = Time.time + attackInterval;
                    StartCoroutine(AttackRoutine());
                }
            }

            UpdateLocomotionAnim();
        }

        #region 이동

        private void Charge(Vector3 toTarget)
        {
            if (AgentReady)
            {
                _agent.isStopped = false;
                _agent.speed = moveSpeed;
                _agent.SetDestination(_target.position);
                _fallbackMoveAmount = _agent.velocity.magnitude;
            }
            else if (toTarget.sqrMagnitude > 0.0001f)
            {
                float step = moveSpeed * Time.deltaTime;
                float move = Mathf.Min(step, toTarget.magnitude);
                transform.position += toTarget.normalized * move;
                _fallbackMoveAmount = move / Mathf.Max(0.0001f, Time.deltaTime);
            }
        }

        private void StopMoving()
        {
            _fallbackMoveAmount = 0f;
            if (AgentReady)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
        }

        private void FaceDirection(Vector3 dir, float dt)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                Quaternion.LookRotation(dir),
                Mathf.Clamp01(turnSpeed * dt));
        }

        private void UpdateLocomotionAnim()
        {
            if (animator == null) return;
            float speed = AgentReady ? _agent.velocity.magnitude : _fallbackMoveAmount;
            animator.SetMoveSpeed(Mathf.Clamp01(speed / Mathf.Max(0.01f, moveSpeed)));
        }

        #endregion

        #region 공격

        private IEnumerator AttackRoutine()
        {
            _punchToggle = 1 - _punchToggle;
            bool alternate = _punchToggle == 0;

            animator?.PlayAction(alternate ? CatAnimationAction.Punch1 : CatAnimationAction.Punch2, 0.3f);
            SoundManager.Instance?.PlayPunch();

            yield return new WaitForSeconds(0.12f);

            if (_leaving || !IsTargetValid())
            {
                yield break;
            }

            Vector3 flat = _target.position - transform.position;
            flat.y = 0f;
            if (flat.magnitude > attackRange * 1.6f)
            {
                yield break;
            }

            Vector3 hitPoint = _target.position + Vector3.up * 0.9f;
            Vector3 knockback = (_target.position - transform.position);
            knockback.y = 0f;
            knockback = knockback.sqrMagnitude > 0.0001f ? knockback.normalized * 2.5f : transform.forward * 2.5f;

            _targetDamageable?.TakeDamage(attackDamage, hitPoint, knockback, 0f, true);

            VFXHelper.SpawnHitSpark(hitPoint, new Color(0.55f, 1f, 0.65f), 7);
            VFXHelper.SpawnFloatingText(
                hitPoint + Vector3.up * 1.0f,
                Random.value > 0.5f ? "냥!" : "퍽!",
                new Color(0.65f, 1f, 0.75f));
            SoundManager.Instance?.PlayHit();
        }

        #endregion

        #region 타겟 탐색

        private bool IsTargetValid()
        {
            if (_target == null) return false;

            if (_targetBoss != null) return _targetBoss.IsActive && _targetBoss.IsAlive;
            if (_targetEnemy != null) return _targetEnemy.IsAlive;

            return _targetDamageable != null && _targetDamageable.IsAlive;
        }

        private void AcquireTarget()
        {
            ClearTarget();

            Vector3 origin = transform.position;
            float bestDist = float.MaxValue;

            // 살아있는 일반 적 중 가장 가까운 대상
            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsInactive.Exclude);
            foreach (var enemy in enemies)
            {
                if (enemy == null || !enemy.IsAlive) continue;
                if (enemy.transform.IsChildOf(transform.root)) continue;

                float dist = FlatDistance(origin, enemy.transform.position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    _target = enemy.transform;
                    _targetEnemy = enemy;
                    _targetDamageable = enemy;
                }
            }

            if (_target != null) return;

            // 일반 적이 없으면 활성화된 보스
            BossAI[] bosses = FindObjectsByType<BossAI>(FindObjectsInactive.Exclude);
            foreach (var boss in bosses)
            {
                if (boss == null || !boss.IsActive || !boss.IsAlive) continue;

                float dist = FlatDistance(origin, boss.transform.position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    _target = boss.transform;
                    _targetBoss = boss;
                    _targetDamageable = boss;
                }
            }
        }

        private void ClearTarget()
        {
            _target = null;
            _targetEnemy = null;
            _targetBoss = null;
            _targetDamageable = null;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        #endregion

        private void Leave()
        {
            if (_leaving) return;
            _leaving = true;

            StopMoving();
            StopAllCoroutines();

            VFXHelper.SpawnDustPuff(transform.position);

            if (animator != null)
            {
                animator.SetMoveSpeed(0f);
                animator.SetLoopAction(CatAnimationAction.Dead);
            }

            Destroy(gameObject);
        }

        private static bool IsGameplayActive()
        {
            return GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.5f, 1f, 0.6f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
    }
}
