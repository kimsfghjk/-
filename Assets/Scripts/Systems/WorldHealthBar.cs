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

        private Transform _fill;
        private Renderer _backgroundRenderer;
        private Renderer _fillRenderer;

        private Material _backgroundMaterial;
        private Material _highMaterial;
        private Material _midMaterial;
        private Material _lowMaterial;

        private Camera _camera;
        private int _lastTier = -1;
        private bool _built;
        private bool _visible = true;
        private bool _hasHealth;

        private void Awake()
        {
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
        }

        private void LateUpdate()
        {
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

            if (_fill != null)
            {
                float fillWidth = Mathf.Max(0.001f, barWidth * ratio);
                _fill.localScale = new Vector3(fillWidth, barHeight, 1f);
                _fill.localPosition = new Vector3(-(barWidth - fillWidth) * 0.5f, 0f, -fillDepth);
            }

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
        }

        private void EnsureBuilt()
        {
            if (_built || !Application.isPlaying) return;
            _built = true;

            _backgroundMaterial = CreateBarMaterial(backgroundColor);
            _highMaterial = CreateBarMaterial(highHealthColor);
            _midMaterial = CreateBarMaterial(midHealthColor);
            _lowMaterial = CreateBarMaterial(lowHealthColor);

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

            _fill = fill.transform;
            _backgroundRenderer = background.GetComponent<Renderer>();
            _fillRenderer = fill.GetComponent<Renderer>();

            _lastTier = 0;
            ApplyVisibility(_visible && _hasHealth);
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
