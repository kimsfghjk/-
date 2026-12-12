using UnityEngine;

namespace Nyangrak
{
    public class ThirdPersonCamera : MonoBehaviour
    {
        [Header("Target")]
        public Transform target;
        public Vector3 targetOffset = new Vector3(0f, 1.32f, 0f);

        [Header("Orbit Settings")]
        public float distance = 4.9f;
        public float minPitch = -15f;
        public float maxPitch = 58f;
        public float mouseSensitivity = 0.16f;
        public float followSmooth = 14f;
        public float verticalFollowSmooth = 9f;
        public float collisionRadius = 0.3f;
        [Tooltip("카메라와 벽 사이에 유지하는 최소 여유 거리.")]
        [SerializeField] private float collisionWallPadding = 0.15f;
        public LayerMask collisionMask = ~0;
        [Tooltip("게임 시작 시의 기본 피치 각(도).")]
        [SerializeField] private float initialPitch = 18f;

        [Header("Feel")]
        public float wallRunRollSmooth = 10f;
        public float speedFovSmooth = 8f;

        [Header("Hit Impact Feel")]
        [Tooltip("타격 셰이크 노이즈 주파수. 클수록 날카롭고 잘게 떨린다. (Hit shake noise frequency)")]
        [SerializeField] private float shakeFrequency = 34f;
        [Tooltip("타격 롤 임펄스가 0으로 복귀하는 속도. (Hit roll impulse return speed)")]
        [SerializeField] private float hitRollSmooth = 18f;
        [Tooltip("타격 롤 임펄스의 최대 각도(도). (Max hit roll impulse in degrees)")]
        [SerializeField] private float maxHitRollDegrees = 4.5f;
        [Tooltip("FOV 펀치가 목표로 꽂히는 공격 속도. (FOV punch attack speed)")]
        [SerializeField] private float fovAttackSpeed = 34f;
        [Tooltip("FOV 펀치가 원래 시야로 복귀하는 속도. (FOV punch return speed)")]
        [SerializeField] private float fovReturnSpeed = 11f;
        [Tooltip("카메라 킥 오프셋이 복귀하는 속도. (Camera kick return speed)")]
        [SerializeField] private float kickReturnSpeed = 18f;
        [Tooltip("카메라 킥 오프셋의 최대 크기(미터). (Max camera kick offset magnitude)")]
        [SerializeField] private float maxKickOffset = 0.75f;

        private float _yaw;
        private float _pitch;

        private float _shakeTimer;
        private float _shakeDuration;
        private float _shakeMagnitude;
        private float _shakeSeed;

        private Camera _cam;
        private float _baseFov = 58f;
        private float _fovOffset;
        private float _fovTarget;
        private float _fovTimer;
        private Vector3 _kickOffset;

        private float _targetRoll;
        private float _currentRoll;
        private float _targetSpeedFov;
        private float _speedFovOffset;

        // 타격 롤 임펄스: 벽달리기 더치롤(_currentRoll)과 독립 스택으로 쌓여 서로 간섭 없이 합성된다.
        private float _hitRollImpulse;

        private float _smoothedPivotY;
        private bool _pivotInitialized;

        // Position smoothing is kept separate from shake/kick offsets so those effects never
        // get baked into the follow target (which caused jitter and permanent drift).
        private Vector3 _smoothedPosition;
        private bool _posInitialized;

        // Cached layer/mask + non-alloc hit buffer for the collision sphere cast.
        private int _ignoreRaycastMask;
        private readonly RaycastHit[] _castHits = new RaycastHit[16];

        // Corner yaw assist: remembers the last real mouse movement so automated steering
        // can defer to the player instantly.
        private float _lastMouseMoveTime = -1000f;
        private const float MouseOverrideGrace = 0.18f;

        public float Yaw => _yaw;
        /// <summary>Seconds since the player last moved the mouse meaningfully.</summary>
        public float TimeSinceMouseMove => Time.unscaledTime - _lastMouseMoveTime;

        private void Awake()
        {
            _pitch = initialPitch;
            _ignoreRaycastMask = LayerMask.GetMask(NyangrakCollisionFilter.IgnoreRaycastLayerName);
        }

