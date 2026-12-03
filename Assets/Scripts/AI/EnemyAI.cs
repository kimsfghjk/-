using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace Nyangrak
{
    /// <summary>
    /// 1구간 일반 적대 고양이.
    /// NavMeshAgent가 준비되지 않은 상황(NavMesh 미탐색, 비활성화 등)에서도
    /// Transform 직접 이동으로 폴백해 런타임 오류 없이 동작한다.
    /// </summary>
    public class EnemyAI : MonoBehaviour, IDamageable
    {
        [Header("기획서 스탯")]
        public float maxHP = 80f;
        public float detectRange = 8f;
        public float attackRange = 1.8f;
        public float attackInterval = 1.5f;
        public float attackDamage = 10f;
        public float moveSpeed = 3.8f;
        public int bottleCapDrop = 10;
        public bool isZone1Enemy = true;

        [Header("참조")]
        public CatProceduralAnimator animator;
        [Tooltip("월드 HP바 컴포넌트. 비워두면 자식 오브젝트에서 자동 탐색한다.")]
        public Component worldHealthBar;

        [Header("움직임 / 연출")]
        public float turnSpeed = 12f;
        public float knockbackDrag = 7f;
        public float maxKnockbackSpeed = 22f;
        public float staggerDuration = 0.35f;
        public float deathDelay = 2.2f;

        private NavMeshAgent _agent;
        private Collider[] _colliders;
        private Transform _player;
        private IDamageable _playerDamageable;
        private WorldHealthBarBridge _healthBar;

        private float _nextAttackTime;
        private float _stunTimer;
        private float _staggerTimer;
        private Vector3 _knockbackVelocity;
        private bool _dead;
        private bool _attacking;
        private bool _fallbackMoving;

        public float CurrentHP { get; private set; }
        public float MaxHP => maxHP;
        public bool IsAlive => !_dead && CurrentHP > 0f;
        public Transform Transform => transform;

        /// <summary>에이전트가 실제로 NavMesh 위에서 시뮬레이션 중인지.</summary>
        private bool AgentReady => _agent != null && _agent.enabled && _agent.isOnNavMesh;

        private void Start()
        {
            CurrentHP = Mathf.Max(1f, maxHP);

            if (animator == null) animator = GetComponentInChildren<CatProceduralAnimator>(true);
            _agent = GetComponent<NavMeshAgent>();
            _colliders = GetComponentsInChildren<Collider>(true);

            if (_agent != null)
            {
                _agent.updateRotation = false;
                _agent.stoppingDistance = Mathf.Max(0.2f, attackRange * 0.8f);
                _agent.speed = moveSpeed;
            }

            ResolveHealthBar();
            RefreshHealthBar();

            if (isZone1Enemy)
            {
                GameManager.Instance?.RegisterZone1Enemy();
            }
        }

        private void Update()
        {
            if (_dead) return;

            float dt = Time.deltaTime;

            ApplyKnockback(dt);
            if (_dead) return;

            UpdateTimers(dt);

            if (!IsGameplayActive())
            {
                StopMoving();
                UpdateLocomotionAnim();
                return;
            }

            if (_stunTimer > 0f || _staggerTimer > 0f)
            {
                StopMoving();
                UpdateLocomotionAnim();
                return;
            }

            EnsurePlayer();
            if (_player == null || !IsPlayerAlive())
            {
                StopMoving();
                UpdateLocomotionAnim();
                return;
            }

            Vector3 toPlayer = _player.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            if (_attacking)
            {
                FaceDirection(toPlayer, dt);
                StopMoving();
                UpdateLocomotionAnim();
                return;
            }

            if (dist <= attackRange && Time.time >= _nextAttackTime)
            {
                FaceDirection(toPlayer, dt);
                StopMoving();
                _nextAttackTime = Time.time + attackInterval;
                StartCoroutine(AttackRoutine());
            }
            else if (dist <= detectRange)
            {
                FaceDirection(toPlayer, dt);
                MoveTowardsPlayer();
            }
            else
            {
                StopMoving();
            }

            UpdateLocomotionAnim();
        }

        #region 이동 / 회전

        private void MoveTowardsPlayer()
        {
            if (_player == null) return;

            if (AgentReady)
            {
                _agent.isStopped = false;
                _agent.speed = moveSpeed;
                _agent.SetDestination(_player.position);
            }
            else
            {
                Vector3 dir = _player.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.0001f)
                {
                    float step = moveSpeed * Time.deltaTime;
                    transform.position += dir.normalized * Mathf.Min(step, dir.magnitude);
                    _fallbackMoving = true;
                }
            }
        }

        private void StopMoving()
        {
            _fallbackMoving = false;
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
            Quaternion target = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, Mathf.Clamp01(turnSpeed * dt));
        }

        private void ApplyKnockback(float dt)
        {
            if (_knockbackVelocity.sqrMagnitude < 0.0001f) return;

            MoveStep(_knockbackVelocity * dt);
            _knockbackVelocity = Vector3.MoveTowards(
                _knockbackVelocity,
                Vector3.zero,
                knockbackDrag * dt * Mathf.Max(1f, _knockbackVelocity.magnitude));
        }

        /// <summary>NavMesh 위에서는 agent.Move, 아니면 Transform 직접 이동.</summary>
        private void MoveStep(Vector3 delta)
        {
            if (delta.sqrMagnitude < 1e-8f) return;

            if (AgentReady)
            {
                _agent.isStopped = false;
                _agent.Move(delta);
            }
            else
            {
                transform.position += delta;
            }
        }

        private void UpdateLocomotionAnim()
        {
            if (animator == null) return;

            float norm = 0f;
            if (AgentReady) norm = Mathf.Clamp01(_agent.velocity.magnitude / Mathf.Max(0.01f, moveSpeed));
            else norm = _fallbackMoving ? 1f : 0f;

            animator.SetMoveSpeed(norm);
            _fallbackMoving = false;
        }

        #endregion

        #region 전투

        private IEnumerator AttackRoutine()
        {
            _attacking = true;
            animator?.PlayAction(CatAnimationAction.Punch1, 0.42f);
            SoundManager.Instance?.PlayPunch();

            float t = 0f;
            const float Windup = 0.18f;
            while (t < Windup)
            {
                if (_dead || _stunTimer > 0f || _staggerTimer > 0f)
                {
                    _attacking = false;
                    yield break;
                }
                t += Time.deltaTime;
                yield return null;
            }

            if (_player != null && IsPlayerAlive() && FlatDistance(_player.position) <= attackRange * 1.4f)
            {
                Vector3 hitPoint = _player.position + Vector3.up * 1.1f;
                Vector3 knockback = FlatDirectionToPlayer() * 3.5f;
                _playerDamageable?.TakeDamage(attackDamage, hitPoint, knockback, 0f, false);

                VFXHelper.SpawnHitSpark(hitPoint, new Color(1f, 0.45f, 0.3f), 8);
                VFXHelper.SpawnFloatingText(hitPoint + Vector3.up * 1.1f, $"-{(int)attackDamage}", new Color(1f, 0.62f, 0.55f));
                SoundManager.Instance?.PlayHit();
            }

            _attacking = false;
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 knockbackForce = default, float stunDuration = 0f, bool isStagger = false)
        {
            if (_dead || amount <= 0f) return;

            CurrentHP = Mathf.Max(0f, CurrentHP - amount);

            animator?.FlashHit();
            SoundManager.Instance?.PlayHit();
            VFXHelper.SpawnHitSpark(hitPoint, new Color(1f, 0.4f, 0.28f), 10);
            VFXHelper.SpawnFloatingText(hitPoint + Vector3.up, $"-{(int)amount}", Color.white);

            Vector3 knockback = knockbackForce;
            if (knockback.sqrMagnitude < 0.01f)
            {
                // 넉백 값이 없으면 맞은 지점 반대 방향으로 살짝 밀려난다.
                Vector3 away = transform.position - hitPoint;
                away.y = 0f;
                if (away.sqrMagnitude > 0.0001f) knockback = away.normalized * 3f;
            }
            _knockbackVelocity = Vector3.ClampMagnitude(_knockbackVelocity + knockback, maxKnockbackSpeed);

            if (stunDuration > 0f)
            {
                _stunTimer = Mathf.Max(_stunTimer, stunDuration);
                animator?.SetLoopAction(CatAnimationAction.Stunned);
            }
            else if (isStagger)
            {
                _staggerTimer = Mathf.Max(_staggerTimer, staggerDuration);
                animator?.PlayAction(CatAnimationAction.Hit, staggerDuration);
            }

            RefreshHealthBar();

            if (CurrentHP <= 0f) Die();
        }

        private void UpdateTimers(float dt)
        {
            if (_stunTimer > 0f)
            {
                _stunTimer -= dt;
                if (_stunTimer <= 0f && !_dead)
                {
                    animator?.ClearLoopAction();
                }
            }

            if (_staggerTimer > 0f) _staggerTimer -= dt;
        }

        private void Die()
        {
            if (_dead) return;
            _dead = true;
            CurrentHP = 0f;

            StopAllCoroutines();
            _attacking = false;
            _knockbackVelocity = Vector3.zero;

            if (_agent != null)
            {
                if (_agent.enabled && _agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }
                _agent.enabled = false;
            }

            if (_colliders != null)
            {
                foreach (var col in _colliders)
                {
                    if (col != null) col.enabled = false;
                }
            }

            if (animator != null)
            {
                animator.SetMoveSpeed(0f);
                animator.ClearLoopAction();
                animator.SetLoopAction(CatAnimationAction.Dead);
            }

            RefreshHealthBar();

            if (isZone1Enemy)
            {
                GameManager.Instance?.NotifyZone1EnemyDefeated();
            }
            GameManager.Instance?.SpawnBottleCapDrop(transform.position, bottleCapDrop);

            Destroy(gameObject, Mathf.Max(0.1f, deathDelay));
        }

        #endregion

        #region 헬퍼

        private static bool IsGameplayActive()
        {
            return GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing;
        }

        private void EnsurePlayer()
        {
            if (_player != null) return;

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.player != null) _player = gm.player.transform;

            if (_player == null)
            {
                PlayerController found = FindAnyObjectByType<PlayerController>();
                if (found != null) _player = found.transform;
            }

            if (_player != null && _playerDamageable == null) _playerDamageable = _player.GetComponent<IDamageable>();
        }

        private bool IsPlayerAlive()
        {
            if (_player == null) return false;
            if (_playerDamageable != null) return _playerDamageable.IsAlive;
            return true;
        }

        private float FlatDistance(Vector3 worldPos)
        {
            Vector3 d = worldPos - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        private Vector3 FlatDirectionToPlayer()
        {
            if (_player == null) return transform.forward;
            Vector3 d = _player.position - transform.position;
            d.y = 0f;
            return d.sqrMagnitude > 0.0001f ? d.normalized : transform.forward;
        }

        #endregion

        #region 월드 HP바 브리지

        private void ResolveHealthBar()
        {
            _healthBar = WorldHealthBarBridge.Resolve(worldHealthBar, this);
        }

        private void RefreshHealthBar()
        {
            if (_healthBar == null) ResolveHealthBar();
            _healthBar?.Refresh(CurrentHP, MaxHP);
        }

        #endregion

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, detectRange);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
    }
}
