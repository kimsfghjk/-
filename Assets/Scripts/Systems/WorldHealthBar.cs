using UnityEngine;
using UnityEngine.Rendering;

namespace Nyangrak
{
    /// <summary>
    /// 적 머리 위에 표시되는 3D 월드 HP 바.
    /// 인스펙터 연결 없이 Awake에서 배경/채움 Quad를 자동 생성하고,
    /// LateUpdate에서 Camera.main을 바라보게 만든다.
    /// IWorldHealthBar를 직접 구현하여 WorldHealthBarBridge가 리플렉션 없이 정적 타입 계약으로 갱신한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class WorldHealthBar : MonoBehaviour, IWorldHealthBar
    {
        /// <summary>
        /// URP 셰이더별 컬링 프로퍼티 ID 캐시.
        /// 문자열 조회는 처음 한 번만 수행하고 이후에는 캐시된 ID로 접근한다.
        /// (NyangrakConfig는 이 파일에서 수정할 수 없어 로컬 캐시로 둔다.)
        /// </summary>
        private static readonly int PropCull = Shader.PropertyToID("_Cull");
        private static readonly int PropCullMode = Shader.PropertyToID("_CullMode");
        private static readonly int PropCullModeForward = Shader.PropertyToID("_CullModeForward");

        [Header("크기 / 위치")]
        public float barWidth = 1.1f;
        public float barHeight = 0.14f;
        public float framePadding = 0.06f;
        public float fillDepth = 0.01f;

        [Header("색상")]
        public Color backgroundColor = new Color(0.05f, 0.03f, 0.04f, 1f);
        public Color highHealthColor = new Color(0.25f, 0.95f, 0.35f, 1f);
        public Color midHealthColor = new Color(1f, 0.8f, 0.15f, 1f);
        public Color lowHealthColor = new Color(1f, 0.22f, 0.18f, 1f);

        [Header("색상 티어 임계값")]
        [Tooltip("체력 비율이 이 값 이하로 내려가면 중간 색상으로 바뀐다.")]
        [SerializeField] private float midHealthThreshold = 0.55f;
        [Tooltip("체력 비율이 이 값 이하로 내려가면 위험 색상으로 바뀐다.")]
        [SerializeField] private float lowHealthThreshold = 0.25f;

        [Header("빌보드")]
        public bool faceCamera = true;

        [Header("피격 연출 (딜레이 잔상 바)")]
        [Tooltip("채움 바보다 늦게 사라지는 잔상 바의 색상.")]
        [SerializeField] private Color damageTrailColor = new Color(1f, 0.94f, 0.62f, 1f);
        [Tooltip("피격 직후 잔상 바가 이전 체력선에 그대로 유지되는 시간(초).")]
        [SerializeField] private float trailHoldDuration = 0.16f;
        [Tooltip("유지 시간이 끝난 뒤 잔상 바가 현재 체력선까지 줄어드는 속도(비율/초).")]
        [SerializeField] private float trailDrainSpeed = 1.75f;
        [Tooltip("피격 순간 바가 부풀어 오르는 최대 배율.")]
        [SerializeField] private float hitPopScale = 1.18f;
        [Tooltip("부풀어 오른 바가 원래 크기로 돌아오는 데 걸리는 시간(초).")]
        [SerializeField] private float hitPopDuration = 0.14f;
        [Tooltip("피격 순간 바가 흔들리는 진폭(로컬 단위).")]
        [SerializeField] private float hitShakeMagnitude = 0.045f;
        [Tooltip("피격 흔들림의 진동 속도(rad/s).")]
        [SerializeField] private float hitShakeFrequency = 110f;

        private Transform _fill;
        private Transform _trail;
        private Renderer _backgroundRenderer;
        private Renderer _fillRenderer;
        private Renderer _trailRenderer;

        private Material _backgroundMaterial;
        private Material _highMaterial;
        private Material _midMaterial;
        private Material _lowMaterial;
        private Material _trailMaterial;

        private Camera _camera;
        private int _lastTier = -1;
        private bool _built;
        private bool _visible = true;
        private bool _hasHealth;

        // 딜레이 잔상 바 + 히트 팝 연출 상태.
        private float _currentRatio = 1f;
        private float _trailRatio = 1f;
        private bool _hasInitializedRatio;
        private float _trailHoldTimer;
        private float _hitPopTimer;
        private bool _hitPopApplied;
        private Vector3 _baseLocalScale = Vector3.one;
        private Vector3 _baseLocalPos;

        private void Awake()
        {
            // 히트 팝이 끝나면 이 기준 스케일/위치로 복귀시킨다.
            _baseLocalScale = transform.localScale;
            _baseLocalPos = transform.localPosition;

            _camera = Camera.main;
            EnsureBuilt();
        }

        private void OnEnable()
        {
            _camera = Camera.main;
        }

        private void OnDestroy()
        {
            DestroyMaterial(_backgroundMaterial);
            DestroyMaterial(_highMaterial);
            DestroyMaterial(_midMaterial);
            DestroyMaterial(_lowMaterial);
            DestroyMaterial(_trailMaterial);
        }

        private void LateUpdate()
        {
            // 일시정지 중에는 잔상/팝 타이머를 진행시키지 않아 연출이 함께 멈춘다.
            bool paused = GameManager.Instance != null
                && GameManager.Instance.CurrentState == GameState.Paused;
            if (!paused)
            {
                TickDamageTrail(Time.unscaledDeltaTime);
                TickHitPop(Time.unscaledDeltaTime);
            }

            // 숨겨진 동안에는 매 프레임 카메라를 찾거나 회전을 갱신할 이유가 없다.
            if (!faceCamera || !_visible || !_hasHealth) return;

            if (_camera == null || !_camera.isActiveAndEnabled)
            {
                _camera = Camera.main;
                if (_camera == null || !_camera.isActiveAndEnabled) return;
            }

            transform.rotation = _camera.transform.rotation;
        }

        /// <summary>현재 체력 / 최대 체력으로 바를 갱신한다.</summary>
        public void SetHealth(float current, float max)
        {
            EnsureBuilt();

            float safeMax = Mathf.Max(0.0001f, max);
            float ratio = Mathf.Clamp01(Mathf.Clamp(current, 0f, safeMax) / safeMax);

            _hasHealth = current > 0f;

            if (!_hasInitializedRatio)
            {
                // 최초 갱신은 피격이 아니므로 팝/잔상 없이 조용히 현재 값으로 맞춘다.
                _currentRatio = ratio;
                _trailRatio = ratio;
                _hasInitializedRatio = true;
            }
            else if (ratio < _currentRatio - 0.0005f)
            {
                // 피격: 잔상 바가 이전 체력선에 잠시 머물다가 천천히 따라 내려온다.
                _trailRatio = Mathf.Max(_trailRatio, _currentRatio);
                _trailHoldTimer = trailHoldDuration;
                _hitPopTimer = hitPopDuration;
            }
            else if (ratio > _currentRatio)
            {
                // 회복/리셋: 잔상 바를 새 위치로 즉시 스냅해 뒤늦게 줄어들지 않게 한다.
                _trailRatio = ratio;
                _trailHoldTimer = 0f;
            }

            _currentRatio = ratio;

            if (_fill != null)
            {
                float fillWidth = Mathf.Max(0.001f, barWidth * ratio);
                _fill.localScale = new Vector3(fillWidth, barHeight, 1f);
                _fill.localPosition = new Vector3(-(barWidth - fillWidth) * 0.5f, 0f, -fillDepth);
            }

            UpdateTrailTransform();

            ApplyTierColor(ratio);
            ApplyVisibility(_visible && _hasHealth);
        }

        /// <summary>연출용으로 바 전체를 켜고 끈다.</summary>
        public void SetVisible(bool visible)
        {
            EnsureBuilt();
            _visible = visible;
            ApplyVisibility(_visible && _hasHealth);
        }

        private void ApplyVisibility(bool visible)
        {
            if (_backgroundRenderer != null) _backgroundRenderer.enabled = visible;
            if (_fillRenderer != null) _fillRenderer.enabled = visible;
            if (_trailRenderer != null) _trailRenderer.enabled = visible;
        }

        private void EnsureBuilt()
        {
            if (_built || !Application.isPlaying) return;
            _built = true;

            _backgroundMaterial = CreateBarMaterial(backgroundColor);
            _highMaterial = CreateBarMaterial(highHealthColor);
            _midMaterial = CreateBarMaterial(midHealthColor);
            _lowMaterial = CreateBarMaterial(lowHealthColor);
            _trailMaterial = CreateBarMaterial(damageTrailColor);

            GameObject background = CreateQuad(
                "HPBar_Background",
                _backgroundMaterial,
                new Vector3(barWidth + framePadding, barHeight + framePadding, 1f),
                new Vector3(0f, 0f, 0f));

            GameObject fill = CreateQuad(
                "HPBar_Fill",
                _highMaterial,
                new Vector3(barWidth, barHeight, 1f),
                new Vector3(0f, 0f, -fillDepth));

            // 잔상 바는 배경(0)과 채움(-fillDepth) 사이 깊이에 깔린다.
            GameObject trail = CreateQuad(
                "HPBar_Trail",
                _trailMaterial,
                new Vector3(barWidth, barHeight, 1f),
                new Vector3(0f, 0f, -fillDepth * 0.5f));

            _fill = fill.transform;
            _trail = trail.transform;
            _backgroundRenderer = background.GetComponent<Renderer>();
            _fillRenderer = fill.GetComponent<Renderer>();
            _trailRenderer = trail.GetComponent<Renderer>();

            _lastTier = 0;
            ApplyVisibility(_visible && _hasHealth);
        }

        /// <summary>잔상 바의 너비와 위치를 현재 잔상 비율에 맞춰 갱신한다.</summary>
        private void UpdateTrailTransform()
        {
            if (_trail == null) return;

            float trailWidth = Mathf.Max(0.001f, barWidth * Mathf.Clamp01(_trailRatio));
            _trail.localScale = new Vector3(trailWidth, barHeight, 1f);
            _trail.localPosition = new Vector3(-(barWidth - trailWidth) * 0.5f, 0f, -fillDepth * 0.5f);
        }

        /// <summary>유지 시간이 끝난 잔상 바를 현재 체력선으로 천천히 따라 내려보낸다.</summary>
        private void TickDamageTrail(float dt)
        {
            if (_trail == null || _trailRatio <= _currentRatio) return;

            if (_trailHoldTimer > 0f)
            {
                _trailHoldTimer -= dt;
            }
            else
            {
                _trailRatio = Mathf.MoveTowards(_trailRatio, _currentRatio, trailDrainSpeed * dt);
            }

            UpdateTrailTransform();
        }

        /// <summary>
        /// 피격 순간의 스케일 펀치와 미세 흔들림을 재생하고, 끝나면 기준 스케일/위치로 복귀한다.
        /// </summary>
        private void TickHitPop(float dt)
        {
            if (_hitPopTimer > 0f)
            {
                _hitPopTimer = Mathf.Max(0f, _hitPopTimer - dt);
                float remaining = hitPopDuration > 0.0001f
                    ? Mathf.Clamp01(_hitPopTimer / hitPopDuration)
                    : 0f;

                // 타격 순간(remaining≈1)에 가장 크게 부풀고 지수적으로 가라앉는 탄성 펀치.
                float pop = Mathf.Lerp(1f, hitPopScale, remaining * remaining);
                float shake = hitShakeMagnitude * remaining;
                Vector3 jitter = new Vector3(
                    Mathf.Sin(Time.unscaledTime * hitShakeFrequency),
                    Mathf.Cos(Time.unscaledTime * hitShakeFrequency),
                    0f) * shake;

                _hitPopApplied = true;
                transform.localScale = _baseLocalScale * pop;
                transform.localPosition = _baseLocalPos + jitter;
            }
            else if (_hitPopApplied)
            {
                _hitPopApplied = false;
                transform.localScale = _baseLocalScale;
                transform.localPosition = _baseLocalPos;
            }
        }

        private GameObject CreateQuad(string quadName, Material material, Vector3 localScale, Vector3 localPosition)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = quadName;
            quad.layer = gameObject.layer;
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = localPosition;
            quad.transform.localRotation = Quaternion.identity;
            quad.transform.localScale = localScale;
            quad.isStatic = false;

            Collider quadCollider = quad.GetComponent<Collider>();
            if (quadCollider != null)
            {
                quadCollider.enabled = false;
                Destroy(quadCollider);
            }

            MeshRenderer meshRenderer = quad.GetComponent<MeshRenderer>();
            if (meshRenderer != null)
            {
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
                meshRenderer.lightProbeUsage = LightProbeUsage.Off;
                meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                meshRenderer.allowOcclusionWhenDynamic = false;
            }

            return quad;
        }

