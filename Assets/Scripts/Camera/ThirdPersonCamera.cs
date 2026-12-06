using UnityEngine;
using UnityEngine.InputSystem;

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
        public float collisionRadius = 0.3f;
        public LayerMask collisionMask = ~0;

        private float _yaw;
        private float _pitch = 18f;
        private float _shakeTimer;
        private float _shakeMagnitude;

        private Camera _cam;
        private float _baseFov = 58f;
        private float _fovOffset;
        private float _fovTarget;
        private float _fovTimer;
        private Vector3 _kickOffset;

        public float Yaw => _yaw;

        private void Start()
        {
            _cam = GetComponent<Camera>();
            if (_cam != null) _baseFov = _cam.fieldOfView;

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
        }

        public void Shake(float duration, float magnitude)
        {
            _shakeTimer = Mathf.Max(_shakeTimer, duration);
            _shakeMagnitude = Mathf.Max(_shakeMagnitude, magnitude);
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
            _kickOffset = Vector3.ClampMagnitude(_kickOffset + worldOffset, 0.7f);
        }

        private void LateUpdate()
        {
            UpdateFovAndKick();

            if (target == null) return;

            bool canRotate = GameManager.Instance == null || GameManager.Instance.CurrentState == GameState.Playing;
            if (canRotate && Mouse.current != null)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                _yaw += delta.x * mouseSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * mouseSensitivity, minPitch, maxPitch);
            }
            else if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Title)
            {
                _yaw += 12f * Time.deltaTime;
                _pitch = 16f;
            }

            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = target.position + targetOffset;
            Vector3 desiredOffset = rot * new Vector3(0f, 0f, -distance);
            Vector3 desiredPos = pivot + desiredOffset;

            Vector3 dir = desiredOffset.normalized;
            float targetDist = distance;
            int mask = collisionMask & ~(1 << LayerMask.NameToLayer("Ignore Raycast"));
            if (Physics.SphereCast(pivot, collisionRadius, dir, out RaycastHit hit, distance, mask, QueryTriggerInteraction.Ignore))
            {
                if (!hit.transform.IsChildOf(target))
                {
                    targetDist = Mathf.Clamp(hit.distance - 0.15f, 1.2f, distance);
                }
            }

            desiredPos = pivot + dir * targetDist;

            Vector3 shakeOffset = Vector3.zero;
            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.unscaledDeltaTime;
                shakeOffset = Random.insideUnitSphere * _shakeMagnitude;
                if (_shakeTimer <= 0f) _shakeMagnitude = 0f;
            }

            transform.position = Vector3.Lerp(transform.position, desiredPos, 1f - Mathf.Exp(-followSmooth * Time.unscaledDeltaTime)) + shakeOffset + _kickOffset;
            transform.LookAt(pivot + Vector3.up * 0.15f);
        }

        /// <summary>Applies and decays the FOV punch and positional kick using unscaled time.</summary>
        private void UpdateFovAndKick()
        {
            float dt = Time.unscaledDeltaTime;

            if (_fovTimer > 0f)
            {
                _fovTimer -= dt;
                // Fast attack: snap most of the way to the target in the first frames.
                _fovOffset = Mathf.Lerp(_fovOffset, _fovTarget, 1f - Mathf.Exp(-26f * dt));
            }
            else
            {
                // Smooth spring back to the neutral FOV.
                _fovOffset = Mathf.Lerp(_fovOffset, 0f, 1f - Mathf.Exp(-9f * dt));
                if (Mathf.Abs(_fovOffset) < 0.01f) _fovOffset = 0f;
            }

            if (_cam != null)
            {
                _cam.fieldOfView = _baseFov + _fovOffset;
            }

            _kickOffset = Vector3.Lerp(_kickOffset, Vector3.zero, 1f - Mathf.Exp(-14f * dt));
            if (_kickOffset.sqrMagnitude < 0.000001f) _kickOffset = Vector3.zero;
        }
    }
}
