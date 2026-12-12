using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace Nyangrak
{
    /// <summary>
    /// 최종 보스 '뚱호'.
    /// 전투 패턴 3종(묵직한 펀치 / 배치기 돌진 / 도핑 츄르 폭주)을 순환하는 상태머신.
    /// NavMeshAgent가 없거나 NavMesh 밖이면 Transform 직접 이동으로 폴백한다.
    /// </summary>
    public class BossAI : MonoBehaviour, IDamageable
    {
        [Header("기획서 스펙")]
        public string bossName = "뚱호";
        public float maxHP = 500f;

        [Header("전투 수치")]
        public float moveSpeed = 4.2f;
        public float turnSpeed = 7f;
        public float punchRange = 2.5f;
        public float punchDamage = 22f;
        public float punchDamagePhase2 = 28f;
        public float chargeDamage = 28f;
        public float chargeDistance = 9f;
        public float chargeSpeed = 13f;
        public float chargeWidth = 1.4f;
        public float windupDuration = 0.7f;
        public float chargeTelegraphDuration = 0.85f;
        public float restDuration = 1.0f;
        public float phase2Multiplier = 1.3f;
        public float slamDamage = 26f;
        public float slamRadius = 4.2f;

        [Header("패턴 타이밍 / 판정")]
        [Tooltip("슬램 패턴 바닥 경고 링 텔레그래프 시간(초).")]
        public float slamTelegraphDuration = 0.75f;
        [Tooltip("돌진 중 플레이어 피해 판정 반경. 실제 판정은 Mathf.Max(이 값, 돌진 폭의 절반)을 사용한다.")]
        public float chargeHitRadius = 1.35f;
        [Tooltip("펀치 실제 판정 반경 = punchRange * punchHitRadiusMultiplier (전조 경고 링과 동일).")]
        public float punchHitRadiusMultiplier = 1.25f;
        [Tooltip("돌진 중 벽에 부딪혔을 때 기절 시간(초).")]
        public float wallStunDuration = 1.8f;

        [Header("페이즈 / 경직 규칙")]
        [Tooltip("HP 비율이 이 값 이하가 되면 Phase 2(도핑 츄르 폭주)로 진입한다.")]
        [Range(0.05f, 0.95f)]
        public float phase2HpThreshold = 0.5f;
        [Tooltip("경직 연속 피해 방지를 위한 경직 면역 시간(초).")]
        public float staggerImmunityDuration = 2.2f;

        [Header("연출 / HUD")]
        [Tooltip("중간 보스(isFinalBoss=false) 사망 후 오브젝트 제거 지연(초).")]
        public float minibossDestroyDelay = 2.6f;
        [Tooltip("HUD가 Resources에서 로드할 보스 초상화 이름.")]
        public string portraitResourceName = NyangrakResourcePaths.PortraitBossDtungho;

        [Header("넉백 / 경직")]
        public float knockbackScale = 0.4f;
        public float knockbackDrag = 6f;
        public float maxKnockbackSpeed = 12f;
        public float staggerDuration = 0.35f;

        [Header("참조")]
        public CatProceduralAnimator animator;
        public Component worldHealthBar;

        [Header("피격 반응 (Hit Feel)")]
        [Tooltip("패턴 시전(슈퍼아머) 중 피격 임팩트 배율. 밀리지는 않지만 흔들림과 백열 플래시로 맞는 느낌은 확실히 준다.")]
        [SerializeField] private float superArmorHitIntensityScale = 0.72f;
        [Tooltip("강타(isHeavyHit) 시 십자 임팩트 플래시 스케일.")]
        [SerializeField] private float heavyHitFlashCrossScale = 1.35f;
        [Tooltip("처치 순간 십자 임팩트 플래시 스케일.")]
        [SerializeField] private float killFlashCrossScale = 1.8f;

        [Header("경고 표시 색상")]
        public Color dangerColor = new Color(1f, 0.15f, 0.1f, 0.55f);

        [Header("보스 역할 / 증원")]
        [Tooltip("최종 보스면 true. false면 중간 보스(짧은 인트로, 쓰러짐 연출, 보틀캡 드롭)로 동작한다.")]
        public bool isFinalBoss = true;
        [Tooltip("중간 보스 사망 시 뿌릴 보틀캡 총량. 4개 픽업으로 분산 배치된다.")]
        public int bottleCapDrop = 0;
        [Tooltip("인트로 배너 문구. 비워두면 기본 문구를 사용한다.")]
        public string introBanner = "";
        [Tooltip("Phase 2 진입 배너 문구. 비워두면 기본 문구를 사용한다.")]
        public string phase2Banner = "";
        [Tooltip("Phase 2 진입 시 함께 등장하는 호위 적들. 시작 시 자동으로 숨겨진다.")]
        public EnemyAI[] phase2Summons;

        private const float ChargeWarningWidth = 2.6f;
        private const float ChargeFloorHeight = 0.14f;
        private const float MissingPlayerSearchInterval = 0.5f;

        private readonly RaycastHit[] _wallCastHits = new RaycastHit[16];

        private NavMeshAgent _agent;
        private Collider[] _colliders;
        private Transform _player;
        private IDamageable _playerDamageable;
        private PlayerController _playerController;
        private WorldHealthBarBridge _healthBar;
        private bool _healthBarResolved;
        private ZoneEncounter _encounter;

        private LineRenderer _chargeLine;
        private Material _dangerMaterial;
        private LineRenderer _warningRing;

        private Coroutine _combatRoutine;
        private float _stunTimer;
        private float _staggerTimer;
        private float _staggerImmunityTimer;
        private float _nextPlayerSearchTime;
        private float _fallbackMoveAmount;
        private float _scriptedMoveSpeed;
        private Vector3 _knockbackVelocity;
        private bool _dead;
        private bool _aborted;
        private bool _isAttackPatternActive;
        private int _patternIndex;

        public bool IsPhase2 { get; private set; }
        public bool IsActive { get; private set; }
        public float CurrentHP { get; private set; }
        public float MaxHP => maxHP;
        public bool IsAlive => !_dead && CurrentHP > 0f;
        public Transform Transform => transform;

        private float SpeedMult => IsPhase2 ? phase2Multiplier : 1f;
        private bool AgentReady => _agent != null && _agent.enabled && _agent.isOnNavMesh;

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
                _agent.speed = moveSpeed;
                _agent.stoppingDistance = 1.6f;
            }

            CreateWarningVisuals();

            // Phase 2 호위대는 등장 전까지 숨겨둔다.
            if (phase2Summons != null)
            {
                foreach (EnemyAI summon in phase2Summons)
                {
                    if (summon != null) summon.gameObject.SetActive(false);
                }
            }
        }

        private void Start()
        {
            RefreshHealthBar();
        }

        private void OnDisable()
        {
            DeactivateBoss();
            _isAttackPatternActive = false;
        }

        private void OnDestroy()
        {
            if (_dangerMaterial != null)
            {
                Destroy(_dangerMaterial);
                _dangerMaterial = null;
            }
        }

        #region 활성화 / 상태

        public void ActivateBoss()
        {
            if (IsActive || !IsAlive) return;

            IsActive = true;
            _patternIndex = 0;
            _aborted = false;

            RefreshHealthBar();
            NotifyHealth();

            if (_combatRoutine != null) StopCoroutine(_combatRoutine);
            _combatRoutine = StartCoroutine(CombatLoop());
        }

        public void DeactivateBoss()
        {
            IsActive = false;
            _isAttackPatternActive = false;
            if (_combatRoutine != null)
            {
                StopCoroutine(_combatRoutine);
                _combatRoutine = null;
            }
            StopMoving();
            HideWarningVisuals();
        }

        /// <summary>소속 구간 전투(ZoneEncounter)를 등록한다. 중간 보스 웨이브에서 사용.</summary>
        public void SetEncounter(ZoneEncounter encounter)
        {
            _encounter = encounter;
        }

        #endregion

        private void Update()
        {
            float dt = Time.deltaTime;

            if (IsGameplayActive())
            {
                ApplyKnockback(dt);
                UpdateTimers(dt);
            }

            PulseWarningVisuals();

            if (!IsActive || _dead) return;

            if (_stunTimer > 0f || _staggerTimer > 0f || !IsGameplayActive())
            {
                StopMoving();
                UpdateLocomotionAnim();
            }
        }

        #region 전투 패턴 루프

        private IEnumerator CombatLoop()
        {
            // 패턴 진입 직전 한 박자 쉬어간다.
            yield return new WaitForSeconds(0.4f);

            while (IsActive && IsAlive)
            {
                if (!IsGameplayActive())
                {
                    StopMoving();
                    yield return null;
                    continue;
                }

                if (_stunTimer > 0f || _staggerTimer > 0f)
                {
                    StopMoving();
                    yield return null;
                    continue;
                }

                EnsurePlayer();
                if (_player == null || !IsPlayerAlive())
                {
                    StopMoving();
                    yield return null;
                    continue;
                }

                int pattern = IsPhase2 ? _patternIndex % 3 : _patternIndex % 2;
                _patternIndex++;
                _aborted = false;
                _isAttackPatternActive = true;

                if (pattern == 0) yield return PunchPattern();
                else if (pattern == 1) yield return ChargePattern();
                else yield return SlamPattern();

                _isAttackPatternActive = false;

                if (!IsActive || _dead) yield break;

                yield return RestPattern();
            }

            _isAttackPatternActive = false;
        }

        /// <summary>패턴 1: 묵직한 펀치 — 접근 후 전조(0.7초/speedMult) → 강타.</summary>
        private IEnumerator PunchPattern()
        {
            // 1) 사거리까지 접근 (최대 4초)
            float approachTimer = 0f;
            while (IsActive && IsAlive && FlatDistanceToPlayer() > punchRange && approachTimer < 4f)
            {
                if (IsInterrupted())
                {
                    StopMoving();
                    yield break;
                }

                EnsurePlayer();
                if (_player == null) yield break;

                FaceDirection(FlatDirectionToPlayer(), Time.deltaTime);
                MoveTowards(_player.position, moveSpeed * SpeedMult);
                UpdateLocomotionAnim();
                approachTimer += Time.deltaTime;
                yield return null;
            }

            if (IsInterrupted()) yield break;

            StopMoving();
            UpdateLocomotionAnim();

            // 전조 반경과 실제 판정 반경을 동일하게 맞춰 "맞을 것 같은데 안 맞는" 불일치를 없앤다.
            float hitRadius = punchRange * punchHitRadiusMultiplier;

            // 2) 전조 동작
            animator?.SetLoopAction(CatAnimationAction.BossWindup);
            ShowWarningRing(transform.position, hitRadius);
            VFXHelper.SpawnTelegraphFlash(transform.position + Vector3.up * 2.9f, new Color(1f, 0.2f, 0.1f));
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.8f, "묵직한 펀치!", new Color(1f, 0.3f, 0.2f));
            SoundManager.Instance?.PlayBossRoar();

            float windup = windupDuration / Mathf.Max(0.01f, SpeedMult);
            yield return TimedWait(windup);

            ClearTelegraphAction();
            HideWarningRing();

            if (_aborted || IsInterrupted())
            {
                yield break;
            }

            // 3) 강타
            EnsurePlayer();
            if (_player != null)
            {
                FaceDirection(FlatDirectionToPlayer(), 1f);
                animator?.PlayAction(CatAnimationAction.Punch3, 0.45f);
                SoundManager.Instance?.PlayBellySlam();

                VFXHelper.SpawnSlashArc(
                    transform.position + Vector3.up * 1.3f + transform.forward * 1.4f,
                    transform.rotation,
                    new Color(1f, 0.35f, 0.12f),
                    2.1f,
                    -15f,
                    3);

                if (IsPlayerAlive() && FlatDistanceToPlayer() <= hitRadius)
                {
                    float damage = IsPhase2 ? punchDamagePhase2 : punchDamage;
                    Vector3 hitPoint = _player.position + Vector3.up * 1.1f;
                    Vector3 knockback = FlatDirectionToPlayer() * 9f;
                    bool parried = _playerController != null && _playerController.IsParryActive;
                    bool dodged = !parried && _playerController != null && _playerController.IsInvulnerable;

                    // 데미지 텍스트/피격 연출은 PlayerController.TakeDamage가 담당한다(중복 방지).
                    // 회피/반격 중에도 호출해야 PlayerController가 OnPerfectDodge/OnParrySuccess를 발동한다.
                    _playerDamageable?.TakeDamage(damage, hitPoint, knockback, 0.15f, true);

                    if (!parried && !dodged)
                    {
                        VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(1f, 0.35f, 0.2f), 3.2f);
                        GameManager.Instance?.cameraController?.Shake(0.35f, 0.28f);
                    }
                }
                else
                {
                    VFXHelper.SpawnDustPuff(transform.position + transform.forward * 1.4f);
                }
            }

            yield return new WaitForSeconds(0.35f);
        }

        /// <summary>패턴 2: 배치기 돌진 — 경고선 0.85초/speedMult → 고속 돌진.</summary>
        private IEnumerator ChargePattern()
        {
            EnsurePlayer();
            if (_player == null) yield break;

            StopMoving();
            UpdateLocomotionAnim();

            Vector3 dir = FlatDirectionToPlayer();
            FaceDirection(dir, 1f);

            // 1) 경고선 표시
            animator?.SetLoopAction(CatAnimationAction.BossWindup);
            ShowChargeLine(dir);
            VFXHelper.SpawnTelegraphFlash(transform.position + Vector3.up * 2.9f, new Color(1f, 0.6f, 0.1f));
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.8f, "배치기 돌진!", new Color(1f, 0.3f, 0.2f));
            SoundManager.Instance?.PlayBossRoar();

            float telegraph = chargeTelegraphDuration / Mathf.Max(0.01f, SpeedMult);
            yield return TimedWait(telegraph);

            ClearTelegraphAction();
            if (_aborted || IsInterrupted())
            {
                HideChargeLine();
                yield break;
            }

            // 2) 돌진
            animator?.SetLoopAction(CatAnimationAction.BossCharge);
            SoundManager.Instance?.PlayBellySlam();

            float dashSpeed = chargeSpeed * SpeedMult;
            // 경고선 폭(chargeWidth)과 실제 피해 판정이 어긋나면 "보였는데 안 맞는" 불일치가 생기므로
            // 판정 반경은 최소 돌진 폭의 절반을 보장한다.
            float effectiveChargeHitRadius = Mathf.Max(chargeHitRadius, chargeWidth * 0.5f);
            float traveled = 0f;
            bool hitPlayer = false;
            bool wallSlam = false;
            float afterimageTimer = 0f;

            while (IsActive && IsAlive && traveled < chargeDistance)
            {
                if (IsInterrupted())
                {
                    break;
                }

                EnsurePlayer();
                if (_player == null) break;

                float step = dashSpeed * Time.deltaTime;

                // 0.1초 간격으로 잔상을 남겨 돌진 속도감을 강조한다.
                afterimageTimer -= Time.deltaTime;
                if (afterimageTimer <= 0f)
                {
                    afterimageTimer = 0.10f;
                    VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(1f, 0.3f, 0.1f, 0.65f));
                }

                // 전방에 벽/장애물이 있으면 스스로 들이받아 기절한다.
                if (TryDetectWallSlam(dir, step + 0.65f, out RaycastHit wallHit))
                {
                    wallSlam = true;

                    _stunTimer = Mathf.Max(_stunTimer, wallStunDuration);
                    animator?.SetLoopAction(CatAnimationAction.Stunned);
                    SoundManager.Instance?.PlayBellySlam();

                    VFXHelper.SpawnShockwaveRing(wallHit.point + Vector3.up * 0.15f, new Color(1f, 0.75f, 0.2f), 4.2f);
                    VFXHelper.SpawnDustPuff(wallHit.point);
                    VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 3.1f, "쿵!! 벽 충돌 기절!", new Color(1f, 0.92f, 0.2f), 1.45f);
                    GameManager.Instance?.cameraController?.Shake(0.45f, 0.40f);
                    GameManager.Instance?.cameraController?.PulseFov(-6f, 0.28f);

                    break;
                }

                _scriptedMoveSpeed = dashSpeed;
                MoveStep(dir * step);
                traveled += step;

                Vector3 toPlayer = _player.position - transform.position;
                toPlayer.y = 0f;
                if (!hitPlayer && toPlayer.magnitude <= effectiveChargeHitRadius)
                {
                    hitPlayer = true;

                    bool parried = _playerController != null && _playerController.IsParryActive;
                    bool dodged = !parried && _playerController != null && _playerController.IsInvulnerable;

                    Vector3 hitPoint = _player.position + Vector3.up * 1.1f;

                    // 회피/반격 중에도 호출해 PlayerController가 Perfect Dodge / Parry를 처리하게 한다.
                    _playerDamageable?.TakeDamage(chargeDamage, hitPoint, dir * 15f, 0.2f, true);

                    if (parried)
                    {
                        break;
                    }

                    if (dodged)
                    {
                        // 무적 회피 중에는 피해 없이 그대로 스쳐 지나간다(저스트 회피 보상).
                        UpdateLocomotionAnim();
                        yield return null;
                        continue;
                    }

                    VFXHelper.SpawnShockwaveRing(_player.position + Vector3.up * 0.1f, new Color(1f, 0.25f, 0.12f), 3.0f);
                    GameManager.Instance?.cameraController?.Shake(0.5f, 0.42f);
                    break;
                }

                UpdateLocomotionAnim();
                yield return null;
            }

            HideChargeLine();
            ClearTelegraphAction();
            StopMoving();

            bool stillValid = IsActive && IsAlive && !IsInterrupted();
            if (wallSlam)
            {
                yield return new WaitForSeconds(0.1f);
            }
            else if (stillValid)
            {
                animator?.PlayAction(CatAnimationAction.Hit, 0.35f);
                VFXHelper.SpawnDustPuff(transform.position);
                yield return new WaitForSeconds(0.45f);
            }
        }

        /// <summary>패턴 3 (Phase 2 전용): 광역 점프 내려찍기 — 0.75초 바닥 경고 후 반경 4.2m 충격파.</summary>
        private IEnumerator SlamPattern()
        {
            EnsurePlayer();
            if (_player == null) yield break;

            StopMoving();
            UpdateLocomotionAnim();
            FaceDirection(FlatDirectionToPlayer(), 1f);

            // 1) 전조: 바닥 경고 링 + 텔레그래프 플래시.
            animator?.SetLoopAction(CatAnimationAction.BossWindup);
            Vector3 slamCenter = transform.position;
            ShowWarningRing(slamCenter, slamRadius);
            VFXHelper.SpawnTelegraphFlash(transform.position + Vector3.up * 2.9f, new Color(1f, 0.55f, 0.1f));
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 3.0f, "지진 배치기!!", new Color(1f, 0.6f, 0.15f));
            SoundManager.Instance?.PlayBossRoar();

            float telegraph = slamTelegraphDuration;
            yield return TimedWait(telegraph);

            ClearTelegraphAction();
            HideWarningRing();

            if (_aborted || IsInterrupted())
            {
                yield break;
            }

            // 2) 점프 강타. 경고 링/크레이터/충격파/피해 판정 모두 같은 중심(slamCenter)을 쓴다.
            EnsurePlayer();
            FaceDirection(FlatDirectionToPlayer(), 1f);
            animator?.PlayAction(CatAnimationAction.Punch3, 0.6f);
            SoundManager.Instance?.PlayBellySlam();

            VFXHelper.SpawnShockwaveRing(slamCenter + Vector3.up * 0.1f, new Color(1f, 0.6f, 0.15f), slamRadius);
            VFXHelper.SpawnImpactCraterFlash(slamCenter, new Color(1f, 0.35f, 0.12f), 4.4f);
            VFXHelper.SpawnDustPuff(slamCenter);
            SoundManager.Instance?.PlayHeavyImpact();
            GameManager.Instance?.cameraController?.Shake(0.6f, 0.5f);
            GameManager.Instance?.cameraController?.PulseFov(-7f, 0.25f);

            // 3) 반경 내 광역 피해. 회피/반격 연출은 PlayerController.TakeDamage가 담당한다.
            if (_player != null && IsPlayerAlive() && FlatDistance(slamCenter, _player.position) <= slamRadius)
            {
                Vector3 hitPoint = _player.position + Vector3.up * 1.1f;
                Vector3 knockback = FlatDirectionToPlayer() * 13f;

                _playerDamageable?.TakeDamage(slamDamage, hitPoint, knockback, 0.25f, true);
            }

            yield return new WaitForSeconds(0.5f);
        }

        /// <summary>패턴 사이 숨고르기 + 느린 추적 (1초).</summary>
        private IEnumerator RestPattern()
        {
            _isAttackPatternActive = false;

            float t = 0f;
            while (t < restDuration)
            {
                if (!IsActive || !IsAlive || IsInterrupted())
                {
                    StopMoving();
                    yield break;
                }

                EnsurePlayer();
                if (_player != null)
                {
                    FaceDirection(FlatDirectionToPlayer(), Time.deltaTime);
                    if (FlatDistanceToPlayer() > punchRange * 0.9f)
                    {
                        MoveTowards(_player.position, moveSpeed * 0.55f);
                    }
                    else
                    {
                        StopMoving();
                    }
                }

                UpdateLocomotionAnim();
                t += Time.deltaTime;
                yield return null;
            }

            StopMoving();
            UpdateLocomotionAnim();
        }

        #endregion

        #region 피격 / 사망

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 knockbackForce = default, float stunDuration = 0f, bool isStagger = false)
        {
            if (_dead || amount <= 0f) return;

            // 활성화 전(인트로 연출 전) 원거리 저격으로 보스를 미리 깎지 못하게 한다.
            if (!IsActive)
            {
                if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Playing)
                {
                    // 중간 보스는 짧은 전용 인트로를, 최종 보스는 기존 풀 인트로를 사용한다.
                    if (isFinalBoss) GameManager.Instance.TriggerBossIntro(this);
                    else GameManager.Instance.TriggerMiniBossIntro(this);
                }
                return;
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
            float hitIntensity = Mathf.Clamp(amount / NyangrakDamageFeedback.HeavyHitThreshold, 0.55f, 1.65f);
            // 패턴 시전(슈퍼아머) 중에도 흔들림/백열 플래시가 확실히 읽히게 한다(처치 순간은 예외).
            if (_isAttackPatternActive && !isKill) hitIntensity *= superArmorHitIntensityScale;
            if (isKill) hitIntensity = Mathf.Max(hitIntensity, 1.85f);

            // 2단계 플래시 + HitStop 진동 + 스퀘시 + 방향성 리코일을 한 번에 시작한다.
            animator?.TriggerHitImpact(impactDir, hitIntensity);

            int comboCount = GameManager.Instance != null && GameManager.Instance.playerCombat != null
                ? GameManager.Instance.playerCombat.ComboCount
                : 0;
            SoundManager.Instance?.PlayHitImpact(hitIntensity, comboCount, isKill);
            VFXHelper.SpawnHitSpark(hitPoint, new Color(1f, 0.35f, 0.2f), 12);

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

            // 강타/처치 순간에는 십자 임팩트 플래시로 타격 프레임을 강조한다(처치 시 골드).
            if (isHeavyHit || isKill)
            {
                VFXHelper.SpawnImpactFlashCross(
                    hitPoint,
                    isKill ? NyangrakColors.KungFuGold : damageColor,
                    isKill ? killFlashCrossScale : heavyHitFlashCrossScale);
            }

            // 넉백 방향으로 스파크를 튕겨 맞은 방향을 눈으로 읽게 한다.
            if (knockbackForce.sqrMagnitude > 0.01f)
            {
                VFXHelper.SpawnHitBurstDirectional(hitPoint, knockbackForce.normalized,
                    new Color(1f, 0.65f, 0.25f), sparkCount);
            }

            // 패턴 시전 중에는 슈퍼아머로 밀리지 않는다(전조/판정 어긋남 방지).
            if (!_isAttackPatternActive)
            {
                Vector3 knockback = knockbackForce;
                if (knockback.sqrMagnitude < 0.01f)
                {
                    Vector3 away = transform.position - hitPoint;
                    away.y = 0f;
                    if (away.sqrMagnitude > 0.0001f) knockback = away.normalized * 2.5f;
                }
                _knockbackVelocity = Vector3.ClampMagnitude(
                    _knockbackVelocity + knockback * knockbackScale,
                    maxKnockbackSpeed);
            }

            if (stunDuration > 0f)
            {
                // 강한 공격의 기절은 슈퍼아머와 무관하게 항상 통한다(보스전 리듬).
                _stunTimer = Mathf.Max(_stunTimer, stunDuration);
                animator?.SetLoopAction(CatAnimationAction.Stunned);
            }
            else if (isStagger && !_isAttackPatternActive && _staggerImmunityTimer <= 0f)
            {
                _staggerTimer = Mathf.Max(_staggerTimer, staggerDuration);
                _staggerImmunityTimer = staggerImmunityDuration;
                animator?.PlayAction(CatAnimationAction.Hit, staggerDuration);
            }

            RefreshHealthBar();
            NotifyHealth();

            if (!IsPhase2 && CurrentHP <= MaxHP * phase2HpThreshold && CurrentHP > 0f)
            {
                EnterPhase2();
            }

            if (CurrentHP <= 0f) Die();
        }

        /// <summary>도핑 츄르 폭주 (Phase 2).</summary>
        private void EnterPhase2()
        {
            if (IsPhase2) return;
            IsPhase2 = true;

            animator?.SetFuryMode(true);
            animator?.PlayAction(CatAnimationAction.BossWindup, 0.6f);

            SoundManager.Instance?.PlayBossRoar();
            SoundManager.Instance?.PlayHeavyImpact();
            VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(1f, 0.2f, 0.1f), 4.5f);
            VFXHelper.SpawnSkillCastBurst(transform.position, new Color(1f, 0.22f, 0.10f), 4.2f);
            VFXHelper.SpawnImpactCraterFlash(transform.position, new Color(1f, 0.28f, 0.12f), 4.6f);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 3f, "도핑 츄르 폭주!!", new Color(1f, 0.25f, 0.15f));

            int bonusPct = Mathf.RoundToInt((phase2Multiplier - 1f) * 100f);
            string phase2Message = !string.IsNullOrEmpty(phase2Banner)
                ? phase2Banner
                : $"{bossName}이(가) 도핑 츄르를 빨았다!! 이동/공격속도 {bonusPct}% 증가!";
            GameManager.Instance?.ShowBanner(phase2Message, 3.2f);
            GameManager.Instance?.cameraController?.Shake(0.45f, 0.35f);
            GameManager.Instance?.cameraController?.PulseFov(-8f, 0.35f);

            if (_agent != null) _agent.speed = moveSpeed * SpeedMult;

            SpawnPhase2Summons();

            NotifyHealth();
        }

        /// <summary>Phase 2 진입 시 숨겨뒀던 호위대를 소환한다.</summary>
        private void SpawnPhase2Summons()
        {
            if (phase2Summons == null) return;

            bool spawned = false;
            foreach (EnemyAI summon in phase2Summons)
            {
                if (summon == null) continue;

                if (!summon.gameObject.activeSelf) summon.gameObject.SetActive(true);
                summon.detectRange = Mathf.Max(summon.detectRange, 36f);
                // 호위대는 1구간 레거시 카운트와 무관한 별도 적으로 취급한다.
                summon.isZone1Enemy = false;
                VFXHelper.SpawnSkillCastBurst(summon.transform.position, new Color(1f, 0.3f, 0.15f), 2.2f);
                spawned = true;
            }

            if (spawned)
            {
                SoundManager.Instance?.PlaySwarmSummon();
                VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 3.6f, "호위대 소환!!", new Color(1f, 0.55f, 0.2f), 1.35f);
            }
        }

        private void Die()
        {
            if (_dead) return;
            _dead = true;
            CurrentHP = 0f;
            IsActive = false;
            _isAttackPatternActive = false;

            if (_combatRoutine != null)
            {
                StopCoroutine(_combatRoutine);
                _combatRoutine = null;
            }
            StopAllCoroutines();

            HideWarningVisuals();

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
                animator.SetFuryMode(false);
                animator.ClearLoopAction();
                // 최종 보스는 백기(항복), 중간 보스는 쓰러짐 연출.
                animator.SetLoopAction(isFinalBoss ? CatAnimationAction.Surrender : CatAnimationAction.Dead);
            }

            VFXHelper.SpawnDustPuff(transform.position);
            VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(1f, 0.85f, 0.3f), 3.5f);

            RefreshHealthBar();
            NotifyHealth();

            if (isFinalBoss)
            {
                // 승리 슬로우모션 동안 호위대가 플레이어를 때리지 못하게 즉시 무력화한다.
                PacifyPhase2Summons();
                GameManager.Instance?.NotifyBossDefeated();
            }
            else
            {
                VFXHelper.SpawnImpactCraterFlash(transform.position, new Color(1f, 0.72f, 0.18f), 4.0f);
                DropBottleCapScatter();
                GameManager.Instance?.NotifyMiniBossDefeated(this);
                _encounter?.NotifyMemberDefeated(this);
                Destroy(gameObject, Mathf.Max(0.1f, minibossDestroyDelay));
            }
        }

        /// <summary>생존한 Phase 2 호위대를 전투 불가 상태로 만든다(항복 연출).</summary>
        private void PacifyPhase2Summons()
        {
            if (phase2Summons == null) return;

            foreach (EnemyAI summon in phase2Summons)
            {
                if (summon == null) continue;

                summon.enabled = false;

                NavMeshAgent summonAgent = summon.GetComponent<NavMeshAgent>();
                if (summonAgent != null)
                {
                    if (summonAgent.enabled && summonAgent.isOnNavMesh)
                    {
                        summonAgent.isStopped = true;
                        summonAgent.ResetPath();
                    }
                    summonAgent.enabled = false;
                }

                Collider[] summonColliders = summon.GetComponentsInChildren<Collider>(true);
                foreach (var col in summonColliders)
                {
                    if (col != null) col.enabled = false;
                }

                CatProceduralAnimator summonAnimator = summon.GetComponentInChildren<CatProceduralAnimator>(true);
                if (summonAnimator != null)
                {
                    summonAnimator.SetMoveSpeed(0f);
                    summonAnimator.ClearLoopAction();
                    summonAnimator.SetLoopAction(CatAnimationAction.Surrender);
                }
            }
        }

        /// <summary>중간 보스 처치 보상: 보틀캡을 4개 픽업으로 쪼개 주변에 뿌린다.</summary>
        private void DropBottleCapScatter()
        {
            if (bottleCapDrop <= 0) return;

            const int PickupCount = 4;
            int baseValue = bottleCapDrop / PickupCount;
            int remainder = bottleCapDrop - baseValue * PickupCount;

            for (int i = 0; i < PickupCount; i++)
            {
                float angle = (i / (float)PickupCount) * Mathf.PI * 2f + Random.Range(-0.35f, 0.35f);
                Vector3 dropPos = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.2f;
                int value = baseValue + (i == 0 ? remainder : 0);
                GameManager.Instance?.SpawnBottleCapDrop(dropPos, Mathf.Max(1, value));
            }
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
            if (_staggerImmunityTimer > 0f) _staggerImmunityTimer -= dt;
        }

        #endregion

        #region 이동 / 애니메이션

        private void MoveTowards(Vector3 destination, float speed)
        {
            if (_player == null) return;

            if (AgentReady)
            {
                _agent.isStopped = false;
                _agent.speed = speed;
                _agent.SetDestination(destination);
            }
            else
            {
                Vector3 dir = destination - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.0001f)
                {
                    float step = speed * Time.deltaTime;
                    transform.position += dir.normalized * Mathf.Min(step, dir.magnitude);
                    _fallbackMoveAmount = Mathf.Max(_fallbackMoveAmount, speed);
                }
            }
        }

        private void StopMoving()
        {
            _fallbackMoveAmount = 0f;
            _scriptedMoveSpeed = 0f;
            if (AgentReady)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
        }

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
                float dt = Time.deltaTime;
                if (dt > 0f)
                {
                    _fallbackMoveAmount = Mathf.Max(_fallbackMoveAmount, delta.magnitude / dt);
                }
            }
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

        private void FaceDirection(Vector3 dir, float dt)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            Quaternion target = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, Mathf.Clamp01(turnSpeed * dt));
        }

        private void UpdateLocomotionAnim()
        {
            if (animator == null) return;

            float speed = AgentReady ? _agent.velocity.magnitude : 0f;
            speed = Mathf.Max(speed, _fallbackMoveAmount);
            speed = Mathf.Max(speed, _scriptedMoveSpeed);

            _fallbackMoveAmount = 0f;
            _scriptedMoveSpeed = 0f;

            animator.SetMoveSpeed(Mathf.Clamp01(speed / Mathf.Max(0.01f, moveSpeed * SpeedMult)));
        }

        #endregion

        #region 경고 연출 (LineRenderer)

        private void CreateWarningVisuals()
        {
            _dangerMaterial = CreateDangerMaterial();

            // 돌진 경고선 — 바닥에 눕혀 아스팔트를 파고들지 않게 한다.
            GameObject lineGo = new GameObject("BossChargeWarningLine");
            lineGo.transform.SetParent(transform, false);
            lineGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _chargeLine = lineGo.AddComponent<LineRenderer>();
            ConfigureLine(_chargeLine, _dangerMaterial, ChargeWarningWidth, true);
            _chargeLine.positionCount = 2;
            _chargeLine.useWorldSpace = true;
            lineGo.SetActive(false);

            // 바닥 경고 링
            GameObject ringGo = new GameObject("BossPunchWarningRing");
            ringGo.transform.SetParent(transform, false);
            _warningRing = ringGo.AddComponent<LineRenderer>();
            ConfigureLine(_warningRing, _dangerMaterial, 0.12f, false);
            _warningRing.useWorldSpace = true;
            _warningRing.loop = true;
            _warningRing.positionCount = 48;
            ringGo.SetActive(false);
        }

        private static void ConfigureLine(LineRenderer line, Material mat, float width, bool stretch)
        {
            line.sharedMaterial = mat;
            line.widthMultiplier = width;
            line.numCapVertices = stretch ? 0 : 2;
            line.numCornerVertices = 2;
            line.textureMode = stretch ? LineTextureMode.Stretch : LineTextureMode.Tile;
            // 돌진 경고선은 오브젝트 로컬 Z축(바닥) 정렬, 링은 카메라 정렬.
            line.alignment = stretch ? LineAlignment.TransformZ : LineAlignment.View;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startColor = Color.white;
            line.endColor = Color.white;
        }

        private Material CreateDangerMaterial()
        {
            // URP/Unlit 투명 템플릿(빌드 보존 배리언트)으로 알파 블렌드 상태까지 완전히 구성한다.
            // 이전 구현은 _SrcBlend/_DstBlend를 설정하지 않아 빌드에서 검은 사각형으로 보였다.
            return VFXHelper.CreateUrpUnlitTransparentMaterial(dangerColor, false);
        }

        private void ShowChargeLine(Vector3 dir)
        {
            if (_chargeLine == null) return;

            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
            dir = dir.normalized;

            float y = transform.position.y + ChargeFloorHeight;
            Vector3 start = new Vector3(transform.position.x, y, transform.position.z) + dir * 0.6f;
            Vector3 end = new Vector3(transform.position.x, y, transform.position.z) + dir * chargeDistance;

            _chargeLine.SetPosition(0, start);
            _chargeLine.SetPosition(1, end);
            // 경고선 폭이 판정 반경(2*radius)과 시각적으로 일치하도록 최소 2.6을 보장한다.
            _chargeLine.widthMultiplier = Mathf.Max(ChargeWarningWidth, chargeWidth);
            _chargeLine.gameObject.SetActive(true);
        }

        private void HideChargeLine()
        {
            if (_chargeLine != null) _chargeLine.gameObject.SetActive(false);
        }

        private void ShowWarningRing(Vector3 center, float radius)
        {
            if (_warningRing == null) return;

            _warningRing.gameObject.SetActive(true);
            Vector3 c = center;
            c.y = transform.position.y + 0.05f;

            for (int i = 0; i < _warningRing.positionCount; i++)
            {
                float angle = (i / (float)_warningRing.positionCount) * Mathf.PI * 2f;
                _warningRing.SetPosition(i, c + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }
        }

        private void HideWarningRing()
        {
            if (_warningRing != null) _warningRing.gameObject.SetActive(false);
        }

        private void HideWarningVisuals()
        {
            HideChargeLine();
            HideWarningRing();
        }

        private void PulseWarningVisuals()
        {
            if (_warningRing != null && _warningRing.gameObject.activeSelf)
            {
                _warningRing.widthMultiplier = 0.1f + Mathf.Abs(Mathf.Sin(Time.time * 8f)) * 0.08f;
            }

            if (_chargeLine != null && _chargeLine.gameObject.activeSelf)
            {
                float baseWidth = Mathf.Max(ChargeWarningWidth, chargeWidth);
                _chargeLine.widthMultiplier = baseWidth + Mathf.Sin(Time.time * 12f) * 0.18f;
            }
        }

        #endregion

        #region 헬퍼

        private bool IsInterrupted()
        {
            return _stunTimer > 0f || _staggerTimer > 0f || !IsActive || !IsAlive || !IsGameplayActive();
        }

        /// <summary>
        /// 전조용 루프 애니메이션만 해제한다.
        /// 기절 중이면 기절 루프를 유지해야 별/스턴 연출이 끊기지 않는다.
        /// </summary>
        private void ClearTelegraphAction()
        {
            if (_stunTimer > 0f) return;
            animator?.ClearLoopAction();
        }

        /// <summary>
        /// duration 동안 대기하되, 중단 조건이 생기면 _aborted를 세우고 즉시 빠져나온다.
        /// _aborted는 호출하는 패턴 쪽에서 판정하므로 여기서 다시 초기화하지 않는다.
        /// </summary>
        private IEnumerator TimedWait(float duration)
        {
            float t = 0f;
            while (t < duration)
            {
                if (IsInterrupted())
                {
                    _aborted = true;
                    yield break;
                }
                t += Time.deltaTime;
                yield return null;
            }
        }

        private static bool IsGameplayActive()
        {
            return GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing;
        }

        private void EnsurePlayer()
        {
            if (_player != null) return;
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
                // 인터페이스 참조는 파괴된 Unity 오브젝트를 fake-null로 잡지 못하므로 직접 검사한다.
                if (_playerDamageable == null || _playerDamageable is UnityEngine.Object damagedObj && damagedObj == null)
                {
                    _playerDamageable = _player.GetComponent<IDamageable>();
                }
                if (_playerController == null) _playerController = _player.GetComponent<PlayerController>();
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

        private float FlatDistanceToPlayer()
        {
            if (_player == null) return float.MaxValue;
            return FlatDistance(transform.position, _player.position);
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private Vector3 FlatDirectionToPlayer()
        {
            if (_player == null) return transform.forward;
            Vector3 d = _player.position - transform.position;
            d.y = 0f;
            return d.sqrMagnitude > 0.0001f ? d.normalized : transform.forward;
        }

        /// <summary>
        /// 돌진 경로의 벽/장애물을 할당 없이 검사한다. 보스/피해 대상/아군/상점/픽업은 무시한다.
        /// </summary>
        private bool TryDetectWallSlam(Vector3 dir, float distance, out RaycastHit wallHit)
        {
            wallHit = default;

            Vector3 origin = transform.position + Vector3.up * 1.0f;
            int count = Physics.SphereCastNonAlloc(
                origin,
                0.75f,
                dir,
                _wallCastHits,
                distance,
                ~0,
                QueryTriggerInteraction.Ignore);

            float bestDistance = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _wallCastHits[i];
                Collider col = hit.collider;
                if (col == null) continue;

                Transform hitTransform = col.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;
                if (NyangrakCollisionFilter.IsDynamicActorCollider(col)) continue;

                // 바닥/경사면은 "벽"이 아니므로 제외한다.
                if (hit.normal.y > 0.55f) continue;

                if (hit.distance < bestDistance)
                {
                    bestDistance = hit.distance;
                    wallHit = hit;
                    found = true;
                }
            }

            if (!found) return false;

            // 구가 살짝 빗나간 얇은 지오메트리로 허위 벽슬램이 나지 않도록 접촉 지점이 실제로 고체인지 재확인한다.
            return Physics.CheckSphere(wallHit.point, 0.1f, ~0, QueryTriggerInteraction.Ignore);
        }

        private void NotifyHealth()
        {
            GameManager.Instance?.NotifyBossHealthChanged(bossName, CurrentHP, MaxHP, IsPhase2);
        }

        private void RefreshHealthBar()
        {
            if (!_healthBarResolved)
            {
                _healthBar = WorldHealthBarBridge.Resolve(worldHealthBar, this);
                _healthBarResolved = true;
            }
            _healthBar?.Refresh(CurrentHP, MaxHP);
        }

        #endregion

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.15f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, punchRange);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.2f, transform.forward * chargeDistance);
        }
    }
}
