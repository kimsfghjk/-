using System.Collections;
using UnityEngine;

namespace Nyangrak
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour, IDamageable
    {
        [Header("Stats")]
        [SerializeField] private float maxHP = 100f;
        [SerializeField] private float maxStamina = 100f;
        [SerializeField] private float moveSpeed = 6.8f;
        [SerializeField] private float jumpForce = 8.2f;
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float turnSmoothSpeed = 14f;

        [Header("Dodge Settings")]
        [SerializeField] private float dodgeStaminaCost = 25f;
        [SerializeField] private float dodgeSpeed = 14f;
        [SerializeField] private float dodgeDuration = 0.28f;
        [SerializeField] private float dodgeInvulnDuration = 0.36f;

        [Header("Stamina Regen")]
        [SerializeField] private float staminaRegenRate = 24f;
        [SerializeField] private float staminaRegenDelay = 0.6f;

        [Header("Control Feel")]
        [SerializeField] private float coyoteTime = 0.13f;
        [SerializeField] private float jumpBufferTime = 0.14f;
        [SerializeField] private float dodgeBufferTime = 0.15f;
        [SerializeField] private float groundAcceleration = 28f;
        [SerializeField] private float groundDeceleration = 24f;
        [SerializeField] private float airAcceleration = 14f;

        [Header("Double Jump")]
        [SerializeField] private int maxAirJumps = 1;
        [SerializeField] private float doubleJumpForce = 7.8f;
        [SerializeField] private float doubleJumpAirBoost = 1.12f;

        [Header("Wall Run")]
        [SerializeField] private float wallRunSpeed = 9.4f;
        [SerializeField] private float maxWallRunDuration = 1.65f;
        [SerializeField] private float wallRunStaminaCostPerSecond = 28f;
        [SerializeField] private float wallRunMinStartStamina = 10f;
        [SerializeField] private float wallCheckDistance = 0.88f;
        [SerializeField] private float wallJumpUpForce = 8.4f;
        [SerializeField] private float wallJumpAwaySpeed = 7.0f;
        [SerializeField] private float wallJumpForwardSpeed = 6.2f;
        [SerializeField] private float wallRunCameraRoll = 11f;
        [SerializeField] private float wallRunFovBoost = 6f;
        [SerializeField] private float minRunnableWallHeight = 2.0f;
        [SerializeField] private float wallProbeHeight = 0.9f;

        [Header("Parry & Hit Feedback")]
        [SerializeField] private float parryInvulnDuration = 0.60f;
        [SerializeField] private float parryStaminaRestore = 40f;
        [SerializeField] private float perfectDodgeStaminaRestore = 35f;
        [SerializeField] private float hitInvulnDuration = 0.25f;

        public float MaxHP => maxHP;
        public float CurrentHP { get; private set; }
        public float MaxStamina => maxStamina;
        public float CurrentStamina { get; private set; }
        public PlayerState CurrentState { get; private set; } = PlayerState.Idle;
        public bool IsAlive => CurrentHP > 0f && CurrentState != PlayerState.Dead;
        public bool IsInvulnerable => _invulnTimer > 0f;
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public bool IsParryActive => _parryTimer > 0f;
        public Transform Transform => transform;
        public CatProceduralAnimator Animator { get; private set; }

        /// <summary>True while the player is running along a wall.</summary>
        public bool IsWallRunning { get; private set; }
        /// <summary>-1 = wall on the left, +1 = wall on the right, 0 = no wall run.</summary>
        public int WallRunSide { get; private set; }
        /// <summary>Horizontal normal of the wall currently being run (world space).</summary>
        public Vector3 WallNormal { get; private set; }
        /// <summary>1 at wall-run start, easing to 0 as the run expires.</summary>
        public float WallRunStaminaRatio { get; private set; }
        /// <summary>공중에서 추가로 사용 가능한 남은 점프 횟수 (2단 점프).</summary>
        public int AirJumpsRemaining => _airJumpsRemaining;
        public int MaxAirJumps => maxAirJumps;

        /// <summary>저스트 회피(Perfect Dodge)가 성공했을 때 발동.</summary>
        public event System.Action OnPerfectDodge;
        /// <summary>태극 반격 자세 중 적의 공격을 받아내는 데 성공했을 때 발동.</summary>
        public event System.Action OnParrySuccess;
        /// <summary>실제로 피해를 입었을 때 발동 (무적 회피 제외).</summary>
        public event System.Action OnPlayerDamaged;
        /// <summary>벽 달리기를 시작할 때 발동.</summary>
        public event System.Action OnWallRunStart;
        /// <summary>벽 점프를 발동할 때 발동.</summary>
        public event System.Action OnWallJump;
        /// <summary>공중 2단 점프를 발동할 때 발동.</summary>
        public event System.Action OnDoubleJump;
        /// <summary>공격/스킬/패링 등 진행 중인 액션이 회피·피격·사망으로 중단될 때 발동.</summary>
        public event System.Action OnActionInterrupted;

        /// <summary>공격 중이더라도 회피로 캔슬 가능한 상태인지.</summary>
        public bool CanCancelIntoDodge => IsAlive && (CurrentState == PlayerState.Attack || CurrentState == PlayerState.Idle || CurrentState == PlayerState.Move || CurrentState == PlayerState.WallRun || CurrentState == PlayerState.Jump);

        private CharacterController _cc;
        private Vector3 _velocity;
        private Vector3 _horizontalVelocity;
        private Vector3 _externalImpulse;
        private float _externalImpulseTimer;

        private float _actionLockTimer;
        private bool _allowSlowMoveDuringLock;
        private float _dodgeTimer;
        private Vector3 _dodgeDir;
        private float _invulnTimer;
        private float _parryTimer;
        private float _staminaDelayTimer;
        private float _perfectDodgeWindow;
        private bool _perfectDodgeTriggered;
        private bool _bulletTimeActive;

        // Jump / dodge input feel
        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private float _dodgeBufferTimer;
        private int _airJumpsRemaining;
        private float _doubleJumpCooldown;

        // Wall run state
        private float _wallRunTimer;
        private Vector3 _wallRunDir;
        private float _wallRunAttachCooldown;
        private float _wallLostGrace;
        private float _wallInputReleaseTimer;
        private Vector3 _lastWallNormal;
        private float _sameWallBlockTimer;
        private float _wallRunFxTimer;
        private float _wallRunAfterimageTimer;
        private float _wallRunSpeedLineTimer;
        private float _wallRunTextCooldown;

        // Wall-run corner chaining (inner concave / outer convex 90° corners)
        private const float CornerBlendDuration = 0.14f;
        private Vector3 _wallTargetNormal;
        private Vector3 _wallTargetDir;
        private float _cornerBlendTimer;
        private float _cornerTransitionCooldown;
        private float _cornerBonusCooldown;
        private float _cornerCameraAssistTimer;
        private bool _cornerBlendOuter;

        // Landing / footsteps
        private bool _wasGrounded;
        private float _minAirVelY;
        private float _footstepTimer;
        private float _dustTimer;

        // Zero-GC wall-run probe overlap buffer (IsProbeOriginClear runs several times per frame).
        private readonly Collider[] _probeBuffer = new Collider[8];

        /// <summary>공용 팔레트 색상(NyangrakColors)의 알파만 바꿔 재사용한다.</summary>
        private static Color WithAlpha(Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, alpha);
        }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            Animator = GetComponent<CatProceduralAnimator>();
            CurrentHP = maxHP;
            CurrentStamina = maxStamina;
            _airJumpsRemaining = Mathf.Max(0, maxAirJumps);
            _wasGrounded = _cc != null && _cc.isGrounded;

            // 레이어 미할당 씬 배치를 표준 Player 레이어로 자동 보정한다(충돌 필터 일관성).
            if (gameObject.layer == 0 && NyangrakLayers.PlayerLayer >= 0)
            {
                NyangrakLayers.SetLayerRecursively(gameObject, NyangrakLayers.PlayerLayer);
            }
        }

        private void Update()
        {
            if (!IsAlive)
            {
                _horizontalVelocity = Vector3.zero;
                ApplyGravityOnly();
                return;
            }

            float dt = Time.deltaTime;

            if (_invulnTimer > 0f) _invulnTimer -= dt;
            if (_parryTimer > 0f) _parryTimer = Mathf.Max(0f, _parryTimer - dt);
            if (_perfectDodgeWindow > 0f) _perfectDodgeWindow -= dt;
            if (IsWallRunning)
            {
                _staminaDelayTimer = staminaRegenDelay;
            }
            else if (_staminaDelayTimer > 0f) _staminaDelayTimer -= dt;
            else if (CurrentStamina < maxStamina)
            {
                CurrentStamina = Mathf.Min(maxStamina, CurrentStamina + staminaRegenRate * dt);
            }

            if (_jumpBufferTimer > 0f) _jumpBufferTimer -= dt;
            if (_dodgeBufferTimer > 0f) _dodgeBufferTimer -= dt;
            if (_doubleJumpCooldown > 0f) _doubleJumpCooldown -= dt;
            if (_wallRunAttachCooldown > 0f) _wallRunAttachCooldown -= dt;
            if (_sameWallBlockTimer > 0f) _sameWallBlockTimer -= dt;
            if (_wallRunTextCooldown > 0f) _wallRunTextCooldown -= dt;

            bool canControl = GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing;
            if (!canControl)
            {
                if (IsWallRunning) StopWallRun();
                _horizontalVelocity = Vector3.zero;
                Animator?.SetMoveSpeed(0f);
                ApplyGravityOnly();
                _wasGrounded = _cc.isGrounded;
                return;
            }

            // ---- Grounded / coyote / landing tracking ----
            bool grounded = _cc.isGrounded;
            if (grounded)
            {
                if (!_wasGrounded) HandleLanding();
                _coyoteTimer = coyoteTime;
                _airJumpsRemaining = Mathf.Max(0, maxAirJumps);
                _minAirVelY = 0f;
            }
            else
            {
                _coyoteTimer = Mathf.Max(0f, _coyoteTimer - dt);
                _minAirVelY = Mathf.Min(_minAirVelY, _velocity.y);
            }
            _wasGrounded = grounded;

            // ---- Buffered inputs ----
            if (NyangrakInput.JumpPressed) _jumpBufferTimer = jumpBufferTime;
            if (NyangrakInput.DodgePressed) _dodgeBufferTimer = dodgeBufferTime;

            // Key 1: Use Tuna Can
            if (NyangrakInput.UseTunaPressed)
            {
                GameManager.Instance?.TryUseTunaCan();
            }

            // External impulse (Belly Slam lunge or knockback)
            if (_externalImpulseTimer > 0f)
            {
                _externalImpulseTimer -= dt;
                _cc.Move(_externalImpulse * dt);
                _externalImpulse = Vector3.Lerp(_externalImpulse, Vector3.zero, 1f - Mathf.Exp(-4f * dt));
            }

            // ---- Wall run active ----
            if (IsWallRunning)
            {
                UpdateWallRun();
                return;
            }

            // Dodge active
            if (_dodgeTimer > 0f)
            {
                _dodgeTimer -= dt;
                Vector3 move = _dodgeDir * dodgeSpeed;
                _velocity.y += gravity * dt;
                move.y = _velocity.y;
                _cc.Move(move * dt);
                if (_dodgeTimer <= 0f)
                {
                    CurrentState = PlayerState.Idle;
                }
                Animator?.SetGrounded(_cc.isGrounded);
                return;
            }

            // Action lock (Attack / Skill / Hit)
            if (_actionLockTimer > 0f)
            {
                // Dodge-cancel: Shift during an attack instantly cancels the attack into a dodge.
                if (CurrentState == PlayerState.Attack
                    && NyangrakInput.DodgePressed
                    && CurrentStamina >= dodgeStaminaCost
                    && CanCancelIntoDodge)
                {
                    CancelActionForDodge();
                    return;
                }

                _actionLockTimer -= dt;
                if (_allowSlowMoveDuringLock)
                {
                    HandleMovement(0.32f, false);
                }
                else
                {
                    ApplyGravityOnly();
                }

                if (_actionLockTimer <= 0f && CurrentState != PlayerState.Dead)
                {
                    CurrentState = PlayerState.Idle;
                }
                Animator?.SetGrounded(_cc.isGrounded);
                return;
            }

            // Try Dodge (buffered Left Shift so rapid presses after a recovery never drop)
            if (_dodgeBufferTimer > 0f && CurrentStamina >= dodgeStaminaCost)
            {
                _dodgeBufferTimer = 0f;
                StartDodge();
                return;
            }

            // Normal movement & Jump
            HandleMovement(1f, true);
        }

        private Vector2 ReadMoveInput()
        {
            Vector2 v = NyangrakInput.Move;
            return v.sqrMagnitude > 1f ? v.normalized : v;
        }

        private Vector3 GetCameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.001f) return Vector3.zero;
            Transform cam = Camera.main != null ? Camera.main.transform : null;
            if (cam == null) return new Vector3(input.x, 0f, input.y).normalized;

            Vector3 fwd = cam.forward;
            fwd.y = 0f;
            fwd.Normalize();
            Vector3 right = cam.right;
            right.y = 0f;
            right.Normalize();
            return (fwd * input.y + right * input.x).normalized;
        }

        private void HandleMovement(float speedMultiplier, bool allowJump)
        {
            float dt = Time.deltaTime;
            Vector2 input = ReadMoveInput();
            Vector3 moveDir = GetCameraRelativeDirection(input);
            bool grounded = _cc.isGrounded;

            if (grounded && _velocity.y < 0f)
            {
                _velocity.y = -2f;
            }

            // Jump: input buffer + coyote time so late/early presses still feel responsive.
            if (allowJump && _jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
                _doubleJumpCooldown = 0.08f;
                _wallRunAttachCooldown = 0.09f;
                _velocity.y = jumpForce;
                CurrentState = PlayerState.Jump;
                Animator?.PlayAction(CatAnimationAction.Jump, 0.35f);
                SoundManager.Instance?.PlayJump();
                VFXHelper.SpawnDustPuff(transform.position);
            }
            else if (allowJump && _jumpBufferTimer > 0f && !grounded && _coyoteTimer <= 0f
                     && _airJumpsRemaining > 0 && _doubleJumpCooldown <= 0f)
            {
                ExecuteDoubleJump(moveDir);
            }

            // Variable jump height: releasing Space early clips the rise for crisp short hops.
            if (!grounded && !IsWallRunning && _velocity.y > 2.5f && NyangrakInput.JumpReleased)
            {
                _velocity.y *= 0.62f;
            }

            _velocity.y += gravity * dt;

            // ---- Wall run attach ----
            if (allowJump && !grounded && _wallRunAttachCooldown <= 0f && moveDir.sqrMagnitude > 0.05f
                && CurrentStamina >= wallRunMinStartStamina
                && TryDetectRunnableWall(out RaycastHit wallHit, out int wallSide))
            {
                // Don't latch when the player is actively steering away from the wall.
                if (Vector3.Dot(moveDir, wallHit.normal) < 0.65f)
                {
                    StartWallRun(wallHit, wallSide, moveDir);
                    return;
                }
            }

            if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-turnSmoothSpeed * dt));
                if (allowJump && grounded)
                {
                    CurrentState = PlayerState.Move;
                }
            }
            else if (allowJump && grounded)
            {
                CurrentState = PlayerState.Idle;
            }

            Vector3 targetHorizontal = moveDir * (moveSpeed * speedMultiplier);
            ApplyHorizontalInertia(targetHorizontal, grounded, dt);

            _cc.Move((_horizontalVelocity + Vector3.up * _velocity.y) * dt);

            Animator?.SetMoveSpeed(Mathf.Clamp01(_horizontalVelocity.magnitude / Mathf.Max(0.01f, moveSpeed)));
            Animator?.SetGrounded(_cc.isGrounded);

            if (allowJump) UpdateFootsteps(moveDir, _cc.isGrounded);
        }

        /// <summary>
        /// Crisp accel/decel on the ground, limited air steering in the air. Air control never
        /// scrubs momentum that already points along the input, so wall-jump speed survives the arc.
        /// </summary>
        private void ApplyHorizontalInertia(Vector3 targetVelocity, bool grounded, float dt)
        {
            if (grounded)
            {
                float accel = targetVelocity.sqrMagnitude >= _horizontalVelocity.sqrMagnitude
                    ? groundAcceleration
                    : groundDeceleration;
                _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVelocity, accel * dt);
                return;
            }

            Vector3 delta = targetVelocity - _horizontalVelocity;
            delta.y = 0f;

            if (targetVelocity.sqrMagnitude > 0.01f
                && _horizontalVelocity.sqrMagnitude > targetVelocity.sqrMagnitude + 0.05f)
            {
                Vector3 velDir = _horizontalVelocity.normalized;
                if (Vector3.Dot(targetVelocity.normalized, velDir) > 0.25f)
                {
                    // Already flying faster than the walk target in (roughly) this direction:
                    // keep the speed, steer sideways only.
                    delta -= velDir * Mathf.Min(0f, Vector3.Dot(delta, velDir));
                }
            }

            _horizontalVelocity += Vector3.ClampMagnitude(delta, airAcceleration * dt);
        }

        private void HandleLanding()
        {
            if (_minAirVelY < -5.5f)
            {
                VFXHelper.SpawnDustPuff(transform.position);
                float intensity = Mathf.InverseLerp(-5.5f, -15f, _minAirVelY);
                SoundManager.Instance?.PlayLanding(Mathf.Lerp(0.45f, 1.0f, intensity));
            }
            _minAirVelY = 0f;
        }

        /// <summary>공중 2단 점프: 낙하 속도를 끊고 입력 방향으로 날렵하게 재도약한다.</summary>
        private void ExecuteDoubleJump(Vector3 moveDir)
        {
            _jumpBufferTimer = 0f;
            _airJumpsRemaining = Mathf.Max(0, _airJumpsRemaining - 1);
            _doubleJumpCooldown = 0.12f;
            _wallRunAttachCooldown = 0.08f;

            _velocity.y = doubleJumpForce;

            if (moveDir.sqrMagnitude > 0.05f)
            {
                Vector3 dir = moveDir.normalized;
                float carrySpeed = Mathf.Max(_horizontalVelocity.magnitude, moveSpeed * doubleJumpAirBoost);
                _horizontalVelocity = dir * carrySpeed;
                FaceDirectionImmediate(dir);
            }

            CurrentState = PlayerState.Jump;
            Animator?.PlayAction(CatAnimationAction.DoubleJump, 0.40f);
            SoundManager.Instance?.PlayDoubleJump();

            Color airCyan = new Color(0.55f, 0.96f, 1f);
            VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.08f, airCyan, 1.85f);
            VFXHelper.SpawnDustPuff(transform.position + Vector3.up * 0.10f, new Color(0.85f, 0.96f, 1f, 0.65f));
            VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(0.50f, 0.96f, 1f, 0.62f));
            VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.65f, Vector3.up, airCyan, 5);
            GameManager.Instance?.cameraController?.PulseFov(3.5f, 0.18f);

            OnDoubleJump?.Invoke();
        }

        private void UpdateFootsteps(Vector3 moveDir, bool grounded)
        {
            if (!grounded || moveDir.sqrMagnitude <= 0.25f)
            {
                _footstepTimer = 0f;
                _dustTimer = 0f;
                return;
            }

            float dt = Time.deltaTime;

            _footstepTimer -= dt;
            if (_footstepTimer <= 0f)
            {
                _footstepTimer = 0.28f;
                SoundManager.Instance?.PlayFootstep();
            }

            _dustTimer -= dt;
            if (_dustTimer <= 0f)
            {
                _dustTimer = 0.56f;
                VFXHelper.SpawnDustPuff(transform.position + Vector3.up * 0.05f);
            }
        }

        // ==================== WALL RUN ====================

        /// <summary>Casts the four side rays and returns the closest runnable wall.</summary>
        private bool TryDetectRunnableWall(out RaycastHit bestHit, out int side)
        {
            bestHit = default;
            side = 0;

            Vector3 origin = transform.position + Vector3.up * wallProbeHeight;
            Vector3 right = transform.right;
            Vector3 forward = transform.forward;

            float bestDistance = float.MaxValue;
            bool found = false;

            found |= CastForWall(origin, -right, ref bestHit, ref bestDistance);
            found |= CastForWall(origin, right, ref bestHit, ref bestDistance);
            found |= CastForWall(origin, (-right + forward * 0.55f).normalized, ref bestHit, ref bestDistance);
            found |= CastForWall(origin, (right + forward * 0.55f).normalized, ref bestHit, ref bestDistance);

            if (!found) return false;

            // +1 when the wall sits on the player's right, -1 when it sits on the left.
            side = Vector3.Dot(transform.right, -bestHit.normal) >= 0f ? 1 : -1;
            return true;
        }

        private bool CastForWall(Vector3 origin, Vector3 dir, ref RaycastHit bestHit, ref float bestDistance)
        {
            if (!Physics.Raycast(origin, dir, out RaycastHit hit, wallCheckDistance, ~0, QueryTriggerInteraction.Ignore))
                return false;
            if (!IsRunnableWall(hit)) return false;
            if (hit.distance >= bestDistance) return false;

            bestDistance = hit.distance;
            bestHit = hit;
            return true;
        }

        private bool IsRunnableWall(RaycastHit hit)
        {
            if (hit.transform.IsChildOf(transform)) return false;
            if (Mathf.Abs(hit.normal.y) >= 0.22f) return false;
            if (NyangrakCollisionFilter.IsDynamicActorCollider(hit.collider)) return false;
            if (hit.collider.GetComponentInParent<CharacterController>() != null) return false;
            if (hit.collider.bounds.size.y < minRunnableWallHeight) return false;

            // Right after a wall jump: refuse the SAME wall briefly, but allow an opposite one
            // so wall-to-wall chaining still works.
            if (_sameWallBlockTimer > 0f && Vector3.Dot(hit.normal, _lastWallNormal) > 0.72f) return false;

            return true;
        }

        private void StartWallRun(RaycastHit wallHit, int side, Vector3 desiredDir)
        {
            Vector3 wallForward = Vector3.Cross(wallHit.normal, Vector3.up).normalized;
            if (wallForward.sqrMagnitude < 0.01f) return;
            if (Vector3.Dot(wallForward, desiredDir) < 0f) wallForward = -wallForward;

            // Compute wall side relative to the actual wall-run heading so the lean
            // always tilts away from the brick regardless of approach angle.
            Vector3 runRight = Vector3.Cross(Vector3.up, wallForward);
            side = Vector3.Dot(runRight, -wallHit.normal) >= 0f ? 1 : -1;

            if (CurrentStamina < wallRunMinStartStamina) return;

            IsWallRunning = true;
            WallRunSide = side;
            WallNormal = wallHit.normal;
            _wallRunDir = wallForward;
            _wallRunTimer = maxWallRunDuration;
            _staminaDelayTimer = staminaRegenDelay;
            WallRunStaminaRatio = Mathf.Clamp01(CurrentStamina / Mathf.Max(1f, maxStamina));
            _airJumpsRemaining = Mathf.Max(0, maxAirJumps);
            _wallLostGrace = 0f;
            _wallInputReleaseTimer = 0f;
            _wallRunFxTimer = 0f;
            _wallRunAfterimageTimer = 0.10f;
            _wallRunSpeedLineTimer = 0.12f;
            CurrentState = PlayerState.WallRun;

            // Fresh run: no corner blend, no pending transition or reward lockout.
            _wallTargetNormal = wallHit.normal;
            _wallTargetDir = wallForward;
            _cornerBlendTimer = 0f;
            _cornerTransitionCooldown = 0f;
            _cornerBonusCooldown = 0f;
            _cornerCameraAssistTimer = 0f;
            _cornerBlendOuter = false;

            // Smooth buoyant arc preserving upward jump momentum along the alley wall.
            _velocity.y = Mathf.Max(_velocity.y * 0.45f, 1.85f);
            _horizontalVelocity = wallForward * wallRunSpeed;

            Animator?.SetLoopAction(side < 0 ? CatAnimationAction.WallRunLeft : CatAnimationAction.WallRunRight);
            Animator?.SetMoveSpeed(1f);
            Animator?.SetGrounded(false);

            GameManager.Instance?.cameraController?.SetWallRunRoll(side * wallRunCameraRoll);
            GameManager.Instance?.cameraController?.SetSpeedFov(wallRunFovBoost);

            SoundManager.Instance?.PlayWallRunStep();
            VFXHelper.SpawnWallRunSpark(wallHit.point, wallHit.normal);
            VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 1.0f, wallForward, NyangrakColors.WallRunCyan, 7);

            if (_wallRunTextCooldown <= 0f)
            {
                _wallRunTextCooldown = 0.7f;
                VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "벽 달리기!", NyangrakColors.WallRunCyan, 1.15f);
            }

            OnWallRunStart?.Invoke();
        }

        private void UpdateWallRun()
        {
            float dt = Time.deltaTime;

            // Touching the ground ends the run.
            if (_cc.isGrounded)
            {
                StopWallRun();
                return;
            }

            // Shift breaks out into a dodge, nudged away from the wall so we never roll into it.
            if (NyangrakInput.DodgePressed && CurrentStamina >= dodgeStaminaCost)
            {
                Vector3 awayDir = (WallNormal * 1.1f + _wallRunDir * 0.65f).normalized;
                StopWallRun();
                StartDodge(awayDir);
                return;
            }

            // Space (buffered) → wall jump.
            if (_jumpBufferTimer > 0f)
            {
                ExecuteWallJump();
                return;
            }

            // Corner timers: transition lockout, momentum reward lockout, camera assist window.
            if (_cornerTransitionCooldown > 0f) _cornerTransitionCooldown -= dt;
            if (_cornerBonusCooldown > 0f) _cornerBonusCooldown -= dt;
            if (_cornerCameraAssistTimer > 0f) _cornerCameraAssistTimer -= dt;

            // Smoothly slerp the visual/logical frame toward the corner target. The target normal is
            // already authoritative for the wall hold below, so re-verification never lags a corner.
            if (_cornerBlendTimer > 0f)
            {
                _cornerBlendTimer = Mathf.Max(0f, _cornerBlendTimer - dt);
                float blend = 1f - Mathf.Exp(-18f * dt);
                WallNormal = Vector3.Slerp(WallNormal, _wallTargetNormal, blend).normalized;
                _wallRunDir = Vector3.Slerp(_wallRunDir, _wallTargetDir, blend).normalized;

                if (_cornerBlendTimer <= 0f)
                {
                    WallNormal = _wallTargetNormal;
                    _wallRunDir = _wallTargetDir;
                    _cornerBlendOuter = false;
                }
            }
            else
            {
                _wallTargetNormal = WallNormal;
                _wallTargetDir = _wallRunDir;
            }

            // Re-verify the wall so curved walls and corners stay smooth. During a corner blend the
            // hold ray immediately tests against the NEW wall normal, so the seam is never lost.
            Vector3 rayOrigin = transform.position + Vector3.up * wallProbeHeight;
            Vector3 holdNormal = _cornerBlendTimer > 0f ? _wallTargetNormal : WallNormal;
            float holdDistance = _cornerBlendTimer > 0f ? wallCheckDistance + 0.75f : wallCheckDistance + 0.25f;
            bool wallHeld = Physics.Raycast(rayOrigin, -holdNormal, out RaycastHit wallHit, holdDistance, ~0, QueryTriggerInteraction.Ignore)
                && IsRunnableWall(wallHit);

            if (wallHeld)
            {
                _wallLostGrace = 0f;

                if (_cornerBlendTimer <= 0f)
                {
                    WallNormal = wallHit.normal;
                    Vector3 wallForward = Vector3.Cross(WallNormal, Vector3.up).normalized;
                    if (Vector3.Dot(wallForward, _wallRunDir) < 0f) wallForward = -wallForward;
                    _wallRunDir = wallForward;
                    _wallTargetNormal = WallNormal;
                    _wallTargetDir = _wallRunDir;
                }

                // ---- Inner (concave) corner: a genuinely different wall directly ahead. ----
                if (_cornerTransitionCooldown <= 0f
                    && TryDetectInnerCorner(out RaycastHit frontHit, out Vector3 innerForward))
                {
                    TransitionWallRunCorner(frontHit, innerForward, isOuterCorner: false);
                }
            }
            else
            {
                // ---- Outer (convex) corner: wrap around the edge before losing the wall. ----
                if (_cornerTransitionCooldown <= 0f
                    && TryDetectOuterCorner(rayOrigin, out RaycastHit cornerHit, out Vector3 cornerForward))
                {
                    TransitionWallRunCorner(cornerHit, cornerForward, isOuterCorner: true);
                }
                else
                {
                    // A committed corner owns the short blend window: a one-frame seam at the
                    // edge must never drop the run while the cat is still wrapping onto the face.
                    if (_cornerBlendTimer > 0f)
                    {
                        _wallLostGrace = Mathf.Min(_wallLostGrace + dt, 0.10f);
                    }
                    else
                    {
                        _wallLostGrace += dt;
                        if (_wallLostGrace > 0.11f)
                        {
                            StopWallRun();
                            return;
                        }
                    }
                }
            }

            // Letting go of the movement keys for a beat drops the player off the wall.
            Vector2 input = ReadMoveInput();
            if (input.sqrMagnitude < 0.05f)
            {
                _wallInputReleaseTimer += dt;
                if (_wallInputReleaseTimer > 0.16f)
                {
                    StopWallRun();
                    return;
                }
            }
            else
            {
                _wallInputReleaseTimer = 0f;
            }

            // Duration & SP drain.
            _wallRunTimer -= dt;
            CurrentStamina = Mathf.Max(0f, CurrentStamina - wallRunStaminaCostPerSecond * dt);
            _staminaDelayTimer = staminaRegenDelay;

            float timeRatio = Mathf.Clamp01(_wallRunTimer / Mathf.Max(0.01f, maxWallRunDuration));
            float staminaRatio = Mathf.Clamp01(CurrentStamina / Mathf.Max(1f, maxStamina));
            WallRunStaminaRatio = Mathf.Min(timeRatio, staminaRatio);
            if (_wallRunTimer <= 0f || CurrentStamina <= 0f)
            {
                // Time or SP exhausted: peel off the wall with a small outward push.
                _lastWallNormal = WallNormal;
                _sameWallBlockTimer = 0.18f;
                _wallRunAttachCooldown = 0.15f;
                Vector3 push = WallNormal * 2.5f + _wallRunDir * (wallRunSpeed * 0.55f);
                StopWallRun();
                _horizontalVelocity = new Vector3(push.x, 0f, push.z);
                return;
            }

            // Buoyant arc: rise early, sink toward the end. A corner blend keeps the arc buoyant.
            if (_cornerBlendTimer > 0f)
            {
                _velocity.y = Mathf.Lerp(_velocity.y, 0.95f, 1f - Mathf.Exp(-10f * dt));
                _velocity.y = Mathf.Max(_velocity.y, 0.85f);
            }
            else
            {
                _velocity.y = Mathf.Lerp(-1.4f, 1.3f, WallRunStaminaRatio);
            }

            // Smooth camera yaw assist so the player automatically looks into the next alley.
            ThirdPersonCamera wallCam = GameManager.Instance != null ? GameManager.Instance.cameraController : null;
            if (wallCam != null)
            {
                if (_cornerCameraAssistTimer > 0f)
                {
                    // Corner sweep: swing the view smoothly around the 90° bend.
                    wallCam.AssistYawTowards(_wallRunDir, 5.5f);
                }
                else if (wallCam.TimeSinceMouseMove > 1.2f)
                {
                    // Straight-wall comfort pass: only after the mouse has been idle for a while,
                    // so the camera settles behind the run without ever fighting active aiming.
                    wallCam.AssistYawTowards(_wallRunDir, 1.2f);
                }
            }

            // Keep the stored momentum on the current tangent so curved walls release cleanly.
            _horizontalVelocity = _wallRunDir * wallRunSpeed;

            Vector3 stickNormal = _cornerBlendTimer > 0f ? _wallTargetNormal : WallNormal;
            Vector3 wallMove = _wallRunDir * wallRunSpeed - stickNormal * 3.0f + Vector3.up * _velocity.y;
            if (_cornerBlendTimer > 0f && _cornerBlendOuter)
            {
                // Gentle wrap pull toward the new face so the cat hugs around a convex corner.
                Vector3 wrapPull = _wallTargetDir * 2.2f - _wallTargetNormal * 2.6f;
                wrapPull.y = 0f;
                wallMove += wrapPull;
            }
            _cc.Move(wallMove * dt);

            Quaternion targetRot = Quaternion.LookRotation(_wallRunDir);
            float rotSpeed = _cornerBlendTimer > 0f ? 16f : turnSmoothSpeed;
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-rotSpeed * dt));

            Animator?.SetMoveSpeed(1f);
            Animator?.SetGrounded(false);

            // Paw sparks + SFX every 0.16s, afterimages every 0.26s, speed lines every 0.30s.
            _wallRunFxTimer -= dt;
            if (_wallRunFxTimer <= 0f)
            {
                _wallRunFxTimer = 0.16f;
                Vector3 sparkPos = transform.position + Vector3.up * 0.55f - WallNormal * 0.18f;
                VFXHelper.SpawnWallRunSpark(sparkPos, WallNormal);
                SoundManager.Instance?.PlayWallRunStep();
            }

            _wallRunAfterimageTimer -= dt;
            if (_wallRunAfterimageTimer <= 0f)
            {
                _wallRunAfterimageTimer = 0.26f;
                VFXHelper.SpawnAfterimage(transform.position, transform.rotation, WithAlpha(NyangrakColors.WallRunCyan, 0.55f));
            }

            _wallRunSpeedLineTimer -= dt;
            if (_wallRunSpeedLineTimer <= 0f)
            {
                _wallRunSpeedLineTimer = 0.30f;
                VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 1.0f, _wallRunDir, NyangrakColors.WallRunCyan, 4);
            }
        }

        /// <summary>
        /// Probes ahead along the current run direction for a perpendicular/angled runnable wall.
        /// Returns a tangent on the new wall that turns AWAY from the old wall (into the open alley).
        /// </summary>
        private bool TryDetectInnerCorner(out RaycastHit cornerHit, out Vector3 newForward)
        {
            cornerHit = default;
            newForward = Vector3.zero;

            Vector3 origin = transform.position + Vector3.up * wallProbeHeight;
            bool found = Physics.Raycast(origin, _wallRunDir, out cornerHit, 1.05f, ~0, QueryTriggerInteraction.Ignore)
                && IsRunnableWall(cornerHit)
                && Vector3.Dot(cornerHit.normal, WallNormal) < 0.65f;

            if (!found)
            {
                Vector3 diagonal = (_wallRunDir - WallNormal * 0.35f).normalized;
                found = Physics.Raycast(origin, diagonal, out cornerHit, 1.05f, ~0, QueryTriggerInteraction.Ignore)
                    && IsRunnableWall(cornerHit)
                    && Vector3.Dot(cornerHit.normal, WallNormal) < 0.65f;
            }

            if (!found) return false;

            newForward = Vector3.Cross(cornerHit.normal, Vector3.up).normalized;
            if (newForward.sqrMagnitude < 0.01f) return false;
            // Must turn away from the old wall, into the open alley.
            if (Vector3.Dot(newForward, WallNormal) < 0f) newForward = -newForward;
            // Never hand back a tangent that reverses the run: concave corners are left/right turns.
            if (Vector3.Dot(newForward, _wallRunDir) < -0.15f) return false;
            return true;
        }

        /// <summary>
        /// Probes just past the current wall edge for the face that wraps around an outer corner.
        /// Accepts only faces angled away from the old wall that point generally forward.
        /// </summary>
        private bool TryDetectOuterCorner(Vector3 rayOrigin, out RaycastHit cornerHit, out Vector3 newForward)
        {
            cornerHit = default;
            newForward = Vector3.zero;

            Vector3 probe1Origin = rayOrigin + _wallRunDir * 0.42f - WallNormal * 0.72f;
            Vector3 probe2Origin = rayOrigin + _wallRunDir * 0.48f - WallNormal * 1.25f;
            Vector3 diagonalDir = (-WallNormal * 0.75f - _wallRunDir * 0.66f).normalized;
            Vector3 diagOrigin = rayOrigin + _wallRunDir * 0.30f;

            bool found = ProbeOuterFace(probe1Origin, -_wallRunDir, 1.35f, ref cornerHit)
                || ProbeOuterFace(probe2Origin, -_wallRunDir, 1.55f, ref cornerHit)
                || ProbeOuterFace(diagOrigin, diagonalDir, 1.45f, ref cornerHit);
            if (!found) return false;

            newForward = Vector3.Cross(cornerHit.normal, Vector3.up).normalized;
            if (newForward.sqrMagnitude < 0.01f) return false;
            // Orient toward the old wall side so the cat wraps cleanly around the edge.
            if (Vector3.Dot(newForward, -WallNormal) < 0f) newForward = -newForward;
            if (Vector3.Dot(newForward, _wallRunDir) < -0.15f) return false;
            return true;
        }

        /// <summary>
        /// Fires one wrap probe, skipping degenerate hits that start inside geometry.
        /// True when a runnable hit was stored in <paramref name="hit"/>.
        /// </summary>
        private bool ProbeOuterFace(Vector3 origin, Vector3 dir, float distance, ref RaycastHit hit)
        {
            // Never fire from inside a wall: the origin offset can land in the adjacent brick.
            if (!IsProbeOriginClear(origin)) return false;
            if (!Physics.Raycast(origin, dir, out RaycastHit probeHit, distance, ~0, QueryTriggerInteraction.Ignore))
                return false;
            if (probeHit.distance < 0.02f) return false;
            if (!IsRunnableWall(probeHit)) return false;
            if (Vector3.Dot(probeHit.normal, WallNormal) >= 0.65f) return false;
            if (Vector3.Dot(probeHit.normal, _wallRunDir) <= 0.25f) return false;
            hit = probeHit;
            return true;
        }

        /// <summary>
        /// True when no foreign geometry occupies the probe origin. The player's own colliders are
        /// ignored: the diagonal probe origin sits inside the CharacterController capsule.
        /// </summary>
        private bool IsProbeOriginClear(Vector3 origin)
        {
            int count = Physics.OverlapSphereNonAlloc(origin, 0.08f, _probeBuffer, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider other = _probeBuffer[i];
                if (other == null) continue;
                if (other.transform.IsChildOf(transform)) continue;
                return false;
            }
            return true;
        }

        /// <summary>
        /// Chains a wall run around a 90° corner without snapping: adopts the new wall normal for the
        /// hold, blends heading/rotation over ~0.14s, re-derives the lean side, and rewards momentum.
        /// </summary>
        private void TransitionWallRunCorner(RaycastHit newHit, Vector3 newForward, bool isOuterCorner)
        {
            if (newForward.sqrMagnitude < 0.01f) return;

            _wallTargetNormal = newHit.normal;
            _wallTargetDir = newForward.normalized;
            _cornerBlendTimer = CornerBlendDuration;
            _cornerTransitionCooldown = 0.22f;
            _cornerCameraAssistTimer = 0.42f;
            _cornerBlendOuter = isOuterCorner;
            _wallLostGrace = 0f;

            // Re-derive the lean side from the new heading/normal so the cat never leans the wrong way.
            Vector3 runRight = Vector3.Cross(Vector3.up, _wallTargetDir);
            int newSide = Vector3.Dot(runRight, -newHit.normal) >= 0f ? 1 : -1;
            if (newSide != WallRunSide)
            {
                WallRunSide = newSide;
                Animator?.SetLoopAction(newSide < 0 ? CatAnimationAction.WallRunLeft : CatAnimationAction.WallRunRight);
                GameManager.Instance?.cameraController?.SetWallRunRoll(newSide * wallRunCameraRoll);
            }

            // Parkour momentum reward: chained corners extend the run, rate-limited so it can't be abused.
            bool rewarded = _cornerBonusCooldown <= 0f;
            if (rewarded)
            {
                _cornerBonusCooldown = 0.55f;
                _wallRunTimer = Mathf.Min(maxWallRunDuration, _wallRunTimer + 0.55f);
            }

            _velocity.y = Mathf.Max(_velocity.y, 0.85f);

            SoundManager.Instance?.PlayWallRunStep();
            VFXHelper.SpawnWallRunSpark(newHit.point, newHit.normal);
            VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 1.0f, newForward, NyangrakColors.WallRunCyan, 6);
            VFXHelper.SpawnAfterimage(transform.position, transform.rotation, WithAlpha(NyangrakColors.WallRunCyan, 0.65f));
            GameManager.Instance?.cameraController?.PulseFov(3.5f, 0.18f);

            if (rewarded && _wallRunTextCooldown <= 0f)
            {
                _wallRunTextCooldown = 0.7f;
                VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "코너링!", NyangrakColors.WallRunCyan, 1.05f);
            }
        }

        private void ExecuteWallJump()
        {
            _jumpBufferTimer = 0f;

            _lastWallNormal = WallNormal;
            _sameWallBlockTimer = 0.34f;
            _wallRunAttachCooldown = 0.10f;

            Vector3 launch = WallNormal * wallJumpAwaySpeed + _wallRunDir * wallJumpForwardSpeed;
            Vector3 contactPos = transform.position + Vector3.up * 0.9f - WallNormal * (wallCheckDistance * 0.55f);

            StopWallRun(true);

            _velocity.y = wallJumpUpForce;
            _horizontalVelocity = new Vector3(launch.x, 0f, launch.z);
            LaunchForwardImpulse(launch * 0.55f, 0.20f);
            FaceDirectionImmediate(launch);
            CurrentState = PlayerState.Jump;
            _coyoteTimer = 0f;
            _airJumpsRemaining = Mathf.Max(0, maxAirJumps);
            _doubleJumpCooldown = 0.12f;

            Animator?.PlayAction(CatAnimationAction.WallJump, 0.42f);
            SoundManager.Instance?.PlayWallJump();

            VFXHelper.SpawnWallJumpBurst(contactPos, _lastWallNormal, NyangrakColors.WallRunCyan);
            VFXHelper.SpawnAfterimage(transform.position, transform.rotation, WithAlpha(NyangrakColors.WallRunCyan, 0.72f));

            GameManager.Instance?.cameraController?.PulseFov(7f, 0.24f);
            GameManager.Instance?.cameraController?.Shake(0.10f, 0.08f);

            OnWallJump?.Invoke();
        }

        /// <summary>Cleanly exits wall-run state and neutralizes wall-run camera/FOV offsets.</summary>
        public void StopWallRun(bool clearLoopAnim = true)
        {
            IsWallRunning = false;
            WallRunSide = 0;
            WallRunStaminaRatio = 0f;

            // Corner chaining state must not leak into the next run.
            _cornerBlendTimer = 0f;
            _cornerTransitionCooldown = 0f;
            _cornerBonusCooldown = 0f;
            _cornerCameraAssistTimer = 0f;
            _cornerBlendOuter = false;
            _wallTargetNormal = WallNormal;
            _wallTargetDir = _wallRunDir;

            GameManager.Instance?.cameraController?.SetWallRunRoll(0f);
            GameManager.Instance?.cameraController?.SetSpeedFov(0f);

            if (clearLoopAnim) Animator?.ClearLoopAction();

            if (CurrentState == PlayerState.WallRun)
            {
                CurrentState = (_cc != null && _cc.isGrounded) ? PlayerState.Idle : PlayerState.Jump;
            }
        }

        private void StartDodge(Vector3? overrideDir = null)
        {
            _dodgeBufferTimer = 0f;
            if (IsWallRunning) StopWallRun();

            CurrentStamina = Mathf.Max(0f, CurrentStamina - dodgeStaminaCost);
            _staminaDelayTimer = staminaRegenDelay;

            if (overrideDir.HasValue && overrideDir.Value.sqrMagnitude > 0.01f)
            {
                _dodgeDir = overrideDir.Value.normalized;
            }
            else
            {
                Vector2 input = ReadMoveInput();
                _dodgeDir = GetCameraRelativeDirection(input);
                if (_dodgeDir.sqrMagnitude < 0.01f) _dodgeDir = transform.forward;
            }

            _horizontalVelocity = Vector3.zero;
            transform.rotation = Quaternion.LookRotation(_dodgeDir);
            _dodgeTimer = dodgeDuration;
            _invulnTimer = Mathf.Max(_invulnTimer, dodgeInvulnDuration);
            CurrentState = PlayerState.Dodge;

            _perfectDodgeWindow = 0.24f;
            _perfectDodgeTriggered = false;

            Animator?.PlayAction(CatAnimationAction.Dodge, dodgeDuration);
            SoundManager.Instance?.PlayDodge();
            VFXHelper.SpawnDustPuff(transform.position + Vector3.up * 0.2f);
            VFXHelper.SpawnAfterimage(transform.position, transform.rotation, WithAlpha(NyangrakColors.WallRunCyan, 0.7f));
            VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.9f, _dodgeDir, NyangrakColors.WallRunCyan);
            GameManager.Instance?.cameraController?.PulseFov(8f, 0.26f);
        }

        /// <summary>Stamina restore used by the perfect-dodge reward and pickups. Clamped to 0..maxStamina.</summary>
        public void RestoreStamina(float amount)
        {
            if (amount <= 0f) return;
            CurrentStamina = Mathf.Clamp(CurrentStamina + amount, 0f, maxStamina);
        }

        /// <summary>Snaps facing to a horizontal direction immediately (soft lock-on).</summary>
        public void FaceDirectionImmediate(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.LookRotation(dir.normalized);
        }

        /// <summary>Cancels the current attack action lock and rolls straight into a dodge.</summary>
        public void CancelActionForDodge()
        {
            _actionLockTimer = 0f;
            _allowSlowMoveDuringLock = false;
            _parryTimer = 0f;
            OnActionInterrupted?.Invoke();
            StartDodge();
        }

        /// <summary>태극 반격 판정 창을 연다. 이미 열려 있으면 더 긴 쪽을 유지한다.</summary>
        public void StartParryWindow(float duration)
        {
            _parryTimer = Mathf.Max(_parryTimer, duration);
        }

        /// <summary>태극 반격 판정 창을 즉시 닫는다.</summary>
        public void ClearParryWindow()
        {
            _parryTimer = 0f;
        }

        /// <summary>수직 속도를 직접 설정한다 (학권 도약 / 천강 급강하).</summary>
        public void SetVerticalVelocity(float vy)
        {
            _velocity.y = vy;
        }

        /// <summary>액션 잠금을 즉시 해제한다 (패링 성공 → 반격장 전환).</summary>
        public void ClearActionLock()
        {
            _actionLockTimer = 0f;
            _allowSlowMoveDuringLock = false;
        }

        private void ApplyGravityOnly()
        {
            if (_cc.isGrounded && _velocity.y < 0f) _velocity.y = -2f;
            _velocity.y += gravity * Time.deltaTime;
            _cc.Move(Vector3.up * (_velocity.y * Time.deltaTime));

            if (_cc.isGrounded)
            {
                _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, Vector3.zero, groundDeceleration * Time.deltaTime);
            }
        }

        public void FaceCameraForward()
        {
            if (Camera.main == null) return;
            Vector3 fwd = Camera.main.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(fwd.normalized);
            }
        }

        public void ApplyActionLock(PlayerState state, float duration, bool allowSlowMove = false)
        {
            if (!IsAlive) return;
            if (IsWallRunning) StopWallRun();
            CurrentState = state;
            _actionLockTimer = Mathf.Max(_actionLockTimer, duration);
            _allowSlowMoveDuringLock = allowSlowMove;
        }

        public void LaunchForwardImpulse(Vector3 velocity, float duration)
        {
            _externalImpulse = velocity;
            _externalImpulseTimer = duration;
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            CurrentHP = Mathf.Min(maxHP, CurrentHP + amount);
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 knockbackForce = default, float stunDuration = 0f, bool isStagger = false)
        {
            if (!IsAlive) return;
            // 승리/게임오버 연출이 이미 잠긴 뒤에는 추가 피해가 결과를 뒤집지 못하게 한다.
            if (GameManager.Instance != null && GameManager.Instance.IsOutcomeLocked) return;

            // ---- 태극 반격 (Parry) ----
            // 무적 판정보다 먼저 검사해야 반격 창 동안 들어온 공격이 회피로 새지 않는다.
            if (_parryTimer > 0f)
            {
                _parryTimer = 0f;
                _invulnTimer = Mathf.Max(_invulnTimer, parryInvulnDuration);
                RestoreStamina(parryStaminaRestore);
                SoundManager.Instance?.PlayKungFuParry();
                VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, NyangrakColors.TaichiTeal, 4.4f);
                VFXHelper.SpawnHitRing(transform.position + Vector3.up * 1.15f, new Color(1f, 0.92f, 0.38f), 2.8f);
                VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.4f, "태극 반격!!", NyangrakColors.TaichiTeal, 1.55f);
                GameManager.Instance?.cameraController?.PulseFov(-8f, 0.30f);
                GameManager.Instance?.cameraController?.Shake(0.22f, 0.24f);
                StartCoroutine(PerfectDodgeBulletTimeRoutine());
                OnParrySuccess?.Invoke();
                return;
            }

            if (IsInvulnerable)
            {
                if (_perfectDodgeWindow > 0f && !_perfectDodgeTriggered)
                {
                    // ---- 저스트 회피!! (Perfect Dodge) ----
                    _perfectDodgeTriggered = true;
                    RestoreStamina(perfectDodgeStaminaRestore);
                    SoundManager.Instance?.PlayPerfectDodge();
                    VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(1f, 0.88f, 0.2f), 3.6f);
                    VFXHelper.SpawnHitRing(transform.position + Vector3.up * 1.1f, new Color(1f, 0.92f, 0.35f), 2.2f);
                    VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.3f, "저스트 회피!!", new Color(1f, 0.92f, 0.25f), 1.45f);
                    GameManager.Instance?.cameraController?.PulseFov(-7f, 0.28f);
                    GameManager.Instance?.cameraController?.Shake(0.14f, 0.14f);
                    StartCoroutine(PerfectDodgeBulletTimeRoutine());
                    OnPerfectDodge?.Invoke();
                }
                else
                {
                    VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2f, "회피!", NyangrakColors.WallRunCyan);
                }
                return;
            }

            CurrentHP = Mathf.Max(0f, CurrentHP - amount);
            _invulnTimer = hitInvulnDuration;

            if (IsWallRunning) StopWallRun();

            Animator?.FlashHit();
            SoundManager.Instance?.PlayHit();
            VFXHelper.SpawnHitSpark(hitPoint == default ? transform.position + Vector3.up : hitPoint, NyangrakColors.HitRed, 10);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.1f, $"-{(int)amount}", NyangrakColors.HitRed);
            GameManager.Instance?.cameraController?.Shake(0.22f, 0.2f);

            OnPlayerDamaged?.Invoke();

            if (knockbackForce.sqrMagnitude > 0.01f)
            {
                knockbackForce.y = 0f;
                LaunchForwardImpulse(knockbackForce, 0.22f);
            }

            if (CurrentHP <= 0f)
            {
                CurrentHP = 0f;
                _dodgeTimer = 0f;
                _actionLockTimer = 0f;
                _allowSlowMoveDuringLock = false;
                _parryTimer = 0f;
                _externalImpulseTimer = 0f;
                _externalImpulse = Vector3.zero;
                _horizontalVelocity = Vector3.zero;
                if (IsWallRunning) StopWallRun();
                CurrentState = PlayerState.Dead;
                OnActionInterrupted?.Invoke();
                Animator?.SetLoopAction(CatAnimationAction.Dead);
                GameManager.Instance?.NotifyPlayerDead();
            }
            else if (stunDuration > 0f || isStagger)
            {
                float lockDur = Mathf.Max(0.22f, stunDuration);
                ApplyActionLock(PlayerState.Hit, lockDur, false);
                Animator?.PlayAction(CatAnimationAction.Hit, lockDur);
                OnActionInterrupted?.Invoke();
            }
        }

        /// <summary>Brief bullet-time on a perfect dodge. Guarded so it never stacks.</summary>
        private IEnumerator PerfectDodgeBulletTimeRoutine()
        {
            if (_bulletTimeActive) yield break;
            _bulletTimeActive = true;

            if (GameManager.Instance != null) GameManager.Instance.RequestTimeScale(NyangrakTimeScaleKeys.BulletTime, 0.25f);
            else Time.timeScale = 0.25f;

            yield return new WaitForSecondsRealtime(0.26f);

            if (GameManager.Instance != null) GameManager.Instance.ReleaseTimeScale(NyangrakTimeScaleKeys.BulletTime);
            else Time.timeScale = 1f;
            _bulletTimeActive = false;
        }

        /// <summary>
        /// 비활성화/파괴 시 슬로우모션이 남아 게임이 멈춘 채로 남지 않도록 배율 요청을 회수한다.
        /// </summary>
        private void OnDisable()
        {
            if (!_bulletTimeActive) return;
            _bulletTimeActive = false;
            if (GameManager.Instance != null) GameManager.Instance.ReleaseTimeScale(NyangrakTimeScaleKeys.BulletTime);
            else Time.timeScale = 1f;
        }
    }
}
