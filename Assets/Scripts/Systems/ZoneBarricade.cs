using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace Nyangrak
{
    /// <summary>
    /// 1구간 끝을 막는 바리케이드.
    /// OpenBarricade()가 호출되면 통행 콜라이더를 끄고,
    /// 조각들을 옆으로 날려 보낸 뒤 비활성화한다. 중복 호출은 무시된다.
    /// </summary>
    public class ZoneBarricade : MonoBehaviour
    {
        [Header("연결")]
        public GameObject[] barrierObjects;
        public Collider blockingCollider;

        [Header("개방 연출")]
        public float openDuration = 0.55f;
        public float flyOutDistance = 3.2f;
        public float flyOutHeight = 1.6f;
        public float tumbleDegrees = 540f;

        private bool _isOpen;

        public bool IsOpen => _isOpen;

        public void OpenBarricade()
        {
            if (_isOpen) return;
            _isOpen = true;

            DisableBlockers();

            if (!isActiveAndEnabled)
            {
                HidePiecesImmediately();
                return;
            }

            StartCoroutine(OpenRoutine());
        }

        private void OnDisable()
        {
            // 연출 도중 오브젝트가 비활성화되면 조각이 하늘에 남으므로 즉시 정리한다.
            if (_isOpen) HidePiecesImmediately();
        }

        /// <summary>통행 콜라이더/자식 충돌체/NavMeshObstacle을 모두 끈다(길이 실제로 열리도록).</summary>
        private void DisableBlockers()
        {
            if (blockingCollider != null) blockingCollider.enabled = false;

            NavMeshObstacle[] obstacles = GetComponentsInChildren<NavMeshObstacle>(true);
            for (int i = 0; i < obstacles.Length; i++)
            {
                if (obstacles[i] != null) obstacles[i].enabled = false;
            }

            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col != null && col != blockingCollider) col.enabled = false;
            }
        }

        private void HidePiecesImmediately()
        {
            if (barrierObjects == null) return;

            for (int i = 0; i < barrierObjects.Length; i++)
            {
                if (barrierObjects[i] != null) barrierObjects[i].SetActive(false);
            }
        }

        private IEnumerator OpenRoutine()
        {
            Vector3 center = transform.position + Vector3.up * 0.8f;
            GameObject[] pieces = barrierObjects ?? System.Array.Empty<GameObject>();

            Vector3[] startPositions = new Vector3[pieces.Length];
            Quaternion[] startRotations = new Quaternion[pieces.Length];
            Vector3[] endPositions = new Vector3[pieces.Length];
            Vector3[] tumbleAxes = new Vector3[pieces.Length];

            // 월드 축이 아니라 바리케이드 로컬 기준으로 퍼지게 해서 배치 회전과 무관하게 자연스럽게 만든다.
            Vector3 right = transform.right;
            Vector3 forward = transform.forward;

            for (int i = 0; i < pieces.Length; i++)
            {
                GameObject piece = pieces[i];
                if (piece == null) continue;

                Vector3 start = piece.transform.position;
                float side = (i % 2 == 0) ? -1f : 1f;
                float zSpread = ((i % 3) - 1) * 0.6f;

                startPositions[i] = start;
                startRotations[i] = piece.transform.rotation;
                endPositions[i] = start + right * (side * flyOutDistance) + Vector3.up * flyOutHeight + forward * zSpread;
                tumbleAxes[i] = forward * side;
            }

            // 출발 시점에 먼지/버스트를 터뜨려 "부서져 날아간다"는 인상을 준다.
            Color dustColor = new Color(0.72f, 0.66f, 0.55f);
            SoundManager.Instance?.PlayBarricadeBreak();
            VFXHelper.SpawnDustPuff(center, dustColor);
            VFXHelper.SpawnShockwaveRing(center, new Color(0.9f, 0.82f, 0.6f), flyOutDistance);

            float elapsed = 0f;
            while (elapsed < openDuration)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, openDuration));
                float eased = 1f - Mathf.Pow(1f - k, 3f);

                for (int i = 0; i < pieces.Length; i++)
                {
                    GameObject piece = pieces[i];
                    if (piece == null) continue;

                    Vector3 position = Vector3.Lerp(startPositions[i], endPositions[i], eased);
                    position.y += Mathf.Sin(eased * Mathf.PI) * 0.35f;

                    piece.transform.position = position;
                    if (tumbleAxes[i].sqrMagnitude > 0.0001f)
                    {
                        piece.transform.rotation = startRotations[i] *
                            Quaternion.AngleAxis(tumbleDegrees * eased, tumbleAxes[i].normalized);
                    }
                }

                yield return null;
            }

            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] != null)
                {
                    pieces[i].SetActive(false);
                }
            }

            VFXHelper.SpawnDustPuff(center + right * -2.2f, dustColor);
            VFXHelper.SpawnDustPuff(center + right * 2.2f, dustColor);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2f, "통로 개방!", Color.yellow);
        }
    }
}
