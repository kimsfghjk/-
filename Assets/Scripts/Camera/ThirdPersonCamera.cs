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

        public float Yaw => _yaw;

        private void Start()
        {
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

        private void LateUpdate()
        {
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

            transform.position = Vector3.Lerp(transform.position, desiredPos, 1f - Mathf.Exp(-followSmooth * Time.unscaledDeltaTime)) + shakeOffset;
            transform.LookAt(pivot + Vector3.up * 0.15f);
        }
    }
}