        private void Start()
        {
            _cam = GetComponent<Camera>();
            if (_cam != null) _baseFov = _cam.fieldOfView;
            if (_ignoreRaycastMask == 0) _ignoreRaycastMask = LayerMask.GetMask(NyangrakCollisionFilter.IgnoreRaycastLayerName);

            if (target != null)
            {
                _yaw = target.eulerAngles.y;
            }
            else
            {
                var player = FindAnyObjectByType<PlayerController>();
                if (player != null)
                {
                    target = player.transform;
                    _yaw = target.eulerAngles.y;
                }
            }

            if (target != null)
            {
                _smoothedPivotY = target.position.y + targetOffset.y;
                _pivotInitialized = true;
            }
        }

        /// <summary>
        /// Punchy camera shake: smooth high-frequency Perlin noise with a quadratic decay over
        /// the remaining duration, so hits land hard and then read cleanly as they settle.
        /// </summary>
        public void Shake(float duration, float magnitude)
        {
            if (duration <= 0f || magnitude <= 0f) return;
            _shakeTimer = Mathf.Max(_shakeTimer, duration);
            _shakeDuration = Mathf.Max(_shakeDuration, _shakeTimer);
            _shakeMagnitude = Mathf.Max(_shakeMagnitude, magnitude);
            _shakeSeed = Random.value * 100f;
        }

        public void SetYaw(float yaw)
        {
            _yaw = yaw;
        }

        /// <summary>Punches the field of view; it eases back to the base value on its own.</summary>
        public void PulseFov(float deltaFov, float duration = 0.22f)
        {
            _fovTarget = Mathf.Clamp(deltaFov, -12f, 16f);
            _fovTimer = Mathf.Max(_fovTimer, duration);
        }

        /// <summary>Adds a clamped positional camera kick (world space), used by heavy hits.</summary>
        public void AddKick(Vector3 worldOffset)
        {
            _kickOffset = Vector3.ClampMagnitude(_kickOffset + worldOffset, maxKickOffset);
        }

        /// <summary>
        /// 타격 전용 롤 임펄스를 더하고 ±maxHitRollDegrees로 클램프한다.
        /// 벽달리기 더치롤과 별도 스택이라 두 효과가 자연스럽게 합성된다.
        /// </summary>
        public void AddHitRoll(float rollDegrees)
        {
            _hitRollImpulse = Mathf.Clamp(_hitRollImpulse + rollDegrees, -maxHitRollDegrees, maxHitRollDegrees);
        }

        /// <summary>
        /// 타격감 원스톱 카메라 펀치: 킥 + FOV 펀치 + 히트 롤 + 셰이크를 한 번에 건다.
        /// 0에 가까운 성분은 건너뛰어 기존 연출을 해치지 않는다.
        /// </summary>
        public void AddHitPunch(Vector3 worldKick, float fovDelta = 0f, float fovDuration = 0.14f,
            float rollDegrees = 0f, float shakeDuration = 0f, float shakeMagnitude = 0f)
        {
            if (worldKick.sqrMagnitude > 0.000001f) AddKick(worldKick);
            if (Mathf.Abs(fovDelta) > 0.01f) PulseFov(fovDelta, Mathf.Max(0.01f, fovDuration));
            if (Mathf.Abs(rollDegrees) > 0.01f) AddHitRoll(rollDegrees);
            if (shakeDuration > 0f && shakeMagnitude > 0f) Shake(shakeDuration, shakeMagnitude);
        }

        /// <summary>Sustained Dutch-angle roll (degrees) used while wall-running. Clamped to ±18°.</summary>
        public void SetWallRunRoll(float targetRollDegrees)
        {
            _targetRoll = Mathf.Clamp(targetRollDegrees, -18f, 18f);
        }

        /// <summary>Sustained extra FOV (degrees) that rides on top of the punch offset. Clamped -6..14.</summary>
        public void SetSpeedFov(float targetDelta)
        {
            _targetSpeedFov = Mathf.Clamp(targetDelta, -6f, 14f);
        }

