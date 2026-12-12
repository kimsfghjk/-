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
        [Tooltip("공격 히트까지의 예비 동작 시간(초).")]
        public float attackWindup = 0.12f;
        [Tooltip("공격 히트 시 대상에게 가하는 넉백 속도.")]
        public float attackKnockback = 2.5f;
        [Tooltip("소환 직후 점프 연출 지속 시간(초).")]
        public float summonHopDuration = 0.28f;

        private const float RepathInterval = 0.12f;

        /// <summary>경로 목적지가 0.35m 이상(제곱 0.1225) 바뀌었을 때만 재경로를 요청한다.</summary>
        private const float RepathMoveThresholdSqr = 0.35f * 0.35f;

        private NavMeshAgent _agent;
        private Transform _target;
        private IDamageable _targetDamageable;
        private EnemyAI _targetEnemy;
        private BossAI _targetBoss;

        private float _lifeTimer;
        private float _nextTargetSearch;
        private float _nextAttackTime;
        private float _nextRepathTime;
        private Vector3 _lastPathTarget;
        private bool _initialized;
        private bool _leaving;
        private int _punchToggle;
        private float _fallbackMoveAmount;

        private Coroutine _hopRoutine;

        // 부하 고양이는 공격 대상이 아니므로 IDamageable을 구현하지 않는다.
        // (플레이어 히트박스가 아군을 맞아도 피해가 들어가지 않는다.)
        public bool IsAlive => !_leaving;

        private bool AgentReady => _agent != null && _agent.enabled && _agent.isOnNavMesh;

        private void Awake()
        {
            // 기본 레이어(0)에 머물러 있으면 프로젝트 표준 Interactable 레이어를 재귀 적용한다.
            if (gameObject.layer == 0) NyangrakLayers.SetLayerRecursively(gameObject, NyangrakLayers.InteractableLayer);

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

        private void OnDisable()
        {
            if (_hopRoutine != null)
            {
                StopCoroutine(_hopRoutine);
                _hopRoutine = null;
            }
        }

        /// <summary>소환 직후 호출. 호출되지 않아도 기본 5초 뒤 자동 퇴장한다.</summary>
        public void Initialize(float duration = 5f)
        {
            this.duration = Mathf.Max(0.5f, duration);
            _lifeTimer = 0f;
            _leaving = false;
            _initialized = true;

            // 소환 위치가 NavMesh 밖이면 에이전트가 절대 따라오지 못하므로 가장 가까운 지점으로 워프한다.
            if (_agent != null && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
            {
                _agent.Warp(hit.position);
            }

            if (animator != null)
            {
                animator.ClearLoopAction();
                animator.PlayAction(CatAnimationAction.Jump, 0.35f);
            }

            // 소환된 자리에서 살짝 튀어오르는 연출 (NavMeshAgent가 있으면 에이전트가 위치를 지배하므로 생략)
            if (_agent == null)
            {
                if (_hopRoutine != null) StopCoroutine(_hopRoutine);
                _hopRoutine = StartCoroutine(SpawnHopRoutine());
            }
        }

        private IEnumerator SpawnHopRoutine()
        {
            // 시작 위치를 다시 스냅하지 않고, 현재 위치 기준의 오프셋만 더한다.
            float t = 0f;
            float hopTime = summonHopDuration;

            float previousOffset = 0f;
            while (t < hopTime)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / hopTime);
                float offset = Mathf.Sin(p * Mathf.PI) * spawnHopHeight;

                Vector3 pos = transform.position;
                pos.y += offset - previousOffset;
                transform.position = pos;
                previousOffset = offset;

                yield return null;
            }

            Vector3 end = transform.position;
            end.y -= previousOffset;
            transform.position = end;
            _hopRoutine = null;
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

            bool targetLost = _target != null && !IsTargetValid();
            if (Time.time >= _nextTargetSearch || targetLost)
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

                Vector3 target = _target.position;
                if (Time.time >= _nextRepathTime ||
                    (target - _lastPathTarget).sqrMagnitude > RepathMoveThresholdSqr)
                {
                    _nextRepathTime = Time.time + RepathInterval;
                    _lastPathTarget = target;
                    _agent.SetDestination(target);
                }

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

            float windup = attackWindup;
            float t = 0f;
            while (t < windup)
            {
                if (_leaving || !IsGameplayActive() || !IsTargetValid())
                {
                    yield break;
                }
                t += Time.deltaTime;
                yield return null;
            }

            if (_leaving || !IsGameplayActive() || !IsTargetValid())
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
            knockback = knockback.sqrMagnitude > 0.0001f
                ? knockback.normalized * attackKnockback
                : transform.forward * attackKnockback;

            // 보스는 슈퍼아머(패턴 시전 중 경직 면역)를 유지하고, 일반 적만 경직시킨다.
            bool isStagger = _targetBoss == null;
            _targetDamageable?.TakeDamage(attackDamage, hitPoint, knockback, 0f, isStagger);

            VFXHelper.SpawnFloatingText(
                hitPoint + Vector3.up * 1.0f,
                Random.value > 0.5f ? "냥!" : "퍽!",
                new Color(0.65f, 1f, 0.75f));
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

            // 살아있는 일반 적 중 가장 가까운 대상 (정적 레지스트리 순회 → GC 없음)
            foreach (EnemyAI enemy in EnemyAI.ActiveEnemies)
            {
                if (enemy == null || !enemy.IsAlive) continue;
                if (enemy.transform.IsChildOf(transform)) continue;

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
            BossAI boss = GameManager.Instance != null ? GameManager.Instance.boss : null;
            if (boss == null) return;
            if (!boss.IsAlive || !boss.IsActive) return;

            float bossDist = FlatDistance(origin, boss.transform.position);
            if (bossDist < bestDist)
            {
                _target = boss.transform;
                _targetBoss = boss;
                _targetDamageable = boss;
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