        private void ApplyTierColor(float ratio)
        {
            if (_fillRenderer == null) return;

            int tier = ratio > midHealthThreshold ? 0 : (ratio > lowHealthThreshold ? 1 : 2);
            if (tier == _lastTier) return;

            _lastTier = tier;
            _fillRenderer.sharedMaterial = tier == 0 ? _highMaterial : (tier == 1 ? _midMaterial : _lowMaterial);
        }

        private static Material CreateBarMaterial(Color color)
        {
            Material material = VFXHelper.CreateUrpUnlitMaterial(color);

            // 어느 쪽에서 바라봐도 보이도록 양면 렌더링 (Quad 앞/뒷면 이슈 방지).
            // 셰이더마다 컬링 프로퍼티 이름이 다르므로 캐시된 프로퍼티 ID로 확인한다.
            if (material != null)
            {
                if (material.HasProperty(PropCull)) material.SetFloat(PropCull, (float)CullMode.Off);
                if (material.HasProperty(PropCullMode)) material.SetFloat(PropCullMode, (float)CullMode.Off);
                if (material.HasProperty(PropCullModeForward)) material.SetFloat(PropCullModeForward, (float)CullMode.Off);
            }

            return material;
        }

        private static void DestroyMaterial(Material material)
        {
            if (material == null || !Application.isPlaying) return;
            Destroy(material);
        }
    }
}