        /// <summary>
        /// Gently sweeps the camera yaw toward a world-space direction (XZ projected). Used while
        /// wall-running so rounding an L-alley corner automatically frames the next corridor.
        /// The player always wins: if the mouse moved within the last 0.18s the assist only
        /// blends at 25% strength, and it never touches pitch.
        /// </summary>
        public void AssistYawTowards(Vector3 worldForward, float turnSpeed = 5.5f)
        {
            Vector3 flat = worldForward;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.001f) return;

            float targetYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            float blend = 1f - Mathf.Exp(-Mathf.Max(0f, turnSpeed) * Time.unscaledDeltaTime);

            // Recent mouse movement means the player is steering: cut the assist down gently
            // instead of fighting their input.
            if (Time.unscaledTime - _lastMouseMoveTime < MouseOverrideGrace) blend *= 0.25f;

            _yaw = Mathf.LerpAngle(_yaw, targetYaw, blend);
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;

            _currentRoll = Mathf.Lerp(_currentRoll, _targetRoll, 1f - Mathf.Exp(-wallRunRollSmooth * dt));
            _speedFovOffset = Mathf.Lerp(_speedFovOffset, _targetSpeedFov, 1f - Mathf.Exp(-speedFovSmooth * dt));

            // 타격 롤 임펄스는 지수 감쇠로 0으로 되돌린다. 미세 잔량은 즉시 스냅해 떨림을 막는다.
            _hitRollImpulse = Mathf.Lerp(_hitRollImpulse, 0f, 1f - Mathf.Exp(-hitRollSmooth * dt));
            if (Mathf.Abs(_hitRollImpulse) < 0.01f) _hitRollImpulse = 0f;

            UpdateFovAndKick();

            if (target == null) return;

            bool canRotate = GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing;

            // 마우스/게임패드 델타는 커서가 잠긴 상태에서만 읽는다. UI 커서가 풀린 동안 카메라가
            // 제멋대로 돌지 않도록, 그리고 중복 회전 입력이 쌓이지 않도록 가드한다.
            if (canRotate && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 delta = NyangrakInput.Look;
                float effectiveSens = mouseSensitivity * GameSettings.MouseSensitivityScale;
                _yaw += delta.x * effectiveSens;
                _pitch = Mathf.Clamp(_pitch - delta.y * effectiveSens, minPitch, maxPitch);

                // Any real mouse movement cancels the corner yaw assist for a short grace window.
                if (delta.sqrMagnitude > 2.5f) _lastMouseMoveTime = Time.unscaledTime;
            }
            else if (GameManager.Instance != null &&
                     (GameManager.Instance.CurrentState == GameState.Title ||
                      (GameManager.Instance.CurrentState == GameState.Paused &&
                       GameManager.Instance.StateBeforePause == GameState.Title)))
            {
                _yaw += 12f * dt;
                _pitch = 16f;
            }

            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = target.position + targetOffset;

            // Vertical follow is softened a touch so jumps and wall-runs glide instead of snapping;
            // horizontal tracking stays instant and crisp.
            if (!_pivotInitialized)
            {
                _smoothedPivotY = pivot.y;
                _pivotInitialized = true;
            }
            else
            {
                _smoothedPivotY = Mathf.Lerp(_smoothedPivotY, pivot.y, 1f - Mathf.Exp(-verticalFollowSmooth * dt));
            }
            pivot.y = _smoothedPivotY;

            Vector3 desiredOffset = rot * new Vector3(0f, 0f, -distance);
            Vector3 desiredPos = pivot + desiredOffset;

            Vector3 dir = desiredOffset.normalized;
            float targetDist = distance;

            // IgnoreRaycast 레이어는 캐시한 마스크로 한 번에 제외한다.
            int mask = collisionMask & ~_ignoreRaycastMask;
            int hitCount = Physics.SphereCastNonAlloc(pivot, collisionRadius, dir, _castHits, distance, mask, QueryTriggerInteraction.Ignore);

