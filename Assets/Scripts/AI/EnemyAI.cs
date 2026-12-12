using System.Collections;
using System.Collections.Generic;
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

        [Header("엘리트 / 구간 소속")]
        [Tooltip("이름 라벨. 엘리트 격파 배너에 사용된다.")]
        public string enemyTitle = "";
        [Tooltip("엘리트 적: 넉백/경직 저항, 격파 시 화려한 연출과 보틀캡 분산 드롭.")]
        public bool isElite = false;
        [Tooltip("엘리트 넉백 저항 배율. 받는 넉백 속도에 곱해진다.")]
        public float eliteKnockbackMult = 0.62f;
        [Tooltip("엘리트 연속 경직 방지 면역 시간(초).")]
        public float eliteStaggerImmunityDuration = 1.8f;

        [Header("스트레이핑 밸런스")]
        [Tooltip("측면 스텝 이동 속도 배율 (moveSpeed * strafeSpeedMult).")]
        public float strafeSpeedMult = 0.52f;
        [Tooltip("스트레이핑 유지 거리 배율 (attackRange * strafeTriggerRangeMult).")]
        public float strafeTriggerRangeMult = 2.2f;

        [Header("참조")]
        public CatProceduralAnimator animator;
        [Tooltip("월드 HP바 컴포넌트. 비워두면 자식 오브젝트에서 자동 탐색한다.")]
        public Component worldHealthBar;

        [Header("피격 반응 (Hit Feel)")]
        [Tooltip("경직/기절로 이어지지 않은 일반 피격(펀치 1-2타 등) 시 AI 이동을 잠깐 멈추는 플린치 정지 시간(초). 맞으면서도 기계적으로 전진하지 않게 한다.")]
        [SerializeField] private float lightHitPauseDuration = 0.085f;
        [Tooltip("치명타로 쓰러질 때 넉백 방향으로 미끄러지는 시간(초). 제자리에서 뚝 멈추는 것을 방지한다.")]
        [SerializeField] private float deathKnockbackSlideDuration = 0.28f;
        [Tooltip("쓰러짐 미끄러짐에 사용할 넉백 속도 배율.")]
        [SerializeField] private float deathKnockbackMultiplier = 1.25f;

        [Header("움직임 / 연출")]
        public float turnSpeed = 12f;
        public float knockbackDrag = 7f;
        public float maxKnockbackSpeed = 22f;
        public float staggerDuration = 0.35f;
        public float deathDelay = 2.2f;

        /// <summary>살아있는 모든 일반 적. 아군 고양이가 매 프레임 씬 전체를 뒤지지 않도록 하는 레지스트리.</summary>
        public static readonly HashSet<EnemyAI> ActiveEnemies = new HashSet<EnemyAI>();

        private const float RepathInterval = 0.12f;
        private const float RepathMoveThresholdSqr = 0.35f * 0.35f;
        private const float MissingPlayerSearchInterval = 0.5f;

        private readonly RaycastHit[] _wallCastHits = new RaycastHit[8];

        private NavMeshAgent _agent;
        private Collider[] _colliders;
        private Transform _player;
        private IDamageable _playerDamageable;
        private PlayerController _playerController;
        private WorldHealthBarBridge _healthBar;

        private float _nextAttackTime;
        private float _nextPlayerSearchTime;
        private float _nextRepathTime;
        private Vector3 _lastPathTarget;
        private float _stunTimer;
        private float _staggerTimer;
        private float _strafeTimer;
        private float _strafeSign = 1f;
        private bool _strafing;
        private Vector3 _knockbackVelocity;
        private bool _dead;
        private bool _attacking;
        private bool _fallbackMoving;
        private bool _healthBarResolved;
        private bool _registeredZone1;
        private bool _defeatedNotified;
        private ZoneEncounter _encounter;
        private float _eliteStaggerImmunityTimer;
        private float _lightHitPauseTimer;
        private float _deathSlideTimer;

        public float CurrentHP { get; private set; }
        public float MaxHP => maxHP;
        public bool IsAlive => !_dead && CurrentHP > 0f;
        public Transform Transform => transform;

        /// <summary>에이전트가 실제로 NavMesh 위에서 시뮬레이션 중인지.</summary>
        private bool AgentReady => _agent != null && _agent.enabled && _agent.isOnNavMesh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            ActiveEnemies.Clear();
        }

        private void Awake()
        {
            // 기본 레이어(0)에 머물러 있으면 프로젝트 표준 Enemy 레이어를 재귀 적용한다.
            if (gameObject.layer == 0) NyangrakLayers.SetLayerRecursively(gameObject, NyangrakLayers.EnemyLayer);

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
        }

        private void OnEnable()
        {
            if (!_dead) ActiveEnemies.Add(this);
        }

        private void OnDisable()
        {
            ActiveEnemies.Remove(this);
            _attacking = false;
            _lightHitPauseTimer = 0f;
            _deathSlideTimer = 0f;
            StopMoving();
        }

        /// <summary>
        /// 구간 전투(ZoneEncounter)에 이 적을 등록한다.
        /// forceAggro가 true면 증원 웨이브처럼 즉시 플레이어를 추격하도록 시야를 넓힌다.
        /// </summary>
        public void SetEncounter(ZoneEncounter encounter, bool forceAggro = false)
        {
            _encounter = encounter;
            if (forceAggro)
            {
                detectRange = Mathf.Max(detectRange, 30f);
            }
        }

        private void Start()
        {
            ResolveHealthBar();
            RefreshHealthBar();

            // 구간 전투(ZoneEncounter)에 소속된 적은 웨이브 시스템이 카운트하므로
            // 구간이 하나도 없는 레거시 씬에서만 1구간 레거시 카운트에 등록한다.
            if (isZone1Enemy && _encounter == null && FindAnyObjectByType<ZoneEncounter>() == null)
            {
                _registeredZone1 = true;
                GameManager.Instance?.RegisterZone1Enemy();
            }
        }

        private void OnDestroy()
        {
            ActiveEnemies.Remove(this);

            // 살아있는 채로 파괴되면 구간/1구간 카운트가 영구히 남아 진행이 막히는 소프트락이 된다.
            if (_dead || _defeatedNotified) return;
            if (!_registeredZone1 && _encounter == null) return;
            if (!gameObject.scene.isLoaded) return;
            if (GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Playing) return;

            _defeatedNotified = true;
            if (_encounter != null)
            {
                _encounter.NotifyMemberDefeated(this);
            }
            else
            {
                GameManager.Instance.NotifyZone1EnemyDefeated();
            }
        }

        private void Update()
        {
            if (_dead)
            {
                TickDeathSlide();
                return;
            }

            float dt = Time.deltaTime;

            if (!IsGameplayActive())
            {
                StopMoving();
                UpdateLocomotionAnim();
                return;
            }

            ApplyKnockback(dt);
            UpdateTimers(dt);

            // 일반 피격 플린치: 넉백은 이미 위에서 적용되므로 이동만 잠깐 멈춘다.
            // 펀치 1-2타에도 적이 맞는 동안 기계적으로 전진하는 것을 막는다.
            if (_lightHitPauseTimer > 0f)
            {
                _lightHitPauseTimer -= dt;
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
                _strafeTimer = 0f;
                StartCoroutine(AttackRoutine());
            }
            else if (_strafeTimer > 0f && dist <= attackRange * strafeTriggerRangeMult)
            {
                // 공격 직후 좌우 스텝으로 자리를 바꿔 여러 마리가 한 점에 겹치지 않게 한다.
                FaceDirection(toPlayer, dt);
                StrafeAroundPlayer(dt);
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

        /// <summary>
        /// 쓰러진 뒤 짧은 넉백 미끄러짐. NavMeshAgent는 이미 꺼져 있으므로 폴백 이동으로 미끄러지며,
        /// 벽이 있으면 그 앞에서 안전하게 멈춘다. 시간이 다 되면 넉백 속도를 0으로 정리한다.
        /// </summary>
        private void TickDeathSlide()
        {
            if (_deathSlideTimer <= 0f) return;

            float dt = Time.deltaTime;
            _deathSlideTimer -= dt;

            Vector3 slide = _knockbackVelocity * dt;
            if (slide.sqrMagnitude > 1e-8f && HasWallAhead(slide.normalized, slide.magnitude + 0.2f))
            {
                _deathSlideTimer = 0f;
                _knockbackVelocity = Vector3.zero;
                return;
            }

            ApplyKnockback(dt);
            if (_deathSlideTimer <= 0f)
            {
                _deathSlideTimer = 0f;
                _knockbackVelocity = Vector3.zero;
            }
        }

        #region 이동 / 회전

        private void MoveTowardsPlayer()
        {
            if (_player == null) return;

            if (AgentReady)
            {
                _agent.isStopped = false;
                _agent.speed = moveSpeed;

                Vector3 target = _player.position;
                if (Time.time >= _nextRepathTime ||
                    (target - _lastPathTarget).sqrMagnitude > RepathMoveThresholdSqr)
                {
                    _nextRepathTime = Time.time + RepathInterval;
                    _lastPathTarget = target;
                    _agent.SetDestination(target);
                }
            }
            else
            {
                Vector3 dir = _player.position - transform.position;
                dir.y = 0f;
                float dist = dir.magnitude;
                float stopDistance = Mathf.Max(0.2f, attackRange * 0.8f);

                if (dist <= stopDistance || dist < 0.0001f) return;

                Vector3 normalized = dir / dist;
                float step = Mathf.Min(moveSpeed * Time.deltaTime, dist - stopDistance);
                if (step <= 0f) return;

                if (HasWallAhead(normalized, step + 0.2f))
                {
                    // 벽에 막히면 제자리에 멈춘다(벽 뚫고 플레이어에게 붙는 현상 방지).
                    return;
                }

                transform.position += normalized * step;
                _fallbackMoving = true;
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

        /// <summary>폴백 이동 시 자기 콜라이더/피해 대상/아군을 무시하고 실제 벽만 감지한다.</summary>
        private bool HasWallAhead(Vector3 direction, float distance)
        {
            int count = Physics.SphereCastNonAlloc(
                transform.position + Vector3.up * 0.9f,
                0.32f,
                direction,
                _wallCastHits,
                distance,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = _wallCastHits[i].collider;
                if (col == null) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
                if (NyangrakCollisionFilter.IsDynamicActorCollider(col)) continue;
                if (_wallCastHits[i].normal.y > 0.55f) continue;

                return true;
            }

            return false;
        }

        /// <summary>플레이어를 바라본 채 좌우 측면으로 스텝 이동한다(패싸움식 대치).</summary>
        private void StrafeAroundPlayer(float dt)
        {
            if (_player == null) return;

            Vector3 toPlayer = _player.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.0001f) return;

            Vector3 sideDir = Vector3.Cross(Vector3.up, toPlayer.normalized) * _strafeSign;
            MoveStep(sideDir * moveSpeed * strafeSpeedMult * dt);
            _strafing = true;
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

            float norm;
            if (AgentReady) norm = Mathf.Clamp01(_agent.velocity.magnitude / Mathf.Max(0.01f, moveSpeed));
            else norm = _fallbackMoving ? 1f : 0f;

            // agent.Move는 velocity에 반영되지 않으므로 스트레이핑 중에는 직접 보정한다.
            if (_strafing) norm = Mathf.Max(norm, 0.55f);

            animator.SetMoveSpeed(norm);
            _fallbackMoving = false;
            _strafing = false;
        }

        #endregion

        #region 전투

        private IEnumerator AttackRoutine()
        {
            _attacking = true;

            // 1) 명확한 전조: 뒤로 웅크리며 기 모으기.
            animator?.PlayAction(CatAnimationAction.BossWindup, 0.36f);
            VFXHelper.SpawnTelegraphFlash(
                transform.position + Vector3.up * 1.95f,
                new Color(1f, 0.25f, 0.15f));

            float t = 0f;
            const float Windup = 0.36f;
            while (t < Windup)
            {
                if (_dead || _stunTimer > 0f || _staggerTimer > 0f || !IsGameplayActive())
                {
                    _attacking = false;
                    yield break;
                }
                t += Time.deltaTime;
                yield return null;
            }

            // 2) 전조 완료 순간 실제 타격.
            animator?.PlayAction(CatAnimationAction.Punch1, 0.32f);
            VFXHelper.SpawnSlashArc(
                transform.position + Vector3.up * 1.05f + transform.forward * 0.9f,
                transform.rotation,
                new Color(1f, 0.35f, 0.25f),
                1.0f,
                -20f,
                3);
            SoundManager.Instance?.PlayPunch();

            if (IsGameplayActive()
                && _player != null
                && IsPlayerAlive()
                && FlatDistance(_player.position) <= attackRange * 1.4f)
            {
                Vector3 hitPoint = _player.position + Vector3.up * 1.1f;
                Vector3 knockback = FlatDirectionToPlayer() * 3.5f;

                // 무적 회피/반격 자세 중이면 PlayerController가 연출을 처리한다.
                // 데미지 텍스트/피격음/스파크는 PlayerController.TakeDamage가 담당하므로 여기서 중복 재생하지 않는다.
                _playerDamageable?.TakeDamage(attackDamage, hitPoint, knockback, 0f, false);
            }

            // 3) 공격 후 좌우 스트레이핑으로 자리 재배치.
            _strafeTimer = Random.Range(0.55f, 0.95f);
            _strafeSign = Random.value < 0.5f ? -1f : 1f;

            _attacking = false;
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 knockbackForce = default, float stunDuration = 0f, bool isStagger = false)
        {
            if (_dead || amount <= 0f) return;

            // 구간 전투 시작 전에 맞았다면 여기서 웨이브 전투를 먼저 열어 처치 수를 정상적으로 세게 한다.
            if (_encounter != null && !_encounter.IsActive)
            {
                _encounter.EnsureStartedFromCombat();
            }

            CurrentHP = Mathf.Max(0f, CurrentHP - amount);

            // 타격 방향: 넉백 방향 → 맞은 지점 반대 방향 → 정면 순으로 폴백한다.
            Vector3 impactDir = knockbackForce;
            impactDir.y = 0f;
            if (impactDir.sqrMagnitude < 0.0001f)
            {
                impactDir = transform.position - hitPoint;
                impactDir.y = 0f;
            }
            impactDir = impactDir.sqrMagnitude > 0.0001f ? impactDir.normalized : -transform.forward;

            bool isKill = CurrentHP <= 0f;
            float hitIntensity = Mathf.Clamp(amount / NyangrakDamageFeedback.HeavyHitThreshold, 0.5f, 1.6f);
            if (isKill) hitIntensity = Mathf.Max(hitIntensity, 1.65f);

            // 2단계 플래시 + HitStop 진동 + 스퀘시 + 방향성 리코일을 한 번에 시작한다.
            animator?.TriggerHitImpact(impactDir, hitIntensity);

            int comboCount = GameManager.Instance != null && GameManager.Instance.playerCombat != null
                ? GameManager.Instance.playerCombat.ComboCount
                : 0;
            SoundManager.Instance?.PlayHitImpact(hitIntensity, comboCount, isKill);
            VFXHelper.SpawnHitSpark(hitPoint, new Color(1f, 0.4f, 0.28f), 10);

            // 데미지 크기에 따른 플로팅 텍스트 티어(색·크기·스파크 수)는 공용 유틸리티로 계산한다.
            int shownDamage = Mathf.Max(1, Mathf.RoundToInt(amount));
            NyangrakDamageFeedback.GetDamageVisuals(
                amount,
                out Color damageColor,
                out float damageScale,
                out int sparkCount,
                out bool isHeavyHit);
            string damageLabel = isHeavyHit ? $"-{shownDamage}!" : $"-{shownDamage}";
            VFXHelper.SpawnFloatingText(hitPoint + Vector3.up, damageLabel, damageColor, damageScale);

            // 넉백 방향으로 스파크를 튕겨 맞은 방향을 눈으로 읽게 한다.
            if (knockbackForce.sqrMagnitude > 0.01f)
            {
                VFXHelper.SpawnHitBurstDirectional(hitPoint, knockbackForce.normalized,
                    new Color(1f, 0.65f, 0.25f), sparkCount);
            }

            // 큰 데미지나 넉백을 받으면 먼지를 일으켜 타격감을 강화한다.
            if (amount >= 25f || knockbackForce.sqrMagnitude > 0.01f)
            {
                VFXHelper.SpawnDustPuff(transform.position);
            }

            Vector3 knockback = knockbackForce;
            if (knockback.sqrMagnitude < 0.01f)
            {
                // 넉백 값이 없으면 맞은 지점 반대 방향으로 살짝 밀려난다.
                Vector3 away = transform.position - hitPoint;
                away.y = 0f;
                if (away.sqrMagnitude > 0.0001f) knockback = away.normalized * 3f;
            }
            if (isElite)
            {
                // 엘리트는 넉백 저항으로 밀리는 거리가 짧다.
                knockback *= eliteKnockbackMult;
            }
            _knockbackVelocity = Vector3.ClampMagnitude(_knockbackVelocity + knockback, maxKnockbackSpeed);

            if (stunDuration > 0f)
            {
                _stunTimer = Mathf.Max(_stunTimer, stunDuration);
                animator?.SetLoopAction(CatAnimationAction.Stunned);
            }
            else if (isStagger && (!isElite || _eliteStaggerImmunityTimer <= 0f))
            {
                _staggerTimer = Mathf.Max(_staggerTimer, staggerDuration);
                animator?.PlayAction(CatAnimationAction.Hit, staggerDuration);
                if (isElite)
                {
                    // 엘리트는 연속 경직에 짧은 면역을 얻어 무한 경직당하지 않는다.
                    _eliteStaggerImmunityTimer = eliteStaggerImmunityDuration;
                }
            }

            // 경직/기절로 이어지지 않은 일반 타격도 잠깐 이동을 멈춰 타격감을 살린다.
            if (!isKill && stunDuration <= 0f && !isStagger)
            {
                _lightHitPauseTimer = Mathf.Max(_lightHitPauseTimer, lightHitPauseDuration);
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
            if (_strafeTimer > 0f) _strafeTimer -= dt;
            if (_eliteStaggerImmunityTimer > 0f) _eliteStaggerImmunityTimer -= dt;
        }

        private void Die()
        {
            if (_dead) return;
            _dead = true;
            CurrentHP = 0f;

            ActiveEnemies.Remove(this);

            StopAllCoroutines();
            _attacking = false;

            // 쓰러지는 순간 넉백 방향으로 짧게 미끄러진다(제자리 정지 방지).
            // 콜라이더/NavMeshAgent는 아래에서 즉시 꺼지므로 게임플레이/구간 진행에는 영향이 없다.
            _knockbackVelocity = Vector3.ClampMagnitude(
                _knockbackVelocity * deathKnockbackMultiplier,
                maxKnockbackSpeed);
            _deathSlideTimer = deathKnockbackSlideDuration;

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

            // 격파된 길고양이는 코믹한 비명을 남겨 처치 손맛을 살린다.
            SoundManager.Instance?.PlayCatMeow(1.16f, 1.38f);

            GameManager.Instance?.NotifyAnyEnemyDefeated();

            if (isElite)
            {
                SoundManager.Instance?.PlayHeavyImpact();
                VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(1f, 0.78f, 0.18f), 3.4f);
                VFXHelper.SpawnFloatingText(
                    transform.position + Vector3.up * 2.4f,
                    string.IsNullOrEmpty(enemyTitle) ? "엘리트 격파!!" : $"{enemyTitle} 격파!!",
                    new Color(1f, 0.86f, 0.22f), 1.35f);
            }

            if (_encounter != null && !_defeatedNotified)
            {
                _defeatedNotified = true;
                _encounter.NotifyMemberDefeated(this);
            }
            else if (isZone1Enemy && _registeredZone1 && !_defeatedNotified)
            {
                _defeatedNotified = true;
                GameManager.Instance?.NotifyZone1EnemyDefeated();
            }

            // 엘리트는 보틀캡을 2~3개로 쪼개 주변에 뿌려 처치 보상이 쏠쏠하게 느껴지게 한다.
            if (isElite && bottleCapDrop >= 15)
            {
                int dropCount = Random.Range(2, 4);
                int baseValue = bottleCapDrop / dropCount;
                int remainder = bottleCapDrop - baseValue * dropCount;
                for (int i = 0; i < dropCount; i++)
                {
                    Vector2 scatter = Random.insideUnitCircle.normalized * Random.Range(0.3f, 0.7f);
                    Vector3 dropPos = transform.position + new Vector3(scatter.x, 0f, scatter.y);
                    int value = baseValue + (i == 0 ? remainder : 0);
                    GameManager.Instance?.SpawnBottleCapDrop(dropPos, Mathf.Max(1, value));
                }
            }
            else
            {
                GameManager.Instance?.SpawnBottleCapDrop(transform.position, bottleCapDrop);
            }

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
            if (_player != null)
            {
                if (_playerDamageable == null) _playerDamageable = _player.GetComponent<IDamageable>();
                if (_playerController == null) _playerController = _player.GetComponent<PlayerController>();
                return;
            }

            if (Time.time < _nextPlayerSearchTime) return;
            _nextPlayerSearchTime = Time.time + MissingPlayerSearchInterval;

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.player != null) _player = gm.player.transform;

            if (_player == null)
            {
                PlayerController found = FindAnyObjectByType<PlayerController>();
                if (found != null) _player = found.transform;
            }

            if (_player != null)
            {
                _playerDamageable = _player.GetComponent<IDamageable>();
                _playerController = _player.GetComponent<PlayerController>();
            }
        }

        private bool IsPlayerAlive()
        {
            if (_player == null) return false;
            if (_playerController != null) return _playerController.IsAlive;
            if (_playerDamageable != null &&
                !(_playerDamageable is UnityEngine.Object obj && obj == null))
            {
                return _playerDamageable.IsAlive;
            }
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
            if (_healthBarResolved) return;
            _healthBar = WorldHealthBarBridge.Resolve(worldHealthBar, this);
            _healthBarResolved = true;
        }

        private void RefreshHealthBar()
        {
            if (!_healthBarResolved) ResolveHealthBar();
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
