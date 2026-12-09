using UnityEngine;

namespace Nyangrak
{
    /// <summary>실외기 팬처럼 지정한 축으로 계속 회전하는 가벼운 연출 컴포넌트.</summary>
    [DisallowMultipleComponent]
    public class SpinningFan : MonoBehaviour
    {
        public Vector3 axis = Vector3.forward;
        public float speed = 420f;

        private void Update()
        {
            // 축이 0이거나 멈춤/일시정지 상태면 회전 없이 빠져나간다.
            if (axis.sqrMagnitude < 1e-6f || speed == 0f || Time.deltaTime <= 0f) return;

            transform.Rotate(axis, speed * Time.deltaTime, Space.Self);
        }
    }
}