            float closestDist = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _castHits[i];
                if (hit.collider == null) continue;
                if (hit.distance <= 0f) continue; // pivot이 콜라이더 내부에서 시작한 경우
                if (hit.transform.IsChildOf(target)) continue;
                if (IsCharacterCollider(hit.collider)) continue;
                if (hit.distance < closestDist) closestDist = hit.distance;
            }

            if (closestDist < float.MaxValue)
            {
                targetDist = Mathf.Clamp(closestDist - collisionWallPadding, 1.2f, distance);
            }

            desiredPos = pivot + dir * targetDist;
            if (!_posInitialized)
            {
                _smoothedPosition = desiredPos;
                _posInitialized = true;
            }
            else
            {
                _smoothedPosition = Vector3.Lerp(_smoothedPosition, desiredPos, 1f - Mathf.Exp(-followSmooth * dt));
            }

            Vector3 shakeOffset = Vector3.zero;
            if (_shakeTimer > 0f)
            {
                _shakeTimer = Mathf.Max(0f, _shakeTimer - dt);

                float remaining = _shakeDuration > 0.0001f ? Mathf.Clamp01(_shakeTimer / _shakeDuration) : 0f;
                float amplitude = _shakeMagnitude * remaining * remaining; // quadratic decay: punch first, settle fast

                float noiseT = Time.unscaledTime * shakeFrequency;
                float nx = Mathf.PerlinNoise(_shakeSeed, noiseT) * 2f - 1f;
                float ny = Mathf.PerlinNoise(_shakeSeed + 17.3f, noiseT) * 2f - 1f;
                float nz = Mathf.PerlinNoise(_shakeSeed + 41.7f, noiseT) * 2f - 1f;
                shakeOffset = new Vector3(nx, ny, nz) * amplitude;

                if (_shakeTimer <= 0f)
                {
                    _shakeMagnitude = 0f;
                    _shakeDuration = 0f;
                }
            }

            transform.position = _smoothedPosition + shakeOffset + _kickOffset;
            transform.LookAt(pivot + Vector3.up * 0.15f);

            // Dutch angle after LookAt so the roll is applied around the camera's own view axis.
            // 벽달리기 롤과 타격 롤 임펄스를 합쳐 한 번에 적용한다.
            float totalRoll = _currentRoll + _hitRollImpulse;
            if (Mathf.Abs(totalRoll) > 0.01f)
            {
                transform.rotation *= Quaternion.Euler(0f, 0f, totalRoll);
            }
        }

        /// <summary>
        /// 캐릭터(플레이어/아군/상점 NPC/아이템) 콜라이더는 카메라 충돌 대상에서 제외한다.
        /// 이런 콜라이더에 카메라가 밀리면 시야가 갑자기 당겨지거나 떨린다.
        /// 판정은 공용 필터(NyangrakCollisionFilter)로 일원화한다.
        /// </summary>
        private static bool IsCharacterCollider(Collider col)
        {
            return NyangrakCollisionFilter.IsDynamicActorCollider(col);
        }

        /// <summary>Applies and decays the FOV punch, the sustained speed FOV and the positional kick.</summary>
        private void UpdateFovAndKick()
        {
            float dt = Time.unscaledDeltaTime;

            if (_fovTimer > 0f)
            {
                _fovTimer -= dt;
                // Fast attack: snap most of the way to the target in the first frames.
                _fovOffset = Mathf.Lerp(_fovOffset, _fovTarget, 1f - Mathf.Exp(-fovAttackSpeed * dt));
            }
            else
            {
                // Smooth spring back to the neutral FOV.
                _fovOffset = Mathf.Lerp(_fovOffset, 0f, 1f - Mathf.Exp(-fovReturnSpeed * dt));
                if (Mathf.Abs(_fovOffset) < 0.01f) _fovOffset = 0f;
            }

            if (_cam != null)
            {
                _cam.fieldOfView = _baseFov + _fovOffset + _speedFovOffset;
            }

            _kickOffset = Vector3.Lerp(_kickOffset, Vector3.zero, 1f - Mathf.Exp(-kickReturnSpeed * dt));
            if (_kickOffset.sqrMagnitude < 0.000001f) _kickOffset = Vector3.zero;
        }
    }
}
