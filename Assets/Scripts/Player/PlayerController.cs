using UnityEngine;
using UnityEngine.InputSystem;

namespace Nyangrak
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour, IDamageable
    {
        [Header("Stats")]
        [SerializeField] private float maxHP = 100f;
        [SerializeField] private float maxStamina = 100f;
        [SerializeField] private float moveSpeed = 6f;
        [SerializeField] private float jumpForce = 7.2f;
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

        public float MaxHP => maxHP;
        public float CurrentHP { get; private set; }
        public float MaxStamina => maxStamina;
        public float CurrentStamina { get; private set; }
        public PlayerState CurrentState { get; private set; } = PlayerState.Idle;
        public bool IsAlive => CurrentHP > 0f && CurrentState != PlayerState.Dead;
        public bool IsInvulnerable => _invulnTimer > 0f;
        public Transform Transform => transform;
        public CatProceduralAnimator Animator { get; private set; }

        private CharacterController _cc;
        private Vector3 _velocity;
        private Vector3 _externalImpulse;
        private float _externalImpulseTimer;

        private float _actionLockTimer;
        private bool _allowSlowMoveDuringLock;
        private float _dodgeTimer;
        private Vector3 _dodgeDir;
        private float _invulnTimer;
        private float _staminaDelayTimer;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            Animator = GetComponent<CatProceduralAnimator>();
            CurrentHP = maxHP;
            CurrentStamina = maxStamina;
        }

        private void Update()
        {
            if (!IsAlive)
            {
                ApplyGravityOnly();
                return;
            }

            if (_invulnTimer > 0f) _invulnTimer -= Time.deltaTime;
            if (_staminaDelayTimer > 0f) _staminaDelayTimer -= Time.deltaTime;
            else if (CurrentStamina < maxStamina)
            {
                CurrentStamina = Mathf.Min(maxStamina, CurrentStamina + staminaRegenRate * Time.deltaTime);
            }

            bool canControl = GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing;
            if (!canControl)
            {
                Animator?.SetMoveSpeed(0f);
                ApplyGravityOnly();
                return;
            }

            // Key 1: Use Tuna Can
            if (Keyboard.current != null && Keyboard.current.digit1Key.wasPressedThisFrame)
            {
                GameManager.Instance?.TryUseTunaCan();
            }

            // External impulse (Belly Slam lunge or knockback)
            if (_externalImpulseTimer > 0f)
            {
                _externalImpulseTimer -= Time.deltaTime;
                _cc.Move(_externalImpulse * Time.deltaTime);
                _externalImpulse = Vector3.Lerp(_externalImpulse, Vector3.zero, 4f * Time.deltaTime);
            }

            // Dodge active
            if (_dodgeTimer > 0f)
            {
                _dodgeTimer -= Time.deltaTime;
                Vector3 move = _dodgeDir * dodgeSpeed;
                _velocity.y += gravity * Time.deltaTime;
                move.y = _velocity.y;
                _cc.Move(move * Time.deltaTime);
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
                _actionLockTimer -= Time.deltaTime;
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

            // Try Dodge (Left Shift)
            if (Keyboard.current != null && Keyboard.current.leftShiftKey.wasPressedThisFrame && CurrentStamina >= dodgeStaminaCost)
            {
                StartDodge();
                return;
            }

            // Normal movement & Jump
            HandleMovement(1f, true);
        }

        private Vector2 ReadMoveInput()
        {
            if (Keyboard.current == null) return Vector2.zero;
            float x = 0f;
            float y = 0f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) x -= 1f;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) x += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) y -= 1f;
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) y += 1f;
            Vector2 v = new Vector2(x, y);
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
            Vector2 input = ReadMoveInput();
            Vector3 moveDir = GetCameraRelativeDirection(input);

            if (_cc.isGrounded && _velocity.y < 0f)
            {
                _velocity.y = -2f;
            }

            if (allowJump && _cc.isGrounded && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                _velocity.y = jumpForce;
                CurrentState = PlayerState.Jump;
                Animator?.PlayAction(CatAnimationAction.Jump, 0.35f);
                VFXHelper.SpawnDustPuff(transform.position);
            }

            _velocity.y += gravity * Time.deltaTime;

            if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSmoothSpeed * Time.deltaTime);
                if (allowJump && _cc.isGrounded)
                {
                    CurrentState = PlayerState.Move;
                }
            }
            else if (allowJump && _cc.isGrounded)
            {
                CurrentState = PlayerState.Idle;
            }

            Vector3 horizontal = moveDir * (moveSpeed * speedMultiplier);
            _cc.Move((horizontal + Vector3.up * _velocity.y) * Time.deltaTime);

            Animator?.SetMoveSpeed(moveDir.magnitude * speedMultiplier);
            Animator?.SetGrounded(_cc.isGrounded);
        }

        private void StartDodge()
        {
            CurrentStamina = Mathf.Max(0f, CurrentStamina - dodgeStaminaCost);
            _staminaDelayTimer = staminaRegenDelay;

            Vector2 input = ReadMoveInput();
            _dodgeDir = GetCameraRelativeDirection(input);
            if (_dodgeDir.sqrMagnitude < 0.01f) _dodgeDir = transform.forward;

            transform.rotation = Quaternion.LookRotation(_dodgeDir);
            _dodgeTimer = dodgeDuration;
            _invulnTimer = Mathf.Max(_invulnTimer, dodgeInvulnDuration);
            CurrentState = PlayerState.Dodge;

            Animator?.PlayAction(CatAnimationAction.Dodge, dodgeDuration);
            SoundManager.Instance?.PlayDodge();
            VFXHelper.SpawnDustPuff(transform.position + Vector3.up * 0.2f);
        }

        private void ApplyGravityOnly()
        {
            if (_cc.isGrounded && _velocity.y < 0f) _velocity.y = -2f;
            _velocity.y += gravity * Time.deltaTime;
            _cc.Move(Vector3.up * (_velocity.y * Time.deltaTime));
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
            if (IsInvulnerable)
            {
                VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2f, "회피!", new Color(0.4f, 0.9f, 1f));
                return;
            }

            CurrentHP = Mathf.Max(0f, CurrentHP - amount);
            _invulnTimer = 0.25f;

            Animator?.FlashHit();
            SoundManager.Instance?.PlayHit();
            VFXHelper.SpawnHitSpark(hitPoint == default ? transform.position + Vector3.up : hitPoint, new Color(1f, 0.3f, 0.2f), 10);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.1f, $"-{(int)amount}", new Color(1f, 0.35f, 0.25f));
            GameManager.Instance?.cameraController?.Shake(0.22f, 0.2f);

            if (knockbackForce.sqrMagnitude > 0.01f)
            {
                knockbackForce.y = 0f;
                LaunchForwardImpulse(knockbackForce, 0.22f);
            }

            if (CurrentHP <= 0f)
            {
                CurrentState = PlayerState.Dead;
                Animator?.SetLoopAction(CatAnimationAction.Dead);
                GameManager.Instance?.NotifyPlayerDead();
            }
            else if (stunDuration > 0f || isStagger)
            {
                float lockDur = Mathf.Max(0.22f, stunDuration);
                ApplyActionLock(PlayerState.Hit, lockDur, false);
                Animator?.PlayAction(CatAnimationAction.Hit, lockDur);
            }
        }
    }
}
