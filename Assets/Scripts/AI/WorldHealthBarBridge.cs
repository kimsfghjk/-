using System;
using System.Reflection;
using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// 월드 HP바 갱신 브리지.
    /// WorldHealthBar 타입을 직접 참조할 수 없는 배치(어셈블리 분리 등)를 대비해
    /// 직접 참조 경로를 먼저 시도하고, 실패하면 이름 기반 리플렉션으로 관대하게 갱신한다.
    /// </summary>
    internal sealed class WorldHealthBarBridge
    {
        private static readonly string[] MethodNames =
        {
            "SetHealth", "SetHP", "SetHealthValue", "SetValues", "SetValue",
            "SetFillAmount", "SetFill", "SetRatio", "SetNormalized", "SetPercent",
            "SetProgress", "Refresh", "UpdateHealth", "UpdateBar"
        };

        private static readonly string[] NormalizedMembers =
        { "fillAmount", "normalizedValue", "ratio", "progress", "percent", "value", "fill" };

        private static readonly string[] AbsoluteMembers =
        { "currentHP", "currentHp", "currentHealth", "hp", "health" };

        private static readonly string[] TargetMembers =
        { "target", "followTarget", "owner", "damageable" };

        private static readonly Type[] FloatFloatArgs = { typeof(float), typeof(float) };
        private static readonly Type[] FloatArg = { typeof(float) };

        private readonly Component _bar;
        private readonly WorldHealthBar _directBar;
        private readonly MethodInfo _methodTwoArgs;
        private readonly MethodInfo _methodOneArg;
        private readonly PropertyInfo _property;
        private readonly FieldInfo _field;
        private readonly bool _normalized;

        private WorldHealthBarBridge(Component bar, WorldHealthBar directBar, MethodInfo twoArgs, MethodInfo oneArg,
            PropertyInfo property, FieldInfo field, bool normalized)
        {
            _bar = bar;
            _directBar = directBar;
            _methodTwoArgs = twoArgs;
            _methodOneArg = oneArg;
            _property = property;
            _field = field;
            _normalized = normalized;
        }

        public bool IsValid => _directBar != null || (_bar != null &&
                               (_methodTwoArgs != null || _methodOneArg != null || _property != null || _field != null));

        public static WorldHealthBarBridge Resolve(Component explicitBar, MonoBehaviour owner)
        {
            Component bar = explicitBar;
            if (bar == null && owner != null) bar = FindHealthBar(owner);
            if (bar == null) return null;

            // 직접 타입 경로: 리플렉션 비용 없이 즉시 갱신.
            if (bar is WorldHealthBar direct) return new WorldHealthBarBridge(bar, direct, null, null, null, null, false);

            TryBindTarget(bar, owner);

            Type type = bar.GetType();
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;

            foreach (string name in MethodNames)
            {
                MethodInfo two = type.GetMethod(name, Flags, null, FloatFloatArgs, null);
                if (two != null)
                    return new WorldHealthBarBridge(bar, null, two, null, null, null, false);
            }

            foreach (string name in MethodNames)
            {
                MethodInfo one = type.GetMethod(name, Flags, null, FloatArg, null);
                if (one == null) continue;
                bool normalized = name.IndexOf("Fill", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  name.IndexOf("Ratio", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  name.IndexOf("Normalized", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  name.IndexOf("Percent", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  name.IndexOf("Progress", StringComparison.OrdinalIgnoreCase) >= 0;
                return new WorldHealthBarBridge(bar, null, null, one, null, null, normalized);
            }

            foreach (string name in NormalizedMembers)
            {
                PropertyInfo prop = type.GetProperty(name, Flags);
                if (prop != null && prop.CanWrite && prop.PropertyType == typeof(float))
                    return new WorldHealthBarBridge(bar, null, null, null, prop, null, true);

                FieldInfo field = type.GetField(name, Flags);
                if (field != null && field.FieldType == typeof(float))
                    return new WorldHealthBarBridge(bar, null, null, null, null, field, true);
            }

            foreach (string name in AbsoluteMembers)
            {
                PropertyInfo prop = type.GetProperty(name, Flags);
                if (prop != null && prop.CanWrite && prop.PropertyType == typeof(float))
                    return new WorldHealthBarBridge(bar, null, null, null, prop, null, false);

                FieldInfo field = type.GetField(name, Flags);
                if (field != null && field.FieldType == typeof(float))
                    return new WorldHealthBarBridge(bar, null, null, null, null, field, false);
            }

            // 아무 것도 못 찾았더라도 컴포넌트는 기억해 두어 null 참조는 만들지 않는다.
            return new WorldHealthBarBridge(bar, null, null, null, null, null, false);
        }

        public void Refresh(float currentHp, float maxHp)
        {
            if (_directBar != null)
            {
                _directBar.SetHealth(currentHp, maxHp);
                return;
            }

            if (_bar == null) return;

            float safeMax = Mathf.Max(0.0001f, maxHp);
            try
            {
                if (_methodTwoArgs != null)
                {
                    _methodTwoArgs.Invoke(_bar, new object[] { currentHp, safeMax });
                }
                else if (_methodOneArg != null)
                {
                    _methodOneArg.Invoke(_bar, new object[] { _normalized ? currentHp / safeMax : currentHp });
                }
                else if (_property != null)
                {
                    _property.SetValue(_bar, _normalized ? currentHp / safeMax : currentHp);
                }
                else if (_field != null)
                {
                    _field.SetValue(_bar, _normalized ? currentHp / safeMax : currentHp);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Nyangrak] HP바 갱신 실패({_bar.GetType().Name}): {e.Message}");
            }
        }

        public void SetVisible(bool visible)
        {
            if (_directBar != null)
            {
                _directBar.SetVisible(visible);
                return;
            }

            if (_bar == null) return;

            try
            {
                MethodInfo method = _bar.GetType().GetMethod("SetVisible",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(bool) }, null);
                if (method != null) method.Invoke(_bar, new object[] { visible });
            }
            catch
            {
                // 가시성 제어는 보조 기능이므로 실패해도 무시한다.
            }
        }

        private static Component FindHealthBar(MonoBehaviour owner)
        {
            foreach (var mb in owner.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb == owner) continue;
                if (mb.GetType().Name.IndexOf("HealthBar", StringComparison.OrdinalIgnoreCase) >= 0)
                    return mb;
            }
            return null;
        }

        private static void TryBindTarget(Component bar, MonoBehaviour owner)
        {
            if (owner == null || bar == null) return;

            Type type = bar.GetType();
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;

            foreach (string name in TargetMembers)
            {
                try
                {
                    FieldInfo field = type.GetField(name, Flags);
                    if (field != null && !field.IsInitOnly && field.FieldType.IsInstanceOfType(owner.transform))
                    {
                        // Unity fake-null도 함께 처리한다.
                        if (field.GetValue(bar) is UnityEngine.Object existing && existing == null)
                            field.SetValue(bar, owner.transform);
                        else if (field.GetValue(bar) == null)
                            field.SetValue(bar, owner.transform);
                        return;
                    }

                    PropertyInfo prop = type.GetProperty(name, Flags);
                    if (prop != null && prop.CanWrite && prop.PropertyType.IsInstanceOfType(owner.transform))
                    {
                        object current = prop.GetValue(bar);
                        if (current is UnityEngine.Object currentObj && currentObj == null) prop.SetValue(bar, owner.transform);
                        else if (current == null) prop.SetValue(bar, owner.transform);
                        return;
                    }
                }
                catch
                {
                    // 바인딩은 보조 기능이므로 실패해도 무시한다.
                }
            }
        }
    }
}
