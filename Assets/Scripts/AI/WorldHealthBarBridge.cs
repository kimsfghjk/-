using System;
using System.Reflection;
using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// WorldHealthBar는 다른 작업자가 작성하는 컴포넌트라 타입을 직접 참조하지 않는다.
    /// 이름에 "HealthBar"가 들어가는 자식 컴포넌트를 찾아 공개 메서드/프로퍼티/필드로
    /// 최대한 관대하게 갱신해 런타임 오류 없이 HP바를 연결한다.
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

        private readonly Component _bar;
        private readonly MethodInfo _methodTwoArgs;
        private readonly MethodInfo _methodOneArg;
        private readonly PropertyInfo _property;
        private readonly FieldInfo _field;
        private readonly bool _normalized;
        private readonly float _scale;

        private WorldHealthBarBridge(Component bar, MethodInfo twoArgs, MethodInfo oneArg,
            PropertyInfo property, FieldInfo field, bool normalized, float scale)
        {
            _bar = bar;
            _methodTwoArgs = twoArgs;
            _methodOneArg = oneArg;
            _property = property;
            _field = field;
            _normalized = normalized;
            _scale = scale;
        }

        public bool IsValid => _bar != null &&
                               (_methodTwoArgs != null || _methodOneArg != null || _property != null || _field != null);

        public static WorldHealthBarBridge Resolve(Component explicitBar, MonoBehaviour owner)
        {
            Component bar = explicitBar;
            if (bar == null && owner != null) bar = FindHealthBar(owner);
            if (bar == null) return null;

            TryBindTarget(bar, owner);

            Type type = bar.GetType();
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;

            foreach (string name in MethodNames)
            {
                MethodInfo two = type.GetMethod(name, Flags, null, new[] { typeof(float), typeof(float) }, null);
                if (two != null)
                    return new WorldHealthBarBridge(bar, two, null, null, null, false, 1f);
            }

            foreach (string name in MethodNames)
            {
                MethodInfo one = type.GetMethod(name, Flags, null, new[] { typeof(float) }, null);
                if (one == null) continue;
                bool normalized = name.IndexOf("Fill", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  name.IndexOf("Ratio", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  name.IndexOf("Normalized", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  name.IndexOf("Percent", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  name.IndexOf("Progress", StringComparison.OrdinalIgnoreCase) >= 0;
                return new WorldHealthBarBridge(bar, null, one, null, null, normalized, 1f);
            }

            foreach (string name in NormalizedMembers)
            {
                PropertyInfo prop = type.GetProperty(name, Flags);
                if (prop != null && prop.CanWrite && prop.PropertyType == typeof(float))
                    return new WorldHealthBarBridge(bar, null, null, prop, null, true, 1f);

                FieldInfo field = type.GetField(name, Flags);
                if (field != null && field.FieldType == typeof(float))
                    return new WorldHealthBarBridge(bar, null, null, null, field, true, 1f);
            }

            foreach (string name in AbsoluteMembers)
            {
                PropertyInfo prop = type.GetProperty(name, Flags);
                if (prop != null && prop.CanWrite && prop.PropertyType == typeof(float))
                    return new WorldHealthBarBridge(bar, null, null, prop, null, false, 1f);

                FieldInfo field = type.GetField(name, Flags);
                if (field != null && field.FieldType == typeof(float))
                    return new WorldHealthBarBridge(bar, null, null, null, field, false, 1f);
            }

            // 아무 것도 못 찾았더라도 컴포넌트는 기억해 두어 null 참조는 만들지 않는다.
            return new WorldHealthBarBridge(bar, null, null, null, null, false, 1f);
        }

        public void Refresh(float currentHp, float maxHp)
        {
            if (_bar == null) return;

            float safeMax = Mathf.Max(1f, maxHp);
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
            if (owner == null) return;

            Type type = bar.GetType();
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;

            foreach (string name in new[] { "target", "followTarget", "owner", "damageable" })
            {
                try
                {
                    FieldInfo field = type.GetField(name, Flags);
                    if (field != null && !field.IsInitOnly && field.FieldType.IsInstanceOfType(owner.transform))
                    {
                        if (field.GetValue(bar) == null) field.SetValue(bar, owner.transform);
                        return;
                    }

                    PropertyInfo prop = type.GetProperty(name, Flags);
                    if (prop != null && prop.CanWrite && prop.PropertyType.IsInstanceOfType(owner.transform))
                    {
                        if (prop.GetValue(bar) == null) prop.SetValue(bar, owner.transform);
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
