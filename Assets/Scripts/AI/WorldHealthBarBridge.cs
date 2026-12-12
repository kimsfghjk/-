using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// 월드 HP바 갱신 브리지.
    /// IWorldHealthBar 정적 타입 계약만으로 바인딩·갱신하며,
    /// 리플렉션이나 이름 기반 문자열 검색은 일절 사용하지 않는다.
    /// </summary>
    internal sealed class WorldHealthBarBridge
    {
        private readonly IWorldHealthBar _bar;

        private WorldHealthBarBridge(IWorldHealthBar bar)
        {
            _bar = bar;
        }

        /// <summary>
        /// 바인딩된 HP바가 아직 유효한지.
        /// 인터페이스 참조는 Unity == 오버로드를 타지 않으므로, Unity 오브젝트라면
        /// 파괴(fake-null) 여부를 Unity == 연산으로 재확인한다.
        /// </summary>
        public bool IsValid
        {
            get
            {
                if (_bar == null) return false;
                if (_bar is UnityEngine.Object unityBar) return unityBar != null;
                return true;
            }
        }

        public static WorldHealthBarBridge Resolve(Component explicitBar, MonoBehaviour owner)
        {
            // 1. 명시적으로 전달된 컴포넌트가 계약을 구현하면 즉시 바인딩한다.
            if (explicitBar is IWorldHealthBar directExplicit)
                return new WorldHealthBarBridge(directExplicit);

            // 2. 소유 오브젝트(비활성 자식 포함)에서 계약을 구현하는 컴포넌트를 찾는다.
            //    이름 문자열 비교가 아닌 정적 타입 검사만 사용한다.
            if (owner != null)
            {
                foreach (MonoBehaviour mb in owner.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null || mb == owner) continue;
                    if (mb is IWorldHealthBar found)
                        return new WorldHealthBarBridge(found);
                }
            }

            // 3. 못 찾으면 브리지를 만들지 않는다(호출부가 null을 안전하게 처리한다).
            return null;
        }

        public void Refresh(float currentHp, float maxHp)
        {
            if (!IsValid) return;
            _bar.SetHealth(currentHp, maxHp);
        }

        public void SetVisible(bool visible)
        {
            if (!IsValid) return;
            _bar.SetVisible(visible);
        }
    }
}
