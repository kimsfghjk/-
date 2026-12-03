using System.Collections;
using UnityEngine;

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

            if (blockingCollider != null)
            {
                blockingCollider.enabled = false;
            }

            if (!isActiveAndEnabled)
            {
                HidePiecesImmediately();
                return;
            }

            StartCoroutine(OpenRoutine());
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

            for (int i = 0; i < pieces.Length; i++)
            {
                GameObject piece = pieces[i];
                if (piece == null) continue;

                Vector3 start = piece.transform.position;
                float side = (i % 2 == 0) ? -1f : 1f;
                float zSpread = ((i % 3) - 1) * 0.6f;

                startPositions[i] = start;
                startRotations[i] = piece.transform.rotation;
                endPositions[i] = start + new Vector3(side * flyOutDistance, flyOutHeight, zSpread);
                tumbleAxes[i] = new Vector3(0f, 0f, side);
            }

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
                    piece.transform.rotation = startRotations[i] *
                        Quaternion.AngleAxis(tumbleDegrees * eased, tumbleAxes[i]);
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

            Color dustColor = new Color(0.72f, 0.66f, 0.55f);
            VFXHelper.SpawnDustPuff(center, dustColor);
            VFXHelper.SpawnDustPuff(center + Vector3.left * 2.2f, dustColor);
            VFXHelper.SpawnDustPuff(center + Vector3.right * 2.2f, dustColor);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2f, "통로 개방!", Color.yellow);
        }
    }
}
