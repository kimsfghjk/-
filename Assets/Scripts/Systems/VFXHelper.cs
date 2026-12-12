using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Nyangrak
{
    /// <summary>
    /// Runtime visual effects helper. Resolves URP shaders and Kenney particle textures
    /// from the VfxTextureCatalogAsset catalog first (direct asset references, so nothing
    /// is stripped from builds), with procedural fallbacks plus the CC0 Kenney particle
    /// texture set imported under Resources/VFX/Kenney as safe fallbacks.
    /// </summary>
    public static class VFXHelper
    {
        private const int MaxActiveFlashLights = 4;

        private static Font _floatingFont;
        private static Texture2D _softCircleTexture;
        private static Texture2D _ringTexture;
        private static Material _additiveParticleMaterial;
        private static Material _alphaParticleMaterial;
        private static AnimationCurve _shrinkCurve;
        private static AnimationCurve _growCurve;
        private static Gradient _alphaFadeGradient;
        private static AnimationCurve _arcWidthCurve;
        private static Shader _litShader;
        private static Shader _unlitShader;
        private static Shader _particlesUnlitShader;

        // VFX 카탈로그: URP 핵심 셰이더와 Kenney 텍스처를 직접 참조로 보관하는 ScriptableObject.
        // 세션당 한 번만 로드하며, 실패 여부와 무관하게 시도 플래그를 기록해 경고가 반복되지 않게 한다.
        private static VfxTextureCatalogAsset _vfxCatalog;
        private static bool _vfxCatalogLoaded;

        // Kenney web VFX textures are loaded once and shared for the whole session.
        private static readonly Dictionary<string, Texture2D> _kenneyTextures =
            new Dictionary<string, Texture2D>();

        // Shared particle materials: ParticleSystems only ever read them, so nothing leaks.
        private static readonly Dictionary<string, Material> _sharedParticleMaterials =
            new Dictionary<string, Material>();

        // Built-in primitive meshes cached once so spawning never creates a collider.
        private static readonly Dictionary<PrimitiveType, Mesh> _primitiveMeshes =
            new Dictionary<PrimitiveType, Mesh>();

        // Live one-shot flash lights; capped so a combo burst cannot flood the renderer.
        private static readonly List<VfxFlashLight> _activeFlashLights =
            new List<VfxFlashLight>(MaxActiveFlashLights);

        // 셰이더 프로퍼티 ID는 NyangrakShaders.Prop* 단일 진실원을 사용한다 (HasProperty/SetColor by id).
        // 중복 경고 방지 캐시: 누락 Kenney 텍스처와 에러 셰이더 폴백은 세션당 한 번만 알린다.
        private static readonly HashSet<string> _warnedMissingTextures = new HashSet<string>();
        private static bool _warnedErrorShaderFallback;
        private static bool _warnedMissingTransparentTemplate;

        /// <summary>Domain Reload 비활성화 환경에서도 모든 정적 캐시를 초기 상태로 되돌린다.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCaches()
        {
            _kenneyTextures.Clear();
            _sharedParticleMaterials.Clear();
            _primitiveMeshes.Clear();
            _activeFlashLights.Clear();
            _warnedMissingTextures.Clear();
            _warnedErrorShaderFallback = false;
            _warnedMissingTransparentTemplate = false;

            _floatingFont = null;
            _softCircleTexture = null;
            _ringTexture = null;
            _additiveParticleMaterial = null;
            _alphaParticleMaterial = null;
            _litShader = null;
            _unlitShader = null;
            _particlesUnlitShader = null;
            _vfxCatalog = null;
            _vfxCatalogLoaded = false;
            _alphaFadeGradient = null;
            _arcWidthCurve = null;
            _shrinkCurve = null;
            _growCurve = null;
        }

        // ------------------------------------------------------------------
        // Cached shader lookups
        // ------------------------------------------------------------------

        /// <summary>
        /// VFX 카탈로그를 세션당 한 번만 로드한다. URP 핵심 셰이더와 Kenney 텍스처의 직접 참조를
        /// 제공해 빌드 시 Shader.Find 스트리핑과 Resources 경로 의존을 원천 차단한다.
        /// </summary>
        private static VfxTextureCatalogAsset GetVfxCatalog()
        {
            if (_vfxCatalogLoaded) return _vfxCatalog;

            _vfxCatalogLoaded = true;
            _vfxCatalog = Resources.Load<VfxTextureCatalogAsset>(NyangrakResourcePaths.VfxTextureCatalogAssetPath);
            if (_vfxCatalog == null)
            {
                Debug.LogWarning($"[VFXHelper] VFX 텍스처 카탈로그를 찾지 못했습니다 ({NyangrakResourcePaths.VfxTextureCatalogAssetPath}). Shader.Find와 Resources/VFX/Kenney 폴백으로 진행합니다.");
            }
            return _vfxCatalog;
        }

        private static Shader GetLitShader()
        {
            if (_litShader != null) return _litShader;

            // 카탈로그 직접 참조를 최우선 사용해 빌드에서도 셰이더가 스트리핑되지 않게 한다.
            VfxTextureCatalogAsset catalog = GetVfxCatalog();
            if (catalog != null) _litShader = catalog.urpLitShader;
            if (_litShader == null) _litShader = Shader.Find(NyangrakShaders.UrpLitShaderName);
            if (_litShader == null) _litShader = Shader.Find(NyangrakShaders.UrpSimpleLitShaderName);
            if (_litShader == null) _litShader = Shader.Find(NyangrakShaders.StandardShaderName);
            if (_litShader == null) _litShader = Shader.Find("Legacy Shaders/Diffuse");
            if (_litShader == null) _litShader = Shader.Find("Unlit/Color");
            if (_litShader == null) _litShader = Shader.Find(NyangrakShaders.InternalErrorShaderName);
            WarnIfErrorShaderFallback(_litShader, "Lit");
            return _litShader;
        }

        private static Shader GetUnlitShader()
        {
            if (_unlitShader != null) return _unlitShader;

            VfxTextureCatalogAsset catalog = GetVfxCatalog();
            if (catalog != null) _unlitShader = catalog.urpUnlitShader;
            if (_unlitShader == null) _unlitShader = Shader.Find(NyangrakShaders.UrpUnlitShaderName);
            if (_unlitShader == null) _unlitShader = Shader.Find("Sprites/Default");
            if (_unlitShader == null) _unlitShader = Shader.Find("Unlit/Color");
            if (_unlitShader == null) _unlitShader = Shader.Find(NyangrakShaders.InternalErrorShaderName);
            WarnIfErrorShaderFallback(_unlitShader, "Unlit");
            return _unlitShader;
        }

        private static Shader GetParticlesUnlitShader()
        {
            if (_particlesUnlitShader != null) return _particlesUnlitShader;

            VfxTextureCatalogAsset catalog = GetVfxCatalog();
            if (catalog != null) _particlesUnlitShader = catalog.urpParticlesUnlitShader;
            if (_particlesUnlitShader == null) _particlesUnlitShader = Shader.Find(NyangrakShaders.UrpParticlesUnlitShaderName);
            if (_particlesUnlitShader == null) _particlesUnlitShader = Shader.Find("Sprites/Default");
            if (_particlesUnlitShader == null)
                _particlesUnlitShader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (_particlesUnlitShader == null)
                _particlesUnlitShader = Shader.Find("Legacy Shaders/Particles/Additive");
            if (_particlesUnlitShader == null)
                _particlesUnlitShader = Shader.Find(NyangrakShaders.InternalErrorShaderName);
            WarnIfErrorShaderFallback(_particlesUnlitShader, "Particles/Unlit");
            return _particlesUnlitShader;
        }

        /// <summary>모든 폴백이 실패해 InternalErrorShader까지 내려왔으면 세션당 한 번만 경고한다.</summary>
        private static void WarnIfErrorShaderFallback(Shader shader, string purpose)
        {
            if (_warnedErrorShaderFallback || shader == null) return;
            if (shader.name != NyangrakShaders.InternalErrorShaderName) return;

            _warnedErrorShaderFallback = true;
            Debug.LogWarning($"[VFXHelper] '{purpose}'용 셰이더를 찾지 못해 InternalErrorShader로 폴백했습니다. Graphics Settings의 Always Included Shaders 등록을 확인하세요.");
        }

        // ------------------------------------------------------------------
        // Collider-free primitive mesh spawning
        // ------------------------------------------------------------------

        /// <summary>
        /// Creates a primitive-shaped renderer object without the PhysX collider that
        /// GameObject.CreatePrimitive attaches. The built-in mesh is cached once.
        /// </summary>
        private static GameObject CreateMeshObject(string name, PrimitiveType type)
        {
            GameObject go = new GameObject(name);

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = GetPrimitiveMesh(type);

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return go;
        }

        private static Mesh GetPrimitiveMesh(PrimitiveType type)
        {
            if (_primitiveMeshes.TryGetValue(type, out Mesh cached) && cached != null)
            {
                return cached;
            }

            // One probe per primitive type for the whole session; the collider is disabled
            // immediately and dies with the probe object, so no VFX ever registers a collider.
            GameObject probe = GameObject.CreatePrimitive(type);
            Collider probeCollider = probe.GetComponent<Collider>();
            if (probeCollider != null) probeCollider.enabled = false;

            MeshFilter probeFilter = probe.GetComponent<MeshFilter>();
            Mesh mesh = probeFilter != null ? probeFilter.sharedMesh : null;
            Object.Destroy(probe);

            if (mesh != null) _primitiveMeshes[type] = mesh;
            return mesh;
        }

        // ------------------------------------------------------------------
        // Materials
        // ------------------------------------------------------------------

        public static Material CreateUrpLitMaterial(Color baseColor, float metallic = 0f,
            float smoothness = 0.4f, Color? emission = null)
        {
            Shader shader = GetLitShader();
            if (shader == null) return null;

            Material material = new Material(shader)
            {
                name = "Nyangrak_UrpLit"
            };

            SetMaterialColor(material, baseColor);

            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", Mathf.Clamp01(metallic));
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
            if (material.HasProperty("_Glossiness"))
                material.SetFloat("_Glossiness", Mathf.Clamp01(smoothness));

            if (emission.HasValue && material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            return material;
        }

        public static Material CreateUrpUnlitMaterial(Color baseColor)
        {
            Shader shader = GetUnlitShader();
            if (shader == null) return null;

            Material material = new Material(shader)
            {
                name = "Nyangrak_UrpUnlit"
            };

            SetMaterialColor(material, baseColor);
            return material;
        }

        /// <summary>
        /// 레이저 빔·보스 경고 표시 등에 쓰는 URP/Unlit 반투명 머티리얼.
        /// 빌드에 베이크된 투명 템플릿 .mat을 우선 인스턴스화해 컴파일된
        /// _SURFACE_TYPE_TRANSPARENT 배리언트를 그대로 물려받는다.
        /// 템플릿이 없으면 세션당 한 번 경고 후 런타임 셰이더로 폴백한다.
        /// </summary>
        public static Material CreateUrpUnlitTransparentMaterial(Color tint, bool additive,
            Texture2D texture = null)
        {
            VfxTextureCatalogAsset catalog = GetVfxCatalog();
            Material template = catalog != null
                ? (additive ? catalog.unlitAdditiveTemplate : catalog.unlitAlphaTemplate)
                : null;

            Material material;
            if (template != null)
            {
                material = new Material(template)
                {
                    name = "Nyangrak_UrpUnlit_Transparent"
                };
            }
            else
            {
                if (!_warnedMissingTransparentTemplate)
                {
                    _warnedMissingTransparentTemplate = true;
                    Debug.LogWarning("[VFXHelper] URP/Unlit 투명 머티리얼 템플릿이 없어 런타임 생성으로 폴백합니다. " +
                        "Nyangrak/Generate Data Assets 메뉴 실행으로 빌드 배리언트 보존을 복원하세요.");
                }

                Shader shader = GetUnlitShader();
                if (shader == null) return null;

                material = new Material(shader)
                {
                    name = "Nyangrak_UrpUnlit_Transparent"
                };
            }

            ApplyTintAndTexture(material, tint, texture);
            ConfigureTransparentMaterialState(material, additive);
            return material;
        }

        // ------------------------------------------------------------------
        // Kenney web VFX texture + shared material cache
        // ------------------------------------------------------------------

        /// <summary>
        /// Loads (and caches) a CC0 Kenney particle texture. The VFX catalog's direct
        /// reference wins; Resources/VFX/Kenney stays as the fallback path.
        /// </summary>
        private static Texture2D GetKenneyTexture(string name, Texture2D fallback = null)
        {
            if (string.IsNullOrEmpty(name)) return fallback;

            if (_kenneyTextures.TryGetValue(name, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            Texture2D texture = null;
            VfxTextureCatalogAsset catalog = GetVfxCatalog();
            if (catalog != null && catalog.TryGetTexture(name, out Texture2D catalogTex))
            {
                texture = catalogTex;
            }

            if (texture == null)
            {
                texture = Resources.Load<Texture2D>(NyangrakResourcePaths.VfxKenneyPrefix + name);
                if (texture == null && _warnedMissingTextures.Add(name))
                {
                    // 폴백 텍스처로 덮이더라도 누락 사실을 남겨 오타/삭제 에셋을 즉시 드러낸다.
                    Debug.LogWarning($"[VFXHelper] Missing Kenney texture: {NyangrakResourcePaths.VfxKenneyPrefix}{name} (using procedural fallback)");
                }
            }

            _kenneyTextures[name] = texture;
            return texture != null ? texture : fallback;
        }

        /// <summary>
        /// Shared (never destroyed) particle material keyed by texture + blend mode so
        /// every ParticleSystem reuses the same material instance with zero leak.
        /// </summary>
        private static Material GetTexturedParticleMaterial(string texName, bool additive,
            Texture2D fallback = null)
        {
            if (string.IsNullOrEmpty(texName)) return GetParticleMaterial(additive);

            string key = texName + "_" + (additive ? "add" : "alpha");
            if (_sharedParticleMaterials.TryGetValue(key, out Material cached) && cached != null)
            {
                return cached;
            }

            Texture2D texture = GetKenneyTexture(texName, fallback);
            if (texture == null) return GetParticleMaterial(additive);

            Material material = CreateTransparentMaterial(Color.white, additive, texture);
            material.name = "Nyangrak_SharedParticle_" + key;
            _sharedParticleMaterials[key] = material;
            return material;
        }

        /// <summary>
        /// Per-instance copy of a shared textured material so a single quad can be
        /// tinted and faded. The owning runner destroys it.
        /// </summary>
        private static Material CreateInstanceTexturedMaterial(string texName, bool additive, Color tint)
        {
            Material template = GetTexturedParticleMaterial(texName, additive);
            if (template == null) return null;

            Material instance = new Material(template)
            {
                name = "Nyangrak_VFX_" + texName
            };
            SetMaterialColor(instance, tint);
            instance.renderQueue = (int)RenderQueue.Transparent;
            return instance;
        }

        /// <summary>
        /// Spawns one textured quad driven by VfxTexturedQuadRunner. The runner owns
        /// and destroys the per-instance material, so nothing leaks.
        /// </summary>
        private static Transform SpawnTexturedQuad(Transform parent, string objectName, string texName,
            bool additive, Color color, Vector3 localPos, Quaternion localRot,
            float startScale, float endScale, float duration, float fadeIn = 0.03f,
            float spinDegPerSecond = 0f, float startAngle = 0f, bool billboard = false)
        {
            GameObject quad = CreateMeshObject(objectName, PrimitiveType.Quad);
            if (parent != null) quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localRotation = localRot;
            quad.transform.localScale = new Vector3(startScale, startScale, 1f);

            MeshRenderer renderer = PrepareRenderer(quad);

            Material material = CreateInstanceTexturedMaterial(texName, additive, color);
            if (renderer != null) renderer.sharedMaterial = material;

            VfxTexturedQuadRunner runner = quad.AddComponent<VfxTexturedQuadRunner>();
            runner.Initialize(renderer, material, color, duration, startScale, endScale,
                fadeIn, spinDegPerSecond, startAngle, billboard);

            return quad.transform;
        }

        /// <summary>Unparented variant placed directly at a world position.</summary>
        private static void SpawnWorldTexturedQuad(string objectName, string texName, bool additive,
            Color color, Vector3 worldPos, Quaternion worldRot, float startScale, float endScale,
            float duration, float fadeIn = 0.03f, float spinDegPerSecond = 0f,
            float startAngle = 0f, bool billboard = false)
        {
            Transform quad = SpawnTexturedQuad(null, objectName, texName, additive, color,
                Vector3.zero, worldRot, startScale, endScale, duration, fadeIn,
                spinDegPerSecond, startAngle, billboard);
            if (quad != null) quad.position = worldPos;
        }

        /// <summary>
        /// Bare textured child quad without its own runner. Used inside VFX groups whose
        /// runner drives the parent transform; the shared material is not owned here.
        /// </summary>
        private static void CreateTexturedChildQuad(Transform parent, string objectName,
            Material material, Vector3 localPos, float scale, float startAngle,
            float spinDegPerSecond)
        {
            GameObject quad = CreateMeshObject(objectName, PrimitiveType.Quad);
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localRotation = Quaternion.Euler(0f, 0f, startAngle);
            quad.transform.localScale = new Vector3(scale, scale, 1f);

            MeshRenderer renderer = PrepareRenderer(quad);
            if (renderer != null) renderer.sharedMaterial = material;

            if (Mathf.Abs(spinDegPerSecond) > 0.01f)
            {
                VfxSpin spin = quad.AddComponent<VfxSpin>();
                spin.Initialize(spinDegPerSecond, Vector3.forward);
            }
        }

        // ------------------------------------------------------------------
        // Hit sparks
        // ------------------------------------------------------------------

        public static void SpawnHitSpark(Vector3 pos, Color color, int count = 10)
        {
            int burstCount = Mathf.Clamp(count, 1, 80);

            GameObject go = new GameObject("VFX_HitSpark");
            go.transform.position = pos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.25f;
            main.loop = false;
            main.playOnAwake = false;
            // HitStop(타임 스케일 0) 중에도 불티가 즉시, 굼뜨지 않게 터진다.
            main.useUnscaledTime = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.10f, 0.26f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.0f, 9.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.62f), color);
            main.gravityModifier = 0.9f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = burstCount + 8;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)burstCount)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.07f;
            shape.radiusThickness = 1f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            // Stretched streaks read as motion-blurred sparks instead of round dots.
            ConfigureSparkRenderer(go, true, 0.09f, 1.8f, "spark_05");

            // Crisp anime star flash: hot-white star art plus a soft flare halo.
            SpawnTexturedQuad(go.transform, "StarFlash", "star_08", true, Color.white,
                Vector3.zero, Quaternion.identity, 0.55f, 1.30f, 0.15f, 0.02f, 150f, 0f, true);
            SpawnTexturedQuad(go.transform, "FlareHalo", "flare_01", true,
                Color.Lerp(color, Color.white, 0.45f), Vector3.zero, Quaternion.identity,
                0.35f, 0.95f, 0.18f, 0.02f, 0f, 0f, true);

            // Fast hot-white inner core so the impact pops even in a dark neon alley.
            AddHotFlashCore(go.transform, color, burstCount, "flare_01");
            AddFlashLight(go, color, 4.4f, 3.2f, 0.14f);

            ps.Play(true);
            Object.Destroy(go, 0.55f);
        }

        // ------------------------------------------------------------------
        // Heal burst
        // ------------------------------------------------------------------

        public static void SpawnHealBurst(Vector3 pos)
        {
            GameObject go = new GameObject("VFX_HealBurst");
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            Color leafGreen = NyangrakColors.HealGreen;
            Color warmGold = new Color(1f, 0.86f, 0.25f);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.55f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.19f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(leafGreen, warmGold);
            main.gravityModifier = -0.09f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)26),
                new ParticleSystem.Burst(0.22f, (short)10)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.28f;
            shape.radiusThickness = 0.6f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetGrowCurve());

            ConfigureParticleRenderer(go, true, "star_04");

            // Soft green-gold healing glyph blooming on the ground.
            SpawnTexturedQuad(go.transform, "HealGlyph", "magic_02", true,
                Color.Lerp(leafGreen, warmGold, 0.45f), Vector3.zero, Quaternion.identity,
                0.45f, 2.30f, 0.85f, 0.05f, 55f, 0f, false);

            // Bright flash pop layered over the rising sparkles.
            SpawnTexturedQuad(go.transform, "HealFlash", "light_01", true, Color.white,
                Vector3.zero, Quaternion.identity, 0.70f, 1.55f, 0.30f, 0.02f, 0f, 0f, true);

            AddFlashLight(go, leafGreen, 2.4f, 3.2f);

            ps.Play(true);
            Object.Destroy(go, 1.4f);
        }

        // ------------------------------------------------------------------
        // Dust puff
        // ------------------------------------------------------------------

        public static void SpawnDustPuff(Vector3 pos, Color? color = null)
        {
            Color dustColor = color ?? new Color(0.76f, 0.71f, 0.61f, 0.55f);
            if (dustColor.a <= 0.001f) dustColor.a = 0.55f;
            SpawnDustPuffInternal(pos, dustColor, "smoke_04", true);
        }

        private static void SpawnDustPuffInternal(Vector3 pos, Color dustColor, string texName,
            bool includeGrit)
        {
            GameObject go = new GameObject("VFX_DustPuff");
            go.transform.position = pos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.3f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = dustColor;
            main.gravityModifier = -0.03f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 32;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)11)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.22f;
            shape.radiusThickness = 0.8f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetGrowCurve());

            ConfigureParticleRenderer(go, false, texName);

            if (includeGrit)
            {
                // Fine brick grit that arcs out of the cartoon cloud.
                GameObject gritGo = new GameObject("DustGrit");
                gritGo.transform.SetParent(go.transform, false);

                ParticleSystem grit = gritGo.AddComponent<ParticleSystem>();
                grit.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                ParticleSystem.MainModule gritMain = grit.main;
                gritMain.duration = 0.22f;
                gritMain.loop = false;
                gritMain.playOnAwake = false;
                gritMain.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.60f);
                gritMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.6f);
                gritMain.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
                gritMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                gritMain.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.62f, 0.55f, 0.46f, 0.85f), new Color(0.84f, 0.78f, 0.68f, 0.70f));
                gritMain.gravityModifier = 1.25f;
                gritMain.simulationSpace = ParticleSystemSimulationSpace.World;
                gritMain.maxParticles = 24;
                gritMain.stopAction = ParticleSystemStopAction.None;

                ParticleSystem.EmissionModule gritEmission = grit.emission;
                gritEmission.enabled = true;
                gritEmission.rateOverTime = 0f;
                gritEmission.SetBursts(new ParticleSystem.Burst[]
                {
                    new ParticleSystem.Burst(0f, (short)9)
                });

                ParticleSystem.ShapeModule gritShape = grit.shape;
                gritShape.enabled = true;
                gritShape.shapeType = ParticleSystemShapeType.Sphere;
                gritShape.radius = 0.20f;
                gritShape.radiusThickness = 0.9f;

                ParticleSystem.ColorOverLifetimeModule gritColor = grit.colorOverLifetime;
                gritColor.enabled = true;
                gritColor.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

                ParticleSystem.SizeOverLifetimeModule gritSize = grit.sizeOverLifetime;
                gritSize.enabled = true;
                gritSize.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

                ConfigureParticleRenderer(gritGo, false, "dirt_01");
                grit.Play(true);
            }

            ps.Play(true);
            Object.Destroy(go, 1.15f);
        }

        // ------------------------------------------------------------------
        // Claw / Pollock Slash Arc VFX
        // ------------------------------------------------------------------

        public static void SpawnSlashArc(Vector3 worldPos, Quaternion worldRot, Color color, float radius = 1.25f, float tiltZ = 0f, int clawCount = 3)
        {
            GameObject root = new GameObject("VFX_SlashArc");
            root.transform.position = worldPos;
            root.transform.rotation = worldRot * Quaternion.Euler(0f, 0f, tiltZ);

            // Dual layer: a wide saturated glow trail wrapped around a crisp white core.
            Material outerMaterial = CreateTransparentMaterial(Color.white, true, null);
            Material coreMaterial = CreateTransparentMaterial(Color.white, true, null);

            int lines = Mathf.Clamp(clawCount, 1, 3);
            const int segments = 18;

            LineRenderer[] outerLayer = new LineRenderer[lines];
            LineRenderer[] coreLayer = new LineRenderer[lines];
            Vector3[][] outerPoints = new Vector3[lines][];
            Vector3[][] corePoints = new Vector3[lines][];
            float[] outerWidths = new float[lines];
            float[] coreWidths = new float[lines];

            for (int c = 0; c < lines; c++)
            {
                float spread = c - (lines - 1) * 0.5f;
                float offsetY = spread * 0.13f;
                float r = radius * (1f - Mathf.Abs(spread) * 0.08f);

                Vector3[] points = new Vector3[segments];
                for (int i = 0; i < segments; i++)
                {
                    float u = i / (float)(segments - 1);
                    float angle = Mathf.Lerp(-74f, 74f, u) * Mathf.Deg2Rad;
                    points[i] = new Vector3(Mathf.Sin(angle) * r, offsetY, Mathf.Cos(angle) * r * 0.85f);
                }

                float outerWidth = (lines == 1 ? 0.30f : 0.15f) * Mathf.Max(0.6f, radius);
                float coreWidth = outerWidth * 0.34f;

                outerPoints[c] = points;
                corePoints[c] = InsetPoints(points, 0.982f);
                outerWidths[c] = outerWidth;
                coreWidths[c] = coreWidth;

                outerLayer[c] = CreateArcLine(root.transform, $"SlashGlow_{c}", outerMaterial,
                    points, outerWidth, Color.Lerp(color, Color.white, 0.25f));
                coreLayer[c] = CreateArcLine(root.transform, $"SlashCore_{c}", coreMaterial,
                    corePoints[c], coreWidth, Color.white);
            }

            // High-res stylized slash artwork sweeping through the same swing plane.
            string slashTexture = clawCount % 3 == 1 ? "slash_01"
                : clawCount % 3 == 2 ? "slash_02"
                : "slash_03";

            Color slashTint = Color.Lerp(color, Color.white, 0.30f);
            Material slashMaterial = CreateInstanceTexturedMaterial(slashTexture, true, slashTint);

            GameObject slashQuad = CreateMeshObject("SlashSprite", PrimitiveType.Quad);
            slashQuad.transform.SetParent(root.transform, false);
            slashQuad.transform.localPosition = new Vector3(0f, 0f, radius * 0.30f);
            slashQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            slashQuad.transform.localScale = Vector3.one * (radius * 2.2f);

            MeshRenderer slashRenderer = PrepareRenderer(slashQuad);
            if (slashRenderer != null) slashRenderer.sharedMaterial = slashMaterial;

            VfxSlashSpriteRunner slashRunner = slashQuad.AddComponent<VfxSlashSpriteRunner>();
            slashRunner.Initialize(slashMaterial, slashTint, radius * 2.2f,
                0.55f, 1.15f, -40f, 55f, 0.20f);

            AddFlashLight(root, color, 2.8f, 2.6f, 0.2f);

            SlashArcRunner runner = root.AddComponent<SlashArcRunner>();
            runner.Init(outerLayer, coreLayer, outerPoints, corePoints, outerMaterial, coreMaterial,
                color, 0.20f, segments, outerWidths, coreWidths);
        }

        // ------------------------------------------------------------------
        // Ground shockwave
        // ------------------------------------------------------------------

        public static void SpawnShockwaveRing(Vector3 pos, Color color, float maxRadius = 2.5f)
        {
            float radius = Mathf.Clamp(maxRadius, 0.1f, 50f);

            GameObject go = CreateMeshObject("VFX_ShockwaveRing", PrimitiveType.Quad);
            go.transform.position = pos + Vector3.up * 0.05f;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            MeshRenderer meshRenderer = PrepareRenderer(go);

            Material material = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("circle_05", GetRingTexture()));
            SetMaterialColor(material, color);

            if (meshRenderer != null) meshRenderer.sharedMaterial = material;

            VfxShockwaveRing ring = go.AddComponent<VfxShockwaveRing>();
            ring.Initialize(meshRenderer, material, color, 0.55f, radius, 45f);

            // Ground flash so slams and parries actually light up the alley floor.
            AddFlashLight(go, color, 3.6f, Mathf.Max(3f, radius * 2.2f), 0.22f);

            // Inner echo: smaller, faster and hotter, giving the wave a luminous core.
            SpawnShockwaveEcho(pos, color, radius * 0.62f, 0.32f);

            // Low radial dust burst hugging the ground so the wave disturbs alley grit.
            SpawnGroundDustBurst(pos, color, radius);
        }

        private static void SpawnShockwaveEcho(Vector3 pos, Color color, float maxRadius, float duration)
        {
            GameObject echo = CreateMeshObject("VFX_ShockwaveEcho", PrimitiveType.Quad);
            echo.transform.position = pos + Vector3.up * 0.065f;
            echo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            MeshRenderer echoRenderer = PrepareRenderer(echo);

            Color hot = Color.Lerp(color, Color.white, 0.62f);
            Material echoMaterial = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("twirl_02", GetRingTexture()));
            SetMaterialColor(echoMaterial, hot);
            if (echoRenderer != null) echoRenderer.sharedMaterial = echoMaterial;

            VfxShockwaveRing echoRunner = echo.AddComponent<VfxShockwaveRing>();
            echoRunner.Initialize(echoRenderer, echoMaterial, hot, duration,
                Mathf.Clamp(maxRadius, 0.2f, 50f), 260f);
        }

        /// <summary>Flat radial dust kicked outward along the ground plane.</summary>
        private static void SpawnGroundDustBurst(Vector3 pos, Color color, float radius)
        {
            GameObject go = new GameObject("VFX_GroundDustBurst");
            go.transform.position = pos + Vector3.up * 0.08f;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            Color dustTint = new Color(
                Mathf.Clamp01(color.r * 0.55f + 0.32f),
                Mathf.Clamp01(color.g * 0.55f + 0.30f),
                Mathf.Clamp01(color.b * 0.55f + 0.28f),
                0.32f);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.20f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = dustTint;
            main.gravityModifier = -0.02f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 20;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)12)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Max(0.15f, radius * 0.55f);
            shape.radiusThickness = 0f;
            shape.scale = new Vector3(1f, 0.10f, 1f);

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetGrowCurve());

            ConfigureParticleRenderer(go, false, "smoke_07");
            ps.Play(true);
            Object.Destroy(go, 1.2f);
        }

        // ------------------------------------------------------------------
        // Fast impact burst ring
        // ------------------------------------------------------------------

        public static void SpawnHitRing(Vector3 pos, Color color, float maxRadius = 1.6f)
        {
            GameObject go = CreateMeshObject("VFX_HitRing", PrimitiveType.Quad);
            go.transform.position = pos;

            MeshRenderer meshRenderer = PrepareRenderer(go);

            Material material = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("circle_02", GetRingTexture()));
            SetMaterialColor(material, color);
            if (meshRenderer != null) meshRenderer.sharedMaterial = material;

            VfxImpactRingRunner runner = go.AddComponent<VfxImpactRingRunner>();
            runner.Initialize(meshRenderer, material, color, 0.22f, Mathf.Clamp(maxRadius, 0.2f, 50f));

            // Anime impact burst: a fast-rotating star wrapped around a hot flare core.
            // Spawned unparented so the ring runner's expanding scale does not compound.
            SpawnWorldTexturedQuad("ImpactStar", "star_08", true,
                Color.Lerp(color, Color.white, 0.35f), pos, Quaternion.identity,
                0.30f, maxRadius * 1.85f, 0.26f, 0.01f, 320f, 0f, true);

            SpawnWorldTexturedQuad("ImpactFlare", "flare_01", true, Color.white,
                pos, Quaternion.identity, 0.18f, maxRadius * 1.25f, 0.16f, 0.01f, 0f, 0f, true);
        }

        // ------------------------------------------------------------------
        // Impact flash cross (타격 접점 십자 섬광)
        // ------------------------------------------------------------------

        /// <summary>
        /// 타격 접점에 폭발하는 초크런치 만화식 십자 섬광. 모든 레이어는 0.09~0.12s의 초단수명이며,
        /// VfxTexturedQuadRunner가 unscaledDeltaTime으로 구동되므로 HitStop(타임 스케일 0) 중에도
        /// 얼어붙지 않고 날카롭게 번쩍인다.
        /// </summary>
        /// <param name="pos">타격 접점 월드 좌표.</param>
        /// <param name="color">타격 테마 색상(플레어·슬래시 레이어에 블렌딩).</param>
        /// <param name="scale">전체 섬광 크기 배율.</param>
        public static void SpawnImpactFlashCross(Vector3 pos, Color color, float scale = 1.2f)
        {
            float s = Mathf.Clamp(scale, 0.2f, 12f);
            if (color.a <= 0.01f) color.a = 1f;

            // 레이어 1 — 백열 화이트 플래시 스타: 접점을 즉시 찢는 임팩트 코어.
            SpawnWorldTexturedQuad("ImpactFlashStar", "star_08", true, Color.white,
                pos, Quaternion.identity,
                0.38f * s, 1.45f * s, 0.095f, 0.005f, 280f, 0f, true);

            // 레이어 2 — 타격 색조가 감도는 비비드 플레어 버스트.
            SpawnWorldTexturedQuad("ImpactFlashFlare", "flare_01", true,
                Color.Lerp(color, Color.white, 0.35f), pos, Quaternion.identity,
                0.25f * s, 1.15f * s, 0.12f, 0.005f, 0f, 0f, true);

            // 레이어 3 — 대각선 크로스 슬래시 스파크: 빌보드 회전에 실어 화면 좌표 ±45°로 고정.
            Color slashTint = Color.Lerp(color, Color.white, 0.55f);
            SpawnWorldTexturedQuad("ImpactFlashSlashA", "slash_01", true, slashTint,
                pos, Quaternion.identity,
                0.55f * s, 1.05f * s, 0.10f, 0.005f, 0f, 45f, true);
            SpawnWorldTexturedQuad("ImpactFlashSlashB", "slash_01", true, slashTint,
                pos, Quaternion.identity,
                0.55f * s, 1.05f * s, 0.10f, 0.005f, 0f, -45f, true);
        }

        // ------------------------------------------------------------------
        // Kung Fu chi wave (장풍)
        // ------------------------------------------------------------------

        /// <summary>
        /// 수직 에너지 링 3장이 전방으로 퍼져 나가는 쿵푸 장풍 연출.
        /// </summary>
        public static void SpawnChiWave(Vector3 origin, Vector3 forward, Color color, float range = 4.5f)
        {
            Vector3 direction = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            float travelRange = Mathf.Clamp(range, 0.5f, 30f);
            if (color.a <= 0.01f) color.a = 1f;

            // 정수직 방향에서 LookRotation의 up 벡터가 평행해지지 않도록 보정한다.
            Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.999f
                ? Vector3.forward
                : Vector3.up;

            GameObject root = new GameObject("VFX_ChiWave");
            root.transform.position = origin;
            root.transform.rotation = Quaternion.LookRotation(direction, up);

            const int ringCount = 3;
            const float duration = 0.34f;
            Transform[] rings = new Transform[ringCount];
            Material[][] layeredMaterials = new Material[ringCount][];
            float[] delays = new float[ringCount];

            for (int i = 0; i < ringCount; i++)
            {
                GameObject ring = new GameObject($"ChiRing_{i}");
                ring.transform.SetParent(root.transform, false);
                ring.transform.localPosition = Vector3.zero;
                ring.transform.localRotation = Quaternion.identity;
                ring.transform.localScale = new Vector3(0.55f, 0.55f, 1f);

                // Leading wave wears the sacred-circle art; trailing rings the plain chi ring.
                bool leading = i == ringCount - 1;
                Material coreMaterial = CreateInstanceTexturedMaterial(
                    leading ? "magic_04" : "circle_03", true, color);
                Material spinMaterial = CreateInstanceTexturedMaterial(
                    "twirl_01", true, Color.Lerp(color, Color.white, 0.45f));

                CreateTexturedChildQuad(ring.transform, "ChiCore", coreMaterial,
                    Vector3.zero, 1f, 0f, 0f);
                CreateTexturedChildQuad(ring.transform, "ChiTwirl", spinMaterial,
                    new Vector3(0f, 0f, -0.01f), 0.72f, 0f, i % 2 == 0 ? -230f : 230f);

                rings[i] = ring.transform;
                layeredMaterials[i] = new[] { coreMaterial, spinMaterial };
                delays[i] = i * 0.055f;
            }

            // Trailing chi embers riding behind the leading ring.
            GameObject trailGo = new GameObject("ChiTrail");
            trailGo.transform.SetParent(root.transform, false);
            trailGo.transform.localPosition = Vector3.zero;

            ParticleSystem trail = trailGo.AddComponent<ParticleSystem>();
            trail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule trailMain = trail.main;
            trailMain.duration = duration;
            trailMain.loop = false;
            trailMain.playOnAwake = false;
            trailMain.useUnscaledTime = true;
            trailMain.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.30f);
            trailMain.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
            trailMain.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.26f);
            trailMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            trailMain.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.5f), color);
            trailMain.gravityModifier = 0f;
            trailMain.simulationSpace = ParticleSystemSimulationSpace.World;
            trailMain.maxParticles = 60;
            trailMain.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule trailEmission = trail.emission;
            trailEmission.enabled = true;
            trailEmission.rateOverTime = 0f;
            trailEmission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)6, (short)10, 6, 0.05f)
            });

            ParticleSystem.ShapeModule trailShape = trail.shape;
            trailShape.enabled = true;
            trailShape.shapeType = ParticleSystemShapeType.Cone;
            trailShape.angle = 34f;
            trailShape.radius = 0.35f;
            trailShape.radiusThickness = 0.4f;
            trailShape.rotation = new Vector3(0f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule trailColor = trail.colorOverLifetime;
            trailColor.enabled = true;
            trailColor.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule trailSize = trail.sizeOverLifetime;
            trailSize.enabled = true;
            trailSize.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureSparkRenderer(trailGo, true, 0.05f, 1.5f, "flame_03");
            trail.Play(true);

            VfxChiWaveRunner runner = root.AddComponent<VfxChiWaveRunner>();
            runner.Initialize(rings, layeredMaterials, color, travelRange, duration, delays,
                trailGo.transform);

            // 트레일 불티(마지막 버스트 0.25s + 최대 수명 0.30s)까지 루트를 유지한다.
            runner.SetParticleFinish(0.55f);

            SpawnHitSpark(origin, color, 12);
        }

        // ------------------------------------------------------------------
        // Kung Fu parry aura (태극 반격)
        // ------------------------------------------------------------------

        /// <summary>
        /// 몸을 감싸며 반대 방향으로 회전하는 두 장의 링 오라. 반격 성공/발동 순간에 사용.
        /// </summary>
        public static void SpawnParryAura(Vector3 pos, Color color, float duration = 0.65f)
        {
            float life = Mathf.Clamp(duration, 0.15f, 4f);
            if (color.a <= 0.01f) color.a = 1f;

            GameObject root = new GameObject("VFX_ParryAura");
            root.transform.position = pos + Vector3.up * 0.95f;

            // 발밑의 태극 성문(magic_04) + 허리 높이에서 기울어 선회하는 옥빛 장막(twirl_02).
            // 성문은 제자리에서 돌고, 장막은 수직 축을 중심으로 고양이를 감싸며 공전한다.
            Transform ringLow = CreateAuraRing(root.transform, "AuraRing_Low",
                new Vector3(0f, -0.82f, 0f), Quaternion.Euler(90f, 0f, 0f), color,
                "magic_04", out Material lowMaterial);

            Transform ringTilt = CreateAuraRing(root.transform, "AuraRing_Tilt",
                new Vector3(0f, 0.02f, 0.42f), Quaternion.Euler(38f, 0f, 0f), color,
                "twirl_02", out Material tiltMaterial);

            VfxParryAuraRunner runner = root.AddComponent<VfxParryAuraRunner>();
            runner.Initialize(ringLow, ringTilt, lowMaterial, tiltMaterial, color, life);

            // Subtle rising chi motes around the stance.
            GameObject motesGo = new GameObject("ParryMotes");
            motesGo.transform.SetParent(root.transform, false);

            ParticleSystem motes = motesGo.AddComponent<ParticleSystem>();
            motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule motesMain = motes.main;
            motesMain.duration = life;
            motesMain.loop = false;
            motesMain.playOnAwake = false;
            motesMain.useUnscaledTime = true;
            motesMain.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            motesMain.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.85f);
            motesMain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            motesMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            motesMain.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.55f), color);
            motesMain.gravityModifier = -0.12f;
            motesMain.simulationSpace = ParticleSystemSimulationSpace.World;
            motesMain.maxParticles = 40;
            motesMain.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule motesEmission = motes.emission;
            motesEmission.enabled = true;
            motesEmission.rateOverTime = 26f;
            motesEmission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)12)
            });

            ParticleSystem.ShapeModule motesShape = motes.shape;
            motesShape.enabled = true;
            motesShape.shapeType = ParticleSystemShapeType.Circle;
            motesShape.radius = 0.85f;
            motesShape.radiusThickness = 1f;
            motesShape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule motesColor = motes.colorOverLifetime;
            motesColor.enabled = true;
            motesColor.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule motesSize = motes.sizeOverLifetime;
            motesSize.enabled = true;
            motesSize.size = new ParticleSystem.MinMaxCurve(1f, GetGrowCurve());

            ConfigureParticleRenderer(motesGo, true, "light_02");
            motes.Play(true);

            // 링은 life에서 끝나지만 모트 잔향은 조금 더 남는다.
            runner.SetParticleFinish(life + 0.70f);
        }

        // ------------------------------------------------------------------
        // Dodge / dash afterimage
        // ------------------------------------------------------------------

        public static void SpawnAfterimage(Vector3 pos, Quaternion rot, Color color)
        {
            if (color.a <= 0.001f) color.a = 1f;

            GameObject root = new GameObject("VFX_Afterimage");
            root.transform.position = pos;
            root.transform.rotation = rot;

            Color bodyColor = color;
            bodyColor.a = Mathf.Clamp(color.a * 0.55f, 0.25f, 0.75f);

            // Additive tint so the silhouette glows instead of reading as grey plastic.
            Material bodyMaterial = CreateTransparentMaterial(bodyColor, true, null);

            // Bipedal cat silhouette: capsule torso + sphere head + two tilted ears.
            CreateSilhouettePart(PrimitiveType.Capsule, root.transform, "Torso",
                new Vector3(0f, 0.72f, 0f), Quaternion.identity,
                new Vector3(0.52f, 0.60f, 0.46f), bodyMaterial);

            CreateSilhouettePart(PrimitiveType.Sphere, root.transform, "Head",
                new Vector3(0f, 1.34f, 0.02f), Quaternion.identity,
                new Vector3(0.46f, 0.42f, 0.44f), bodyMaterial);

            CreateSilhouettePart(PrimitiveType.Capsule, root.transform, "Ear_L",
                new Vector3(-0.15f, 1.56f, 0f), Quaternion.Euler(0f, 0f, 24f),
                new Vector3(0.11f, 0.15f, 0.11f), bodyMaterial);

            CreateSilhouettePart(PrimitiveType.Capsule, root.transform, "Ear_R",
                new Vector3(0.15f, 1.56f, 0f), Quaternion.Euler(0f, 0f, -24f),
                new Vector3(0.11f, 0.15f, 0.11f), bodyMaterial);

            GameObject ring = CreateMeshObject("SpeedRing", PrimitiveType.Quad);
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            MeshRenderer ringRenderer = PrepareRenderer(ring);

            Color ringColor = color;
            ringColor.a = 0.8f;
            Material ringMaterial = CreateTransparentMaterial(Color.white, true, GetRingTexture());
            SetMaterialColor(ringMaterial, ringColor);

            if (ringRenderer != null) ringRenderer.sharedMaterial = ringMaterial;

            VfxAfterimageRunner runner = root.AddComponent<VfxAfterimageRunner>();
            runner.Initialize(bodyMaterial, bodyColor, ring.transform, ringMaterial, ringColor, 0.30f);
        }

        private static GameObject CreateSilhouettePart(PrimitiveType type, Transform parent,
            string objectName, Vector3 localPos, Quaternion localRot, Vector3 localScale,
            Material material)
        {
            GameObject part = CreateMeshObject(objectName, type);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = localRot;
            part.transform.localScale = localScale;

            MeshRenderer renderer = PrepareRenderer(part);
            if (renderer != null) renderer.sharedMaterial = material;

            return part;
        }

        // ------------------------------------------------------------------
        // Wall run / wall jump
        // ------------------------------------------------------------------

        /// <summary>Paw friction on a wall: stretched gold+cyan sparks plus a fine grit puff.</summary>
        public static void SpawnWallRunSpark(Vector3 pos, Vector3 wallNormal)
        {
            Vector3 normal = wallNormal.sqrMagnitude > 0.0001f ? wallNormal.normalized : Vector3.up;

            Color warmGold = new Color(1f, 0.82f, 0.35f);
            Color coolCyan = NyangrakColors.WallRunCyan;

            GameObject go = new GameObject("VFX_WallRunSpark");
            go.transform.position = pos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.18f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.20f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 6.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.09f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(warmGold, coolCyan);
            main.gravityModifier = 0.55f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 24;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)9),
                new ParticleSystem.Burst(0.06f, (short)5)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 46f;
            shape.radius = 0.05f;
            shape.radiusThickness = 0.4f;
            shape.rotation = SafeLookRotation(normal).eulerAngles;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureSparkRenderer(go, true, 0.06f, 1.5f, "spark_05");
            AddFlashLight(go, warmGold, 1.6f, 1.8f, 0.10f);

            ps.Play(true);
            Object.Destroy(go, 0.45f);

            SpawnWallGritSpray(pos, normal, new Color(0.66f, 0.58f, 0.48f, 0.55f));
        }

        /// <summary>Fine brick dust blown off the wall along its normal.</summary>
        private static void SpawnWallGritSpray(Vector3 pos, Vector3 normal, Color color)
        {
            GameObject go = new GameObject("VFX_WallGrit");
            go.transform.position = pos + normal * 0.05f;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.16f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            main.gravityModifier = 0.9f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 22;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)8)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 42f;
            shape.radius = 0.06f;
            shape.radiusThickness = 0.3f;
            shape.rotation = SafeLookRotation(normal).eulerAngles;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureParticleRenderer(go, false, "dirt_02");
            ps.Play(true);
            Object.Destroy(go, 0.9f);
        }

        /// <summary>Wall kick-off: wall-aligned shockwave, normal-aligned spark spray and dust.</summary>
        public static void SpawnWallJumpBurst(Vector3 pos, Vector3 wallNormal, Color color)
        {
            Vector3 normal = wallNormal.sqrMagnitude > 0.0001f ? wallNormal.normalized : Vector3.up;
            if (color.a <= 0.01f) color.a = 1f;

            GameObject root = new GameObject("VFX_WallJumpBurst");
            root.transform.position = pos + normal * 0.02f;
            root.transform.rotation = SafeLookRotation(normal);

            Material material = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("circle_03", GetRingTexture()));
            SetMaterialColor(material, color);

            Transform ring = CreateRingQuad(root.transform, "WallShockRing", Vector3.zero,
                Quaternion.identity, material, 0.35f);

            // Brief scorch kick-mark pressed onto the wall.
            SpawnWorldTexturedQuad("WallKickScorch", "scorch_01", true,
                Color.Lerp(color, new Color(0.85f, 0.72f, 0.52f), 0.45f),
                pos + normal * 0.035f, root.transform.rotation,
                0.55f, 1.75f, 0.85f, 0.04f, 25f, 0f, false);

            // Sparks pushed straight out of the wall.
            GameObject sparkGo = new GameObject("WallJumpSparks");
            sparkGo.transform.SetParent(root.transform, false);

            ParticleSystem ps = sparkGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.16f;
            main.loop = false;
            main.playOnAwake = false;
            main.useUnscaledTime = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.6f, 9.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.7f), color);
            main.gravityModifier = 0.5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 22;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)14)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.08f;
            shape.radiusThickness = 0.3f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureParticleRenderer(sparkGo, true, "star_06");
            ps.Play(true);

            AddFlashLight(root, color, 3.4f, 3.0f, 0.18f);

            VfxWallRingRunner runner = root.AddComponent<VfxWallRingRunner>();
            runner.Initialize(material, color, 0.32f, 0.35f, 2.1f, ring);

            SpawnDustPuffInternal(pos, new Color(0.74f, 0.70f, 0.62f, 0.42f), "smoke_01", false);
        }

        // ------------------------------------------------------------------
        // Skill cast / finisher impacts
        // ------------------------------------------------------------------

        /// <summary>Martial-arts aura flare: ground ring, rising chi streaks and a light pop.</summary>
        public static void SpawnSkillCastBurst(Vector3 pos, Color color, float radius = 2.2f)
        {
            float ringRadius = Mathf.Clamp(radius, 0.4f, 30f);
            if (color.a <= 0.01f) color.a = 1f;

            GameObject root = new GameObject("VFX_SkillCastBurst");
            root.transform.position = pos + Vector3.up * 0.04f;

            Material ringMaterial = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("magic_05", GetRingTexture()));
            SetMaterialColor(ringMaterial, color);

            Transform ring = CreateRingQuad(root.transform, "AuraRing", Vector3.zero,
                Quaternion.Euler(90f, 0f, 0f), ringMaterial, 0f);

            VfxSpin ringSpin = ring.gameObject.AddComponent<VfxSpin>();
            ringSpin.Initialize(90f, Vector3.forward);

            Material streakMaterial = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("trace_01", null));
            SetMaterialColor(streakMaterial, Color.Lerp(color, Color.white, 0.35f));

            const int streakCount = 5;
            LineRenderer[] streaks = new LineRenderer[streakCount];
            float[] heights = new float[streakCount];
            float[] delays = new float[streakCount];

            for (int i = 0; i < streakCount; i++)
            {
                float angle = (i / (float)streakCount) * Mathf.PI * 2f + 0.35f;
                float distance = ringRadius * (0.45f + 0.18f * (((i * 7) % 5) / 4f));

                heights[i] = 1.7f + (i % 3) * 0.45f;
                delays[i] = i * 0.03f;

                GameObject lineObj = new GameObject($"ChiStreak_{i}");
                lineObj.transform.SetParent(root.transform, false);
                lineObj.transform.localPosition = new Vector3(
                    Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);

                LineRenderer lr = lineObj.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.sharedMaterial = streakMaterial;
                lr.alignment = LineAlignment.View;
                lr.textureMode = LineTextureMode.Stretch;
                lr.startColor = Color.Lerp(color, Color.white, 0.55f);
                lr.endColor = new Color(color.r, color.g, color.b, 0f);
                lr.startWidth = 0.11f;
                lr.endWidth = 0.01f;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.SetPosition(0, Vector3.zero);
                lr.SetPosition(1, Vector3.up);

                streaks[i] = lr;
            }

            // Bright flare core at the cat's feet plus rising flame wisps.
            SpawnTexturedQuad(root.transform, "CastFlare", "flare_01", true, Color.white,
                new Vector3(0f, 0.30f, 0f), Quaternion.identity,
                0.55f, 1.9f, 0.34f, 0.02f, 0f, 0f, true);

            GameObject flameGo = new GameObject("CastFlames");
            flameGo.transform.SetParent(root.transform, false);

            ParticleSystem flame = flameGo.AddComponent<ParticleSystem>();
            flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule flameMain = flame.main;
            flameMain.duration = 0.4f;
            flameMain.loop = false;
            flameMain.playOnAwake = false;
            flameMain.useUnscaledTime = true;
            flameMain.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            flameMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.4f);
            flameMain.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.40f);
            flameMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            flameMain.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.55f), color);
            flameMain.gravityModifier = -0.35f;
            flameMain.simulationSpace = ParticleSystemSimulationSpace.World;
            flameMain.maxParticles = 40;
            flameMain.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule flameEmission = flame.emission;
            flameEmission.enabled = true;
            flameEmission.rateOverTime = 0f;
            flameEmission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)12),
                new ParticleSystem.Burst(0.12f, (short)8)
            });

            ParticleSystem.ShapeModule flameShape = flame.shape;
            flameShape.enabled = true;
            flameShape.shapeType = ParticleSystemShapeType.Circle;
            flameShape.radius = Mathf.Max(0.2f, ringRadius * 0.55f);
            flameShape.radiusThickness = 0.9f;
            flameShape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule flameColor = flame.colorOverLifetime;
            flameColor.enabled = true;
            flameColor.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule flameSize = flame.sizeOverLifetime;
            flameSize.enabled = true;
            flameSize.size = new ParticleSystem.MinMaxCurve(1f, GetGrowCurve());

            ConfigureParticleRenderer(flameGo, true, "flame_04");
            flame.Play(true);

            AddFlashLight(root, color, 3.8f, Mathf.Max(2.5f, ringRadius * 1.6f), 0.20f);

            VfxSkillCastRunner runner = root.AddComponent<VfxSkillCastRunner>();
            runner.Initialize(ring, ringMaterial, streaks, streakMaterial, color,
                ringRadius, 0.45f, heights, delays);

            // 불티 잔향(마지막 버스트 0.12s + 최대 수명 0.5s)까지 루트를 유지한다.
            runner.SetParticleFinish(0.62f);
        }

        /// <summary>Heavy ground slam: double rings, radial shock lines, fiery debris and a big flash.</summary>
        public static void SpawnImpactCraterFlash(Vector3 pos, Color color, float radius = 3.2f)
        {
            float impactRadius = Mathf.Clamp(radius, 0.5f, 30f);
            if (color.a <= 0.01f) color.a = 1f;

            GameObject root = new GameObject("VFX_ImpactCraterFlash");
            root.transform.position = pos + Vector3.up * 0.035f;

            Color hotColor = Color.Lerp(color, new Color(1f, 0.94f, 0.72f), 0.72f);

            Material outerMaterial = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("circle_05", GetRingTexture()));
            SetMaterialColor(outerMaterial, color);
            Material innerMaterial = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("flare_01", GetRingTexture()));
            SetMaterialColor(innerMaterial, hotColor);

            Transform outerRing = CreateRingQuad(root.transform, "CraterRing_Outer", Vector3.zero,
                Quaternion.Euler(90f, 0f, 0f), outerMaterial, 0f);
            Transform innerRing = CreateRingQuad(root.transform, "CraterRing_Inner",
                Vector3.up * 0.01f, Quaternion.Euler(90f, 0f, 0f), innerMaterial, 0f);

            Material lineMaterial = CreateTransparentMaterial(Color.white, true, null);
            SetMaterialColor(lineMaterial, Color.Lerp(color, Color.white, 0.45f));

            const int shockLineCount = 7;
            const int shockPoints = 5;
            LineRenderer[] shockLines = new LineRenderer[shockLineCount];

            for (int i = 0; i < shockLineCount; i++)
            {
                float angle = (i / (float)shockLineCount) * Mathf.PI * 2f + 0.21f;
                float length = impactRadius * (0.55f + 0.42f * (((i * 3) % 4) / 3f));
                Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 side = Vector3.Cross(Vector3.up, dir);

                GameObject lineObj = new GameObject($"ShockLine_{i}");
                lineObj.transform.SetParent(root.transform, false);

                LineRenderer lr = lineObj.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = shockPoints;
                lr.sharedMaterial = lineMaterial;
                lr.alignment = LineAlignment.View;
                lr.startColor = Color.Lerp(color, Color.white, 0.6f);
                lr.endColor = new Color(color.r, color.g, color.b, 0f);
                lr.startWidth = 0.16f;
                lr.endWidth = 0.01f;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;

                for (int k = 0; k < shockPoints; k++)
                {
                    float u = k / (float)(shockPoints - 1);
                    float jitter = (k == 0 || k == shockPoints - 1)
                        ? 0f
                        : (((i + k) % 2 == 0) ? 0.16f : -0.16f);
                    lr.SetPosition(k, dir * (length * u) + side * jitter + Vector3.up * 0.015f);
                }

                shockLines[i] = lr;
            }

            // Upward fiery debris.
            GameObject debrisGo = new GameObject("CraterDebris");
            debrisGo.transform.SetParent(root.transform, false);

            ParticleSystem debris = debrisGo.AddComponent<ParticleSystem>();
            debris.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = debris.main;
            main.duration = 0.2f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.6f, 7.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.18f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.55f), hotColor);
            main.gravityModifier = 1.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = debris.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)18),
                new ParticleSystem.Burst(0.07f, (short)8)
            });

            ParticleSystem.ShapeModule shape = debris.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 42f;
            shape.radius = 0.22f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = debris.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = debris.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureSparkRenderer(debrisGo, true, 0.06f, 1.4f, "fire_01");
            debris.Play(true);

            // Smoke shock cloud rolling outward from the crater lip.
            GameObject smokeGo = new GameObject("CraterSmoke");
            smokeGo.transform.SetParent(root.transform, false);

            ParticleSystem smoke = smokeGo.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule smokeMain = smoke.main;
            smokeMain.duration = 0.28f;
            smokeMain.loop = false;
            smokeMain.playOnAwake = false;
            smokeMain.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.46f);
            smokeMain.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
            smokeMain.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.30f);
            smokeMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            smokeMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.42f, 0.38f, 0.34f, 0.42f), new Color(0.62f, 0.57f, 0.50f, 0.32f));
            smokeMain.gravityModifier = -0.03f;
            smokeMain.simulationSpace = ParticleSystemSimulationSpace.World;
            smokeMain.maxParticles = 24;
            smokeMain.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule smokeEmission = smoke.emission;
            smokeEmission.enabled = true;
            smokeEmission.rateOverTime = 0f;
            smokeEmission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)10),
                new ParticleSystem.Burst(0.10f, (short)6)
            });

            ParticleSystem.ShapeModule smokeShape = smoke.shape;
            smokeShape.enabled = true;
            smokeShape.shapeType = ParticleSystemShapeType.Sphere;
            smokeShape.radius = Mathf.Max(0.2f, impactRadius * 0.35f);
            smokeShape.radiusThickness = 0f;
            smokeShape.scale = new Vector3(1f, 0.22f, 1f);

            ParticleSystem.ColorOverLifetimeModule smokeColor = smoke.colorOverLifetime;
            smokeColor.enabled = true;
            smokeColor.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule smokeSize = smoke.sizeOverLifetime;
            smokeSize.enabled = true;
            smokeSize.size = new ParticleSystem.MinMaxCurve(1f, GetGrowCurve());

            ConfigureParticleRenderer(smokeGo, false, "smoke_08");
            smoke.Play(true);

            // Upward flame licks that lick past the dust.
            SpawnTexturedQuad(root.transform, "CraterFlare", "flare_01", true, Color.white,
                new Vector3(0f, 0.22f, 0f), Quaternion.identity,
                0.7f, impactRadius * 1.35f, 0.30f, 0.02f, 0f, 0f, true);

            SpawnCraterScorch(pos, hotColor, impactRadius);

            AddFlashLight(root, hotColor, 6.5f, Mathf.Max(4f, impactRadius * 1.9f), 0.24f);

            VfxCraterFlashRunner runner = root.AddComponent<VfxCraterFlashRunner>();
            runner.Initialize(outerRing, innerRing, outerMaterial, innerMaterial,
                shockLines, lineMaterial, color, hotColor, impactRadius, 0.55f);
        }

        /// <summary>
        /// Scorch crater decal pressed flat on the asphalt. A dark alpha scorch plus an
        /// additive ember layer keeps it readable on dark concrete; fades over 0.85s.
        /// </summary>
        private static void SpawnCraterScorch(Vector3 pos, Color color, float radius)
        {
            GameObject root = new GameObject("VFX_CraterScorch");
            root.transform.position = pos + Vector3.up * 0.025f;
            root.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            float size = Mathf.Max(0.6f, radius * 2.1f);

            SpawnTexturedQuad(root.transform, "ScorchBase", "scorch_02", false,
                new Color(0.16f, 0.14f, 0.12f, 0.90f), Vector3.zero, Quaternion.identity,
                size * 0.72f, size, 0.85f, 0.02f, 12f, 0f, false);

            SpawnTexturedQuad(root.transform, "ScorchEmber", "scorch_03", true,
                Color.Lerp(color, new Color(1f, 0.42f, 0.10f), 0.60f),
                new Vector3(0f, 0f, -0.01f), Quaternion.identity,
                size * 0.55f, size * 0.85f, 0.85f, 0.02f, -18f, 0f, false);

            VfxTimedDestroy timer = root.AddComponent<VfxTimedDestroy>();
            timer.Initialize(0.95f);
        }

        // ------------------------------------------------------------------
        // Laser muzzle charge
        // ------------------------------------------------------------------

        /// <summary>Swirling charge rings plus forward energy spray at the cat's mouth.</summary>
        public static void SpawnLaserMuzzleFlash(Vector3 pos, Vector3 forward, Color color)
        {
            Vector3 dir = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            if (color.a <= 0.01f) color.a = 1f;

            GameObject root = new GameObject("VFX_LaserMuzzleFlash");
            root.transform.position = pos;
            root.transform.rotation = SafeLookRotation(dir);

            Material ringMaterial = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("magic_02", GetRingTexture()));
            SetMaterialColor(ringMaterial, Color.Lerp(color, Color.white, 0.35f));

            const int ringCount = 3;
            Transform[] rings = new Transform[ringCount];
            float[] ringDelays = new float[ringCount];
            float[] ringScales = new float[ringCount];
            float[] ringSpins = new float[ringCount];

            for (int i = 0; i < ringCount; i++)
            {
                rings[i] = CreateRingQuad(root.transform, $"ChargeRing_{i}",
                    new Vector3(0f, 0f, 0.06f + i * 0.02f), Quaternion.identity, ringMaterial, 0f);

                ringDelays[i] = i * 0.045f;
                ringScales[i] = 1f - i * 0.22f;
                ringSpins[i] = (i % 2 == 0) ? 1f : -1f;
            }

            GameObject sparkGo = new GameObject("MuzzleSparks");
            sparkGo.transform.SetParent(root.transform, false);

            ParticleSystem ps = sparkGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.18f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white,
                new Color(1f, 0.15f, 0.10f));
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 26;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)12),
                new ParticleSystem.Burst(0.06f, (short)8)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 22f;
            shape.radius = 0.05f;
            shape.radiusThickness = 0.25f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureSparkRenderer(sparkGo, true, 0.05f, 1.8f, "spark_04");
            ps.Play(true);

            // Blast flash art oriented straight down the beam axis.
            SpawnTexturedQuad(root.transform, "MuzzleBlast", "muzzle_05", true, Color.white,
                new Vector3(0f, 0f, 0.10f), Quaternion.identity,
                0.55f, 1.55f, 0.20f, 0.01f, 45f, 0f, false);
            SpawnTexturedQuad(root.transform, "MuzzleFlash", "muzzle_03", true,
                Color.Lerp(color, Color.white, 0.4f), new Vector3(0f, 0f, 0.14f),
                Quaternion.identity, 0.35f, 1.05f, 0.16f, 0.01f, -60f, 0f, false);

            AddFlashLight(root, color, 5.2f, 2.8f, 0.18f);

            VfxLaserMuzzleRunner runner = root.AddComponent<VfxLaserMuzzleRunner>();
            runner.Initialize(rings, ringMaterial, color, 0.25f, ringDelays, ringScales, ringSpins);
        }

        // ------------------------------------------------------------------
        // Anime speed lines
        // ------------------------------------------------------------------

        /// <summary>Short additive wind lines rushing backwards past the cat silhouette.</summary>
        public static void SpawnSpeedLinesBurst(Vector3 pos, Vector3 forward, Color color, int count = 8)
        {
            Vector3 dir = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            int lineCount = Mathf.Clamp(count, 1, 24);
            if (color.a <= 0.01f) color.a = 1f;

            GameObject root = new GameObject("VFX_SpeedLines");
            root.transform.position = pos;
            root.transform.rotation = SafeLookRotation(dir);

            Material material = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("trace_05", null));
            SetMaterialColor(material, Color.Lerp(color, Color.white, 0.5f));

            Material altMaterial = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture("trace_06", null));
            SetMaterialColor(altMaterial, Color.Lerp(color, Color.white, 0.35f));

            LineRenderer[] lines = new LineRenderer[lineCount];
            float[] lengths = new float[lineCount];

            for (int i = 0; i < lineCount; i++)
            {
                float angle = (i / (float)lineCount) * Mathf.PI * 2f;
                float radius = 0.34f + 0.22f * (((i * 5) % 4) / 3f);
                float height = 0.45f + 0.85f * (((i * 3) % 5) / 4f);

                GameObject lineObj = new GameObject($"SpeedLine_{i}");
                lineObj.transform.SetParent(root.transform, false);
                lineObj.transform.localPosition = new Vector3(
                    Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);

                lengths[i] = 0.9f + 0.7f * (((i * 7) % 5) / 4f);

                LineRenderer lr = lineObj.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.sharedMaterial = i % 2 == 0 ? material : altMaterial;
                lr.alignment = LineAlignment.View;
                lr.textureMode = LineTextureMode.Stretch;
                lr.startColor = Color.Lerp(color, Color.white, 0.65f);
                lr.endColor = new Color(color.r, color.g, color.b, 0f);
                lr.startWidth = 0.05f;
                lr.endWidth = 0.005f;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.SetPosition(0, new Vector3(0f, 0f, 0.25f));
                lr.SetPosition(1, new Vector3(0f, 0f, 0.25f - lengths[i]));

                lines[i] = lr;
            }

            VfxSpeedLinesRunner runner = root.AddComponent<VfxSpeedLinesRunner>();
            runner.Initialize(lines, material, color, 0.22f, lengths, altMaterial);
        }

        // ------------------------------------------------------------------
        // Directional hit burst
        // ------------------------------------------------------------------

        /// <summary>Cone burst of stretched sparks sprayed along the hit direction.</summary>
        public static void SpawnHitBurstDirectional(Vector3 pos, Vector3 hitDir, Color color, int count = 14)
        {
            Vector3 dir = hitDir.sqrMagnitude > 0.0001f ? hitDir.normalized : Vector3.up;
            int burstCount = Mathf.Clamp(count, 1, 80);
            if (color.a <= 0.01f) color.a = 1f;

            GameObject go = new GameObject("VFX_HitBurstDirectional");
            go.transform.position = pos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.playOnAwake = false;
            // HitStop 중에도 방향성 불티가 즉시 뿜어져 나온다.
            main.useUnscaledTime = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.30f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.13f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.7f), color);
            main.gravityModifier = 0.65f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = burstCount + 6;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)burstCount)
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 30f;
            shape.radius = 0.06f;
            shape.radiusThickness = 0.3f;
            shape.rotation = SafeLookRotation(dir).eulerAngles;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureSparkRenderer(go, true, 0.09f, 1.7f, "spark_06");

            // Secondary twinkling embers scattered along the hit direction.
            GameObject emberGo = new GameObject("EmberTwinkle");
            emberGo.transform.SetParent(go.transform, false);

            ParticleSystem embers = emberGo.AddComponent<ParticleSystem>();
            embers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule emberMain = embers.main;
            emberMain.duration = 0.2f;
            emberMain.loop = false;
            emberMain.playOnAwake = false;
            // 본체와 마찬가지로 HitStop 중에도 불티가 멈추지 않는다.
            emberMain.useUnscaledTime = true;
            emberMain.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.42f);
            emberMain.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 4.2f);
            emberMain.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.20f);
            emberMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            emberMain.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.8f), color);
            emberMain.gravityModifier = 0.35f;
            emberMain.simulationSpace = ParticleSystemSimulationSpace.World;
            emberMain.maxParticles = 18;
            emberMain.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emberEmission = embers.emission;
            emberEmission.enabled = true;
            emberEmission.rateOverTime = 0f;
            emberEmission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)7)
            });

            ParticleSystem.ShapeModule emberShape = embers.shape;
            emberShape.enabled = true;
            emberShape.shapeType = ParticleSystemShapeType.Cone;
            emberShape.angle = 34f;
            emberShape.radius = 0.07f;
            emberShape.radiusThickness = 0.4f;
            emberShape.rotation = SafeLookRotation(dir).eulerAngles;

            ParticleSystem.ColorOverLifetimeModule emberColor = embers.colorOverLifetime;
            emberColor.enabled = true;
            emberColor.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule emberSize = embers.sizeOverLifetime;
            emberSize.enabled = true;
            emberSize.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureParticleRenderer(emberGo, true, "star_06");
            embers.Play(true);

            AddFlashLight(go, color, 4.6f, 3.4f, 0.18f);

            ps.Play(true);
            Object.Destroy(go, 0.45f);
        }

        // ------------------------------------------------------------------
        // Enemy / boss attack telegraph flash
        // ------------------------------------------------------------------

        public static void SpawnTelegraphFlash(Vector3 pos, Color color)
        {
            GameObject root = new GameObject("VFX_TelegraphFlash");
            root.transform.position = pos + Vector3.up * 0.05f;

            Camera cam = Camera.main;
            if (cam != null) root.transform.rotation = cam.transform.rotation;

            Material material = CreateTransparentMaterial(Color.white, true, null);
            SetMaterialColor(material, color);

            // Rotating star glint behind the cross so the warning reads instantly.
            SpawnTexturedQuad(root.transform, "WarningGlint", "star_09", true,
                Color.Lerp(color, Color.white, 0.2f), new Vector3(0f, 0f, 0.03f),
                Quaternion.identity, 1.55f, 2.05f, 0.30f, 0.02f, 220f, 0f, false);

            LineRenderer[] lines = new LineRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject lineObj = new GameObject($"Cross_{i}");
                lineObj.transform.SetParent(root.transform, false);

                LineRenderer lr = lineObj.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.sharedMaterial = material;
                lr.startWidth = 0.055f;
                lr.endWidth = 0.055f;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.startColor = color;
                lr.endColor = new Color(color.r, color.g, color.b, 0.4f);

                float angle = i == 0 ? 45f : -45f;
                Quaternion lineRot = Quaternion.Euler(0f, 0f, angle);
                lr.SetPosition(0, lineRot * new Vector3(0f, -0.26f, 0f));
                lr.SetPosition(1, lineRot * new Vector3(0f, 0.26f, 0f));
                lines[i] = lr;
            }

            Light pulse = root.AddComponent<Light>();
            pulse.type = LightType.Point;
            pulse.color = color;
            pulse.intensity = 4.2f;
            pulse.range = 2.4f;
            pulse.shadows = LightShadows.None;

            VfxTelegraphFlashRunner runner = root.AddComponent<VfxTelegraphFlashRunner>();
            runner.Initialize(lines, material, color, pulse, 0.3f);

            SpawnFloatingText(pos + Vector3.up * 0.42f, "!",
                Color.Lerp(color, Color.white, 0.15f), 1.45f);
        }

        // ------------------------------------------------------------------
        // Signature web-asset VFX (claw tear / fire vortex / summon glyph)
        // ------------------------------------------------------------------

        /// <summary>
        /// Spawns an elastic sweeping slash-art quad that owns (and destroys) its material.
        /// The sweep runs in the quad's own plane from <paramref name="fromAngle"/> to
        /// <paramref name="toAngle"/>.
        /// </summary>
        private static void SpawnSlashArt(Transform parent, string objectName, string texName,
            Color color, Vector3 localPos, float size, float startMul, float endMul,
            float fromAngle, float toAngle, float duration)
        {
            GameObject quad = CreateMeshObject(objectName, PrimitiveType.Quad);
            if (parent != null) quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localScale = Vector3.one * size;

            MeshRenderer renderer = PrepareRenderer(quad);

            Material material = CreateInstanceTexturedMaterial(texName, true, color);
            if (renderer != null) renderer.sharedMaterial = material;

            VfxSlashSpriteRunner runner = quad.AddComponent<VfxSlashSpriteRunner>();
            runner.Initialize(material, color, size, startMul, endMul, fromAngle, toAngle,
                duration);
        }

        /// <summary>
        /// High-impact cat claw tear: layered scratch + slash artwork flashing across the
        /// target with a quick elastic expand, a spark burst and a flash light.
        /// </summary>
        public static void SpawnClawSlash(Vector3 pos, Quaternion rot, Color color,
            float scale = 1.9f, float tiltZ = 0f)
        {
            float size = Mathf.Clamp(scale, 0.2f, 12f);
            if (color.a <= 0.01f) color.a = 1f;

            GameObject root = new GameObject("VFX_ClawSlash");
            root.transform.position = pos;
            root.transform.rotation = rot * Quaternion.Euler(0f, 0f, tiltZ);

            // Wide saturated claw tear plus a crisp white slash core on top of it.
            SpawnSlashArt(root.transform, "ClawScratch", "scratch_01",
                Color.Lerp(color, Color.white, 0.20f), new Vector3(0f, 0f, 0.01f),
                size, 0.65f, 1.25f, -6f, 9f, 0.22f);

            SpawnSlashArt(root.transform, "ClawSlashCore", "slash_04", Color.white,
                Vector3.zero, size * 0.92f, 0.72f, 1.10f, 6f, -5f, 0.20f);

            VfxTimedDestroy timer = root.AddComponent<VfxTimedDestroy>();
            timer.Initialize(0.34f);

            SpawnHitSpark(pos, color, 10);
            AddFlashLight(root, color, 3.2f, 2.6f, 0.14f);
        }

        /// <summary>
        /// Swirling martial-arts tornado aura: counter-rotating ground art plus rising
        /// orbital flames. Drives 용권 선풍각 and 냥떼 습격.
        /// </summary>
        public static void SpawnFireVortex(Vector3 pos, Color color, float radius = 3.0f,
            float duration = 0.55f)
        {
            float vortexRadius = Mathf.Clamp(radius, 0.4f, 20f);
            float life = Mathf.Clamp(duration, 0.15f, 4f);
            if (color.a <= 0.01f) color.a = 1f;

            Color fireTint = Color.Lerp(color, new Color(1f, 0.52f, 0.14f), 0.55f);

            GameObject root = new GameObject("VFX_FireVortex");
            root.transform.position = pos + Vector3.up * 0.06f;

            SpawnTexturedQuad(root.transform, "VortexTwirl", "twirl_03", true, fireTint,
                Vector3.zero, Quaternion.Euler(90f, 0f, 0f),
                vortexRadius * 1.55f, vortexRadius * 2.15f, life, 0.05f, 330f, 0f, false);

            SpawnTexturedQuad(root.transform, "VortexRune", "magic_03", true, color,
                new Vector3(0f, 0.01f, 0f), Quaternion.Euler(90f, 0f, 0f),
                vortexRadius * 1.25f, vortexRadius * 1.85f, life, 0.05f, -230f, 0f, false);

            // Rising orbital flames that wrap the cat like a cyclone.
            GameObject flameGo = new GameObject("VortexFlames");
            flameGo.transform.SetParent(root.transform, false);

            ParticleSystem flame = flameGo.AddComponent<ParticleSystem>();
            flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule flameMain = flame.main;
            flameMain.duration = life;
            flameMain.loop = false;
            flameMain.playOnAwake = false;
            flameMain.useUnscaledTime = true;
            flameMain.startLifetime = new ParticleSystem.MinMaxCurve(0.30f, 0.62f);
            flameMain.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.4f);
            flameMain.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.62f);
            flameMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            flameMain.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(fireTint, Color.white, 0.55f), fireTint);
            flameMain.gravityModifier = -0.55f;
            flameMain.simulationSpace = ParticleSystemSimulationSpace.World;
            flameMain.maxParticles = 90;
            flameMain.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule flameEmission = flame.emission;
            flameEmission.enabled = true;
            flameEmission.rateOverTime = 0f;
            flameEmission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)18),
                new ParticleSystem.Burst(0.12f, (short)14),
                new ParticleSystem.Burst(0.26f, (short)12)
            });

            ParticleSystem.ShapeModule flameShape = flame.shape;
            flameShape.enabled = true;
            flameShape.shapeType = ParticleSystemShapeType.Circle;
            flameShape.radius = vortexRadius * 0.55f;
            flameShape.radiusThickness = 0.9f;
            flameShape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.VelocityOverLifetimeModule flameVelocity = flame.velocityOverLifetime;
            flameVelocity.enabled = true;
            flameVelocity.space = ParticleSystemSimulationSpace.World;
            flameVelocity.orbitalY = new ParticleSystem.MinMaxCurve(5.5f);

            ParticleSystem.ColorOverLifetimeModule flameColor = flame.colorOverLifetime;
            flameColor.enabled = true;
            flameColor.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule flameSize = flame.sizeOverLifetime;
            flameSize.enabled = true;
            flameSize.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureParticleRenderer(flameGo, true, "flame_01");
            flame.Play(true);

            // Faster inner fire licks for density.
            SpawnWorldTexturedQuad("VortexCore", "fire_02", true, Color.white,
                pos + Vector3.up * 0.5f, Quaternion.identity,
                vortexRadius * 0.9f, vortexRadius * 1.3f, life * 0.6f, 0.04f, 180f, 0f, true);

            AddFlashLight(root, fireTint, 4.2f, vortexRadius * 1.7f, 0.22f);

            VfxTimedDestroy timer = root.AddComponent<VfxTimedDestroy>();
            timer.Initialize(life + 0.45f);
        }

        /// <summary>
        /// Glowing summoning glyph on the ground plus rising star motes and a smoke poof.
        /// Used for 박스 부하 고양이 spawning.
        /// </summary>
        public static void SpawnSummonCircle(Vector3 pos, Color color, float radius = 2.6f,
            float duration = 0.75f)
        {
            float circleRadius = Mathf.Clamp(radius, 0.4f, 20f);
            float life = Mathf.Clamp(duration, 0.15f, 4f);
            if (color.a <= 0.01f) color.a = 1f;

            GameObject root = new GameObject("VFX_SummonCircle");
            root.transform.position = pos + Vector3.up * 0.05f;

            SpawnTexturedQuad(root.transform, "SummonGlyph", "magic_05", true, color,
                Vector3.zero, Quaternion.Euler(90f, 0f, 0f),
                circleRadius * 0.55f, circleRadius * 2f, life, 0.05f, 150f, 0f, false);

            SpawnTexturedQuad(root.transform, "SummonRing", "circle_05", true,
                Color.Lerp(color, Color.white, 0.35f), new Vector3(0f, 0.01f, 0f),
                Quaternion.Euler(90f, 0f, 0f),
                circleRadius * 0.45f, circleRadius * 1.7f, life * 0.8f, 0.05f, -200f, 0f, false);

            // Rising star motes drifting out of the glyph.
            GameObject motesGo = new GameObject("SummonMotes");
            motesGo.transform.SetParent(root.transform, false);

            ParticleSystem motes = motesGo.AddComponent<ParticleSystem>();
            motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule motesMain = motes.main;
            motesMain.duration = life;
            motesMain.loop = false;
            motesMain.playOnAwake = false;
            motesMain.useUnscaledTime = true;
            motesMain.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            motesMain.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.6f);
            motesMain.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.26f);
            motesMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            motesMain.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.6f), color);
            motesMain.gravityModifier = -0.25f;
            motesMain.simulationSpace = ParticleSystemSimulationSpace.World;
            motesMain.maxParticles = 60;
            motesMain.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule motesEmission = motes.emission;
            motesEmission.enabled = true;
            motesEmission.rateOverTime = 0f;
            motesEmission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)16),
                new ParticleSystem.Burst(0.18f, (short)10)
            });

            ParticleSystem.ShapeModule motesShape = motes.shape;
            motesShape.enabled = true;
            motesShape.shapeType = ParticleSystemShapeType.Circle;
            motesShape.radius = circleRadius * 0.7f;
            motesShape.radiusThickness = 1f;
            motesShape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule motesColor = motes.colorOverLifetime;
            motesColor.enabled = true;
            motesColor.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule motesSize = motes.sizeOverLifetime;
            motesSize.enabled = true;
            motesSize.size = new ParticleSystem.MinMaxCurve(1f, GetGrowCurve());

            ConfigureParticleRenderer(motesGo, true, "star_04");
            motes.Play(true);

            // Poof of smoke as the ally materialises.
            SpawnDustPuffInternal(pos, new Color(0.80f, 0.76f, 0.68f, 0.38f), "smoke_01", false);

            AddFlashLight(root, color, 3.0f, circleRadius * 1.5f, 0.20f);

            VfxTimedDestroy timer = root.AddComponent<VfxTimedDestroy>();
            timer.Initialize(life + 0.35f);
        }

        // ------------------------------------------------------------------
        // Floating 3D text (Korean-safe dynamic OS font)
        // ------------------------------------------------------------------

        public static void SpawnFloatingText(Vector3 worldPos, string text, Color color)
            => SpawnFloatingText(worldPos, text, color, 1f);

        public static void SpawnFloatingText(Vector3 worldPos, string text, Color color, float scale)
        {
            Font font = GetFloatingFont();
            if (font == null || string.IsNullOrEmpty(text)) return;

            GameObject root = new GameObject("VFX_FloatingText");
            root.transform.position = worldPos;

            TextMesh shadow = CreateTextMesh(root.transform, "Shadow", font, text,
                new Color(0f, 0f, 0f, 0.55f * color.a), 50,
                new Vector3(0.018f, -0.02f, 0.02f));
            TextMesh mainText = CreateTextMesh(root.transform, "Text", font, text, color, 51, Vector3.zero);

            VfxFloatingTextAnimator animator = root.AddComponent<VfxFloatingTextAnimator>();
            animator.Initialize(mainText, shadow, color, worldPos, 0.9f, 0.9f,
                Mathf.Clamp(scale, 0.1f, 6f));
        }

        // ------------------------------------------------------------------
        // Internal helpers
        // ------------------------------------------------------------------

        internal static void SetMaterialColor(Material material, Color color)
        {
            if (material == null) return;

            if (material.HasProperty(NyangrakShaders.PropBaseColor))
                material.SetColor(NyangrakShaders.PropBaseColor, color);
            else if (material.HasProperty(NyangrakShaders.PropColor))
                material.SetColor(NyangrakShaders.PropColor, color);
            else if (material.HasProperty(NyangrakShaders.PropTintColor))
                material.SetColor(NyangrakShaders.PropTintColor, color);
        }

        private static void ConfigureParticleRenderer(GameObject go, bool additive, string texName)
        {
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr == null) return;

            psr.sharedMaterial = texName != null
                ? GetTexturedParticleMaterial(texName, additive)
                : GetParticleMaterial(additive);
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.alignment = ParticleSystemRenderSpace.View;
            psr.sortingOrder = 20;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        /// <summary>링 텍스처 쿼드 한 장을 만들어 부모 아래에 배치하고 머티리얼을 반환한다.</summary>
        private static Transform CreateAuraRing(Transform parent, string ringName, Vector3 localPos,
            Quaternion localRot, Color color, string texName, out Material material)
        {
            GameObject ring = CreateMeshObject(ringName, PrimitiveType.Quad);
            ring.transform.SetParent(parent, false);
            ring.transform.localPosition = localPos;
            ring.transform.localRotation = localRot;
            ring.transform.localScale = new Vector3(1.5f, 1.5f, 1f);

            MeshRenderer meshRenderer = PrepareRenderer(ring);

            material = CreateTransparentMaterial(Color.white, true,
                GetKenneyTexture(texName, GetRingTexture()));
            SetMaterialColor(material, color);
            if (meshRenderer != null) meshRenderer.sharedMaterial = material;

            return ring.transform;
        }

        private static void AddFlashLight(GameObject go, Color color, float intensity, float range)
            => AddFlashLight(go, color, intensity, range, 0.16f);

        private static void AddFlashLight(GameObject go, Color color, float intensity, float range,
            float duration)
        {
            Light flash = go.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = color;
            flash.intensity = intensity;
            flash.range = range;
            flash.shadows = LightShadows.None;

            VfxFlashLight fader = go.AddComponent<VfxFlashLight>();
            fader.Initialize(flash, intensity, duration);

            // Prune dead/completed lights before enforcing the concurrency cap.
            for (int i = _activeFlashLights.Count - 1; i >= 0; i--)
            {
                VfxFlashLight tracked = _activeFlashLights[i];
                if (tracked == null || tracked.IsFinished) _activeFlashLights.RemoveAt(i);
            }

            // Oldest VFX lights are recycled instead of piling up another realtime light.
            while (_activeFlashLights.Count >= MaxActiveFlashLights)
            {
                VfxFlashLight oldest = _activeFlashLights[0];
                _activeFlashLights.RemoveAt(0);
                if (oldest != null) oldest.Recycle();
            }

            _activeFlashLights.Add(fader);
        }

        /// <summary>Short-lived hot-white particle core that makes impacts read instantly.</summary>
        private static void AddHotFlashCore(Transform parent, Color color, int count, string texName)
        {
            GameObject core = new GameObject("HotCore");
            core.transform.SetParent(parent, false);

            ParticleSystem ps = core.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.12f;
            main.loop = false;
            main.playOnAwake = false;
            // HitStop 중에도 백열 코어가 즉시 터져 타격이 확실히 읽힌다.
            main.useUnscaledTime = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white,
                Color.Lerp(color, Color.white, 0.85f));
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 12;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count / 3 + 2, 3, 10))
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            shape.radiusThickness = 1f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureParticleRenderer(core, true, texName);
            ps.Play(true);
        }

        /// <summary>Velocity-stretched additive sparks: fast streaks instead of round dots.</summary>
        private static void ConfigureSparkRenderer(GameObject go, bool additive,
            float velocityScale, float lengthScale, string texName)
        {
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr == null) return;

            psr.sharedMaterial = texName != null
                ? GetTexturedParticleMaterial(texName, additive)
                : GetParticleMaterial(additive);
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = velocityScale;
            psr.lengthScale = lengthScale;
            psr.alignment = ParticleSystemRenderSpace.View;
            psr.sortingOrder = 20;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        /// <summary>Billboard quad with a ring texture, collider stripped, ready for a runner.</summary>
        private static Transform CreateRingQuad(Transform parent, string objectName, Vector3 localPos,
            Quaternion localRot, Material material, float initialScale)
        {
            GameObject quad = CreateMeshObject(objectName, PrimitiveType.Quad);
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localRotation = localRot;
            quad.transform.localScale = new Vector3(initialScale, initialScale, 1f);

            MeshRenderer renderer = PrepareRenderer(quad);
            if (renderer != null) renderer.sharedMaterial = material;

            return quad.transform;
        }

        /// <summary>LineRenderer child that follows a pre-baked point list.</summary>
        private static LineRenderer CreateArcLine(Transform parent, string objectName, Material material,
            Vector3[] points, float widthMultiplier, Color startColor)
        {
            GameObject child = new GameObject(objectName);
            child.transform.SetParent(parent, false);

            LineRenderer lr = child.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = points.Length;
            lr.sharedMaterial = material;
            lr.textureMode = LineTextureMode.Stretch;
            lr.alignment = LineAlignment.View;
            lr.startColor = startColor;
            lr.endColor = new Color(startColor.r, startColor.g, startColor.b, 0f);
            lr.startWidth = 1f;
            lr.endWidth = 0.35f;
            lr.widthCurve = GetArcWidthCurve();
            lr.widthMultiplier = widthMultiplier;
            lr.numCapVertices = 3;
            lr.numCornerVertices = 2;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;

            for (int i = 0; i < points.Length; i++) lr.SetPosition(i, points[i]);

            return lr;
        }

        private static Vector3[] InsetPoints(Vector3[] points, float factor)
        {
            Vector3[] inset = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                inset[i] = new Vector3(points[i].x * factor, points[i].y, points[i].z * factor);
            }
            return inset;
        }

        private static MeshRenderer PrepareRenderer(GameObject go)
        {
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null) return null;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        /// <summary>LookRotation that survives a direction parallel to world up.</summary>
        private static Quaternion SafeLookRotation(Vector3 forward)
        {
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            Vector3 up = Mathf.Abs(Vector3.Dot(forward.normalized, Vector3.up)) > 0.999f
                ? Vector3.forward
                : Vector3.up;
            return Quaternion.LookRotation(forward, up);
        }

        private static Gradient CreateAlphaFadeGradient()
        {
            if (_alphaFadeGradient != null) return _alphaFadeGradient;

            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.85f, 0.35f),
                    new GradientAlphaKey(0f, 1f)
                });
            _alphaFadeGradient = gradient;
            return gradient;
        }

        private static AnimationCurve GetShrinkCurve()
        {
            if (_shrinkCurve == null)
            {
                _shrinkCurve = new AnimationCurve(
                    new Keyframe(0f, 1f),
                    new Keyframe(0.45f, 0.8f),
                    new Keyframe(1f, 0.05f));
            }
            return _shrinkCurve;
        }

        private static AnimationCurve GetGrowCurve()
        {
            if (_growCurve == null)
            {
                _growCurve = new AnimationCurve(
                    new Keyframe(0f, 0.65f),
                    new Keyframe(0.55f, 1.15f),
                    new Keyframe(1f, 1.4f));
            }
            return _growCurve;
        }

        private static AnimationCurve GetArcWidthCurve()
        {
            if (_arcWidthCurve == null)
            {
                _arcWidthCurve = new AnimationCurve(
                    new Keyframe(0f, 0.05f),
                    new Keyframe(0.18f, 1f),
                    new Keyframe(0.62f, 0.85f),
                    new Keyframe(1f, 0.04f));
            }
            return _arcWidthCurve;
        }

        private static Material GetParticleMaterial(bool additive)
        {
            if (additive)
            {
                if (_additiveParticleMaterial == null)
                {
                    _additiveParticleMaterial = CreateTransparentMaterial(Color.white, true, GetSoftCircleTexture());
                }
                return _additiveParticleMaterial;
            }

            if (_alphaParticleMaterial == null)
            {
                _alphaParticleMaterial = CreateTransparentMaterial(Color.white, false, GetSoftCircleTexture());
            }
            return _alphaParticleMaterial;
        }

        /// <summary>
        /// URP 17.6 투명 표면 상태를 머티리얼에 적용하는 공용 헬퍼.
        /// 빌드에서 살아남은 _SURFACE_TYPE_TRANSPARENT 배리언트가 실제로 알파를
        /// 출력하려면 런타임 인스턴스도 동일한 블렌드 상태(_SrcBlendAlpha/_DstBlendAlpha 포함)를
        /// 유지해야 하며, 깊이/그림자 패스는 반투명 VFX에 불필요하므로 꺼 둔다.
        /// 에디터 템플릿 베이크(NyangrakDataAssetGenerator)도 이 메서드 하나를 재사용한다.
        /// </summary>
        public static void ConfigureTransparentMaterialState(Material material, bool additive)
        {
            if (material == null) return;

            if (material.HasProperty(NyangrakShaders.PropSurface))
                material.SetFloat(NyangrakShaders.PropSurface, 1f);
            if (material.HasProperty(NyangrakShaders.PropBlend))
                material.SetFloat(NyangrakShaders.PropBlend, additive ? 2f : 0f);
            if (material.HasProperty(NyangrakShaders.PropSrcBlend))
                material.SetFloat(NyangrakShaders.PropSrcBlend, (float)BlendMode.SrcAlpha);
            if (material.HasProperty(NyangrakShaders.PropDstBlend))
                material.SetFloat(NyangrakShaders.PropDstBlend,
                    additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty(NyangrakShaders.PropSrcBlendAlpha))
                material.SetFloat(NyangrakShaders.PropSrcBlendAlpha,
                    additive ? (float)BlendMode.Zero : (float)BlendMode.One);
            if (material.HasProperty(NyangrakShaders.PropDstBlendAlpha))
                material.SetFloat(NyangrakShaders.PropDstBlendAlpha,
                    additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty(NyangrakShaders.PropZWrite))
                material.SetFloat(NyangrakShaders.PropZWrite, 0f);
            if (material.HasProperty(NyangrakShaders.PropCull))
                material.SetFloat(NyangrakShaders.PropCull, (float)CullMode.Off);
            if (material.HasProperty(NyangrakShaders.PropAlphaClip))
                material.SetFloat(NyangrakShaders.PropAlphaClip, 0f);

            material.DisableKeyword(NyangrakShaders.AlphaTestKeyword);
            material.EnableKeyword(NyangrakShaders.SurfaceTransparentKeyword);
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;

            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("ShadowCaster", false);
        }

        /// <summary>_BaseColor/_Color/_TintColor 틴트와 _BaseMap/_MainTex 텍스처를 채운다.</summary>
        private static void ApplyTintAndTexture(Material material, Color tint, Texture2D texture)
        {
            SetMaterialColor(material, tint);

            if (texture == null) return;
            if (material.HasProperty(NyangrakShaders.PropBaseMap))
                material.SetTexture(NyangrakShaders.PropBaseMap, texture);
            if (material.HasProperty(NyangrakShaders.PropMainTex))
                material.SetTexture(NyangrakShaders.PropMainTex, texture);
        }

        private static Material CreateTransparentMaterial(Color tint, bool additive, Texture2D texture)
        {
            // 빌드에 베이크된 투명 배리언트를 가진 .mat 템플릿을 우선 인스턴스화한다.
            // new Material(shader)만으로 만들면 키워드가 베이크되지 않아 빌드에서
            // _SURFACE_TYPE_TRANSPARENT 배리언트가 스트리핑되어 검은 사각형이 된다.
            VfxTextureCatalogAsset catalog = GetVfxCatalog();
            Material template = catalog != null
                ? (additive ? catalog.particleAdditiveTemplate : catalog.particleAlphaTemplate)
                : null;

            Material material;
            if (template != null)
            {
                material = new Material(template)
                {
                    name = "Nyangrak_VFX_Transparent"
                };
            }
            else
            {
                if (!_warnedMissingTransparentTemplate)
                {
                    _warnedMissingTransparentTemplate = true;
                    Debug.LogWarning("[VFXHelper] 파티클 투명 머티리얼 템플릿이 없어 런타임 생성으로 폴백합니다. " +
                        "Nyangrak/Generate Data Assets 메뉴 실행으로 빌드 배리언트 보존을 복원하세요.");
                }

                Shader shader = GetParticlesUnlitShader();
                if (shader == null) return null;

                material = new Material(shader)
                {
                    name = "Nyangrak_VFX_Transparent"
                };
            }

            ApplyTintAndTexture(material, tint, texture);
            ConfigureTransparentMaterialState(material, additive);
            return material;
        }

        private static Texture2D GetSoftCircleTexture()
        {
            if (_softCircleTexture != null) return _softCircleTexture;

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Nyangrak_SoftCircle",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1f - distance);
                    alpha = alpha * alpha * (3f - 2f * alpha);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false, true);
            _softCircleTexture = texture;
            return texture;
        }

        private static Texture2D GetRingTexture()
        {
            if (_ringTexture != null) return _ringTexture;

            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Nyangrak_Ring",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);

                    float inner = Mathf.Clamp01((distance - 0.68f) / 0.07f);
                    float outer = Mathf.Clamp01((0.98f - distance) / 0.06f);
                    float alpha = Mathf.Min(inner, outer);
                    alpha = alpha * alpha * (3f - 2f * alpha);

                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false, true);
            _ringTexture = texture;
            return texture;
        }

        private static Font GetFloatingFont()
        {
            if (_floatingFont != null) return _floatingFont;

            // 프로젝트 공용 한글 폰트 캐시를 먼저 사용해 UI 텍스트와 동일한 글리프를 쓴다.
            _floatingFont = FontHelper.GetKoreanFont();

            if (_floatingFont == null)
                _floatingFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (_floatingFont == null)
                _floatingFont = Font.CreateDynamicFontFromOSFont("Arial", 28);

            if (_floatingFont == null)
                Debug.LogWarning("[VFXHelper] OS 한글 폰트를 찾지 못해 플로팅 텍스트를 생성할 수 없습니다.");

            return _floatingFont;
        }

        private static TextMesh CreateTextMesh(Transform parent, string objectName, Font font,
            string content, Color color, int sortingOrder, Vector3 localPosition)
        {
            GameObject go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;

            TextMesh textMesh = go.AddComponent<TextMesh>();
            textMesh.font = font;
            textMesh.fontSize = 28;
            textMesh.fontStyle = FontStyle.Normal;
            textMesh.characterSize = 0.2f;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.color = color;
            textMesh.richText = false;
            textMesh.text = content;

            // Prime the dynamic font atlas so Korean glyphs appear on the very first frame.
            font.RequestCharactersInTexture(content, 28, FontStyle.Normal);

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
            if (font.material != null) renderer.sharedMaterial = font.material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortingOrder = sortingOrder;

            return textMesh;
        }
    }

    /// <summary>Expands and fades a ground shockwave quad, then cleans itself up.</summary>
    public sealed class VfxShockwaveRing : MonoBehaviour
    {
        private Material _material;
        private Color _color = Color.white;
        private float _duration = 0.55f;
        private float _maxDiameter = 5f;
        private float _spinDegPerSecond;
        private float _age;
        private bool _cleanedUp;

        public void Initialize(MeshRenderer ringRenderer, Material ringMaterial, Color color,
            float duration, float maxRadius)
            => Initialize(ringRenderer, ringMaterial, color, duration, maxRadius, 0f);

        public void Initialize(MeshRenderer ringRenderer, Material ringMaterial, Color color,
            float duration, float maxRadius, float spinDegPerSecond)
        {
            _material = ringMaterial;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _maxDiameter = Mathf.Max(0.2f, maxRadius * 2f);
            _spinDegPerSecond = spinDegPerSecond;
            _age = 0f;
            _cleanedUp = false;

            transform.localScale = new Vector3(0.2f, 0.2f, 1f);
            VFXHelper.SetMaterialColor(_material, _color);
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);
            float eased = 1f - Mathf.Pow(1f - progress, 3f);
            float diameter = Mathf.Lerp(0.2f, _maxDiameter, eased);

            transform.localScale = new Vector3(diameter, diameter, 1f);
            if (Mathf.Abs(_spinDegPerSecond) > 0.01f)
            {
                transform.Rotate(0f, 0f, _spinDegPerSecond * Time.unscaledDeltaTime, Space.Self);
            }

            Color faded = _color;
            faded.a *= 1f - progress;
            VFXHelper.SetMaterialColor(_material, faded);

            if (progress >= 1f) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_material != null) Destroy(_material);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            // 씬 전환이나 조기 파괴에서도 런타임 머티리얼이 남지 않도록 한다.
            if (_cleanedUp) return;
            _cleanedUp = true;
            if (_material != null) Destroy(_material);
        }
    }

    /// <summary>Rises, pops, fades and billboards floating combat text.</summary>
    public sealed class VfxFloatingTextAnimator : MonoBehaviour
    {
        // 스냅 있는 오버슈트 팝인 곡선: 처음 0.07s 동안 0.55 → 1.36으로 튀어 오르고,
        // 이어지는 0.09s 동안 탄성 감쇠로 1.0에 가라앉는다.
        private const float PopInDuration = 0.07f;
        private const float PopStartScale = 0.55f;
        private const float PopPeakScale = 1.36f;
        private const float PopSettleDuration = 0.09f;
        private const float PopSettleOscillation = Mathf.PI * 1.5f;

        // 연속 타격 시 데미지 숫자가 같은 지점에 포개지지 않도록 벌어지는 가로 드리프트 폭.
        private const float LateralDriftRange = 0.09f;

        private TextMesh _text;
        private TextMesh _shadow;
        private Color _color = Color.white;
        private Vector3 _startPosition;
        private float _lifetime = 0.9f;
        private float _riseHeight = 0.9f;
        private float _baseScale = 1f;
        private float _lateralDrift;
        private float _age;
        private Camera _camera;

        public void Initialize(TextMesh text, TextMesh shadow, Color color,
            Vector3 startPosition, float lifetime, float riseHeight, float baseScale = 1f)
        {
            _text = text;
            _shadow = shadow;
            _color = color;
            _startPosition = startPosition;
            _lifetime = Mathf.Max(0.15f, lifetime);
            _riseHeight = riseHeight;
            _baseScale = Mathf.Max(0.01f, baseScale);
            _lateralDrift = Random.Range(-LateralDriftRange, LateralDriftRange);
            _age = 0f;
            _camera = Camera.main;

            transform.position = startPosition;
            ApplyVisuals(0f, _camera);
        }

        private void LateUpdate()
        {
            if (_text == null)
            {
                Destroy(gameObject);
                return;
            }

            Camera camera = _camera != null ? _camera : (_camera = Camera.main);

            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _lifetime);
            ApplyVisuals(progress, camera);

            if (camera != null)
            {
                transform.rotation = camera.transform.rotation;
            }

            if (_age >= _lifetime)
            {
                Destroy(gameObject);
            }
        }

        private void ApplyVisuals(float progress, Camera camera)
        {
            float rise = _riseHeight * (1f - Mathf.Pow(1f - progress, 3f));

            // 카메라 기준 가로 방향으로 살짝 흩어져 연속 타격 숫자가 포개지지 않게 한다.
            Vector3 lateral = camera != null ? camera.transform.right : Vector3.right;
            transform.position = _startPosition + Vector3.up * rise + lateral * _lateralDrift;

            // 팝인: 짧게 0.55 → 1.36으로 튀어 오른 뒤, 탄성 감쇠로 1.0에 가라앉는다.
            float popScale;
            if (_age < PopInDuration)
            {
                float t = Mathf.Clamp01(_age / PopInDuration);
                popScale = Mathf.Lerp(PopStartScale, PopPeakScale, 1f - Mathf.Pow(1f - t, 3f));
            }
            else if (_age < PopInDuration + PopSettleDuration)
            {
                float t = Mathf.Clamp01((_age - PopInDuration) / PopSettleDuration);
                float dampened = (1f - t) * (1f - t) * Mathf.Cos(t * PopSettleOscillation);
                popScale = 1f + (PopPeakScale - 1f) * dampened;
            }
            else
            {
                popScale = 1f;
            }

            float endShrink = Mathf.Lerp(1f, 0.9f, Mathf.Clamp01((progress - 0.7f) / 0.3f));
            transform.localScale = Vector3.one * (popScale * endShrink * _baseScale);

            float fade = progress < 0.5f
                ? 1f
                : Mathf.Clamp01(1f - (progress - 0.5f) / 0.5f);

            Color textColor = _color;
            textColor.a *= fade;
            if (_text != null) _text.color = textColor;

            if (_shadow != null)
            {
                _shadow.color = new Color(0f, 0f, 0f, 0.55f * _color.a * fade);
            }
        }
    }

    /// <summary>Fast impact burst ring: pops from 0.15 to maxRadius, billboards to the camera, then fades.</summary>
    public sealed class VfxImpactRingRunner : MonoBehaviour
    {
        private Material _material;
        private Color _color = Color.white;
        private float _duration = 0.22f;
        private float _maxRadius = 1.6f;
        private float _age;
        private Camera _camera;
        private bool _cleanedUp;

        public void Initialize(MeshRenderer ringRenderer, Material ringMaterial, Color color,
            float duration, float maxRadius)
        {
            _material = ringMaterial;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _maxRadius = Mathf.Max(0.15f, maxRadius);
            _age = 0f;
            _cleanedUp = false;
            _camera = Camera.main;

            transform.localScale = new Vector3(0.15f, 0.15f, 1f);
            VFXHelper.SetMaterialColor(_material, _color);

            FaceCamera();
        }

        private void FaceCamera()
        {
            Camera cam = _camera != null ? _camera : (_camera = Camera.main);
            if (cam != null) transform.rotation = cam.transform.rotation;
        }

        private void LateUpdate()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);

            // Snap outward hard at the start, then settle — reads as an impact.
            float eased = 1f - Mathf.Pow(1f - progress, 4f);
            float diameter = Mathf.Lerp(0.15f, _maxRadius * 2f, eased);
            transform.localScale = new Vector3(diameter, diameter, 1f);

            FaceCamera();

            Color faded = _color;
            faded.a *= 1f - progress * progress;
            VFXHelper.SetMaterialColor(_material, faded);

            if (progress >= 1f) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_material != null) Destroy(_material);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            // 씬 전환이나 조기 파괴에서도 런타임 머티리얼이 남지 않도록 한다.
            if (_cleanedUp) return;
            _cleanedUp = true;
            if (_material != null) Destroy(_material);
        }
    }

    /// <summary>Fading dodge silhouette plus an expanding ground speed ring.</summary>
    public sealed class VfxAfterimageRunner : MonoBehaviour
    {
        private Material _bodyMaterial;
        private Color _bodyColor = Color.white;
        private Transform _ring;
        private Material _ringMaterial;
        private Color _ringColor = Color.white;
        private float _duration = 0.25f;
        private float _age;
        private bool _cleanedUp;

        public void Initialize(Material bodyMaterial, Color bodyColor,
            Transform ring, Material ringMaterial, Color ringColor, float duration)
        {
            _bodyMaterial = bodyMaterial;
            _bodyColor = bodyColor;
            _ring = ring;
            _ringMaterial = ringMaterial;
            _ringColor = ringColor;
            _duration = Mathf.Max(0.05f, duration);
            _age = 0f;
            _cleanedUp = false;

            if (_ring != null) _ring.localScale = new Vector3(0.4f, 0.4f, 1f);
        }

        private void LateUpdate()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);

            float fade = 1f - progress;

            Color body = _bodyColor;
            body.a = _bodyColor.a * fade;
            VFXHelper.SetMaterialColor(_bodyMaterial, body);

            if (_ring != null)
            {
                float ringScale = Mathf.Lerp(0.4f, 2.6f, 1f - Mathf.Pow(1f - progress, 3f));
                _ring.localScale = new Vector3(ringScale, ringScale, 1f);

                Color ringColor = _ringColor;
                ringColor.a = _ringColor.a * fade * fade;
                VFXHelper.SetMaterialColor(_ringMaterial, ringColor);
            }

            if (progress >= 1f) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_bodyMaterial != null) Destroy(_bodyMaterial);
            if (_ringMaterial != null) Destroy(_ringMaterial);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            if (_bodyMaterial != null) Destroy(_bodyMaterial);
            if (_ringMaterial != null) Destroy(_ringMaterial);
        }
    }

    /// <summary>Cross flash + light pulse marking an incoming attack.</summary>
    public sealed class VfxTelegraphFlashRunner : MonoBehaviour
    {
        private LineRenderer[] _lines;
        private Material _material;
        private Color _color = Color.white;
        private Light _light;
        private float _startIntensity;
        private float _duration = 0.3f;
        private float _age;
        private Camera _camera;
        private bool _cleanedUp;

        public void Initialize(LineRenderer[] lines, Material material, Color color,
            Light pulse, float duration)
        {
            _lines = lines;
            _material = material;
            _color = color;
            _light = pulse;
            _startIntensity = pulse != null ? pulse.intensity : 0f;
            _duration = Mathf.Max(0.05f, duration);
            _age = 0f;
            _cleanedUp = false;
            _camera = Camera.main;
        }

        private void LateUpdate()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);

            // Two quick flickers so it reads as a warning, not a steady glow.
            float flicker = Mathf.Abs(Mathf.Sin(progress * Mathf.PI * 4f));
            float pump = Mathf.Lerp(1f, 1.35f, flicker);
            transform.localScale = Vector3.one * pump;

            Camera cam = _camera != null ? _camera : (_camera = Camera.main);
            if (cam != null) transform.rotation = cam.transform.rotation;

            float fade = 1f - progress;
            if (_lines != null)
            {
                foreach (var lr in _lines)
                {
                    if (lr == null) continue;
                    Color cStart = _color;
                    cStart.a = _color.a * fade * (0.55f + 0.45f * flicker);
                    Color cEnd = cStart;
                    cEnd.a *= 0.35f;
                    lr.startColor = cStart;
                    lr.endColor = cEnd;
                }
            }

            if (_light != null)
            {
                _light.intensity = _startIntensity * fade * (0.4f + 0.6f * flicker);
            }

            if (progress >= 1f) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_material != null) Destroy(_material);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            // 씬 전환이나 조기 파괴에서도 런타임 머티리얼이 남지 않도록 한다.
            if (_cleanedUp) return;
            _cleanedUp = true;
            if (_material != null) Destroy(_material);
        }
    }

    /// <summary>Quick one-shot light pulse used by impact effects.</summary>
    public sealed class VfxFlashLight : MonoBehaviour
    {
        private Light _light;
        private float _startIntensity;
        private float _duration = 0.16f;
        private float _age;
        private bool _finished;

        public void Initialize(Light targetLight, float startIntensity, float duration)
        {
            _light = targetLight;
            _startIntensity = startIntensity;
            _duration = Mathf.Max(0.02f, duration);
            _age = 0f;
            _finished = false;
        }

        /// <summary>포인트 라이트 상한을 넘을 때 가장 오래된 라이트를 즉시 끈다.</summary>
        internal void Recycle()
        {
            _finished = true;
            if (_light != null)
            {
                _light.intensity = 0f;
                _light.enabled = false;
            }

            enabled = false;
        }

        /// <summary>이미 수명이 끝나 상한 집계에서 제외해도 되는 상태인지.</summary>
        internal bool IsFinished => _finished || _light == null;

        private void Update()
        {
            if (_light == null)
            {
                enabled = false;
                return;
            }

            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);
            _light.intensity = _startIntensity * (1f - progress);

            if (progress >= 1f && !_finished)
            {
                _finished = true;
                _light.enabled = false;
                enabled = false;
            }
        }
    }

    internal sealed class SlashArcRunner : MonoBehaviour
    {
        private LineRenderer[] _outer;
        private LineRenderer[] _core;
        private Vector3[][] _outerPoints;
        private Vector3[][] _corePoints;
        private Material _outerMaterial;
        private Material _coreMaterial;
        private Color _baseColor;
        private float[] _outerWidths;
        private float[] _coreWidths;
        private int _segments = 18;
        private float _duration = 0.20f;
        private float _elapsed;
        private int _visiblePoints = -1;
        private bool _cleanedUp;

        public void Init(LineRenderer[] outer, LineRenderer[] core, Vector3[][] outerPoints,
            Vector3[][] corePoints, Material outerMaterial, Material coreMaterial, Color baseColor,
            float duration, int segments, float[] outerWidths, float[] coreWidths)
        {
            _outer = outer;
            _core = core;
            _outerPoints = outerPoints;
            _corePoints = corePoints;
            _outerMaterial = outerMaterial;
            _coreMaterial = coreMaterial;
            _baseColor = baseColor;
            _duration = Mathf.Max(0.06f, duration);
            _segments = Mathf.Max(2, segments);
            _outerWidths = outerWidths;
            _coreWidths = coreWidths;
            _elapsed = 0f;
            _cleanedUp = false;

            // 첫 프레임에 풀 아크가 통째로 번쩍이지 않도록 꼬리를 즉시 접어 둔다.
            _visiblePoints = 2;
            CollapseTail(_outer, _outerPoints, _visiblePoints);
            CollapseTail(_core, _corePoints, _visiblePoints);
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(_elapsed / _duration);

            float scale = Mathf.Lerp(0.82f, 1.24f, 1f - (1f - p) * (1f - p));
            transform.localScale = Vector3.one * scale;
            transform.Rotate(Vector3.up, 260f * Time.unscaledDeltaTime, Space.Self);

            // The arc draws itself from hilt to tip over the first 55% of its lifetime.
            float sweep = Mathf.Clamp01(p / 0.55f);
            int visible = Mathf.Clamp(Mathf.RoundToInt(_segments * sweep) + 1, 2, _segments);
            if (visible != _visiblePoints)
            {
                _visiblePoints = visible;
                CollapseTail(_outer, _outerPoints, visible);
                CollapseTail(_core, _corePoints, visible);
            }

            float alpha = 1f - p * p;
            float widthFade = Mathf.Lerp(1f, 0.35f, p);
            UpdateLayer(_outer, _outerWidths, alpha, Color.Lerp(_baseColor, Color.white, 0.30f),
                widthFade);
            UpdateLayer(_core, _coreWidths, alpha, Color.white, widthFade);

            if (p >= 1f) Cleanup();
        }

        private void UpdateLayer(LineRenderer[] layer, float[] widths, float alpha,
            Color tint, float widthFade)
        {
            if (layer == null) return;

            for (int i = 0; i < layer.Length; i++)
            {
                LineRenderer lr = layer[i];
                if (lr == null) continue;

                Color start = tint;
                start.a = tint.a * alpha;
                lr.startColor = start;
                lr.endColor = new Color(tint.r, tint.g, tint.b, tint.a * alpha * 0.15f);

                if (widths != null && i < widths.Length)
                {
                    lr.widthMultiplier = widths[i] * widthFade;
                }
            }
        }

        /// <summary>Folds every point past the sweep head onto the head, hiding the tail.</summary>
        private static void CollapseTail(LineRenderer[] layer, Vector3[][] points, int visible)
        {
            if (layer == null || points == null) return;

            for (int r = 0; r < layer.Length && r < points.Length; r++)
            {
                LineRenderer lr = layer[r];
                Vector3[] pts = points[r];
                if (lr == null || pts == null) continue;

                int head = Mathf.Clamp(visible - 1, 0, pts.Length - 1);
                Vector3 tip = pts[head];
                for (int i = 0; i < pts.Length; i++)
                {
                    lr.SetPosition(i, i <= head ? pts[i] : tip);
                }
            }
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_outerMaterial != null) Destroy(_outerMaterial);
            if (_coreMaterial != null) Destroy(_coreMaterial);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            if (_outerMaterial != null) Destroy(_outerMaterial);
            if (_coreMaterial != null) Destroy(_coreMaterial);
        }
    }

    /// <summary>전방으로 흐르며 커지고 사라지는 장풍 링 3장을 구동한다.</summary>
    public sealed class VfxChiWaveRunner : MonoBehaviour
    {
        private Transform[] _rings;
        private Material[][] _layeredMaterials;
        private Transform _trail;
        private float[] _delays;
        private Color _color = Color.white;
        private float _range = 4.5f;
        private float _duration = 0.34f;
        private float _age;
        private float _particleFinish;
        private bool _cleanedUp;

        /// <summary>자식 파티클이 다 사라질 때까지 루트 파괴를 미룬다 (스폰 기준 절대 시간).</summary>
        internal void SetParticleFinish(float seconds)
        {
            _particleFinish = Mathf.Max(0f, seconds);
        }

        public void Initialize(Transform[] rings, Material[][] layeredMaterials, Color color,
            float range, float duration, float[] delays, Transform trail = null)
        {
            _rings = rings;
            _layeredMaterials = layeredMaterials;
            _trail = trail;
            _delays = delays;
            _color = color;
            _range = Mathf.Max(0.5f, range);
            _duration = Mathf.Max(0.05f, duration);
            _age = 0f;
            _cleanedUp = false;

            // 지연 링은 첫 프레임부터 감춰 두어 원점에 겹쳐 보이지 않게 한다.
            if (_rings != null)
            {
                for (int i = 0; i < _rings.Length; i++)
                {
                    if (_rings[i] == null) continue;
                    bool delayed = _delays != null && i < _delays.Length && _delays[i] > 0f;
                    if (delayed) _rings[i].localScale = Vector3.zero;
                }
            }
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;

            float lastDelay = 0f;
            if (_delays != null && _delays.Length > 0) lastDelay = _delays[_delays.Length - 1];

            if (_rings != null)
            {
                for (int i = 0; i < _rings.Length; i++)
                {
                    Transform ring = _rings[i];
                    if (ring == null) continue;

                    float delay = _delays != null && i < _delays.Length ? _delays[i] : 0f;
                    float localAge = _age - delay;

                    // 아직 순서가 오지 않은 링은 겹쳐 보이지 않도록 감춰 둔다.
                    if (localAge < 0f)
                    {
                        ring.localScale = Vector3.zero;
                        continue;
                    }

                    float progress = Mathf.Clamp01(localAge / _duration);

                    float eased = 1f - Mathf.Pow(1f - progress, 2f);
                    float diameter = Mathf.Lerp(0.55f, 2.2f, eased);

                    ring.localPosition = new Vector3(0f, 0f, _range * progress);
                    ring.localScale = new Vector3(diameter, diameter, 1f);

                    Material[] group = _layeredMaterials != null && i < _layeredMaterials.Length
                        ? _layeredMaterials[i]
                        : null;

                    if (group != null)
                    {
                        Color faded = _color;
                        faded.a = _color.a * (1f - progress) * (1f - progress);

                        for (int m = 0; m < group.Length; m++)
                        {
                            if (group[m] != null) VFXHelper.SetMaterialColor(group[m], faded);
                        }
                    }
                }
            }

            // The ember trail rides just behind the leading ring.
            if (_trail != null && _rings != null && _rings.Length > 0)
            {
                Transform lead = _rings[_rings.Length - 1];
                if (lead != null)
                {
                    _trail.localPosition = lead.localPosition - Vector3.forward * 0.25f;
                }
            }

            if (!_cleanedUp && _age >= Mathf.Max(lastDelay + _duration, _particleFinish))
            {
                Cleanup();
            }
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_layeredMaterials != null)
            {
                for (int i = 0; i < _layeredMaterials.Length; i++)
                {
                    Material[] group = _layeredMaterials[i];
                    if (group == null) continue;

                    for (int m = 0; m < group.Length; m++)
                    {
                        if (group[m] != null) Destroy(group[m]);
                    }
                }
            }

            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            // 안전망: 파괴 경로가 겹쳐도 머티리얼이 누수되지 않도록 한다.
            if (_cleanedUp || _layeredMaterials == null) return;

            for (int i = 0; i < _layeredMaterials.Length; i++)
            {
                Material[] group = _layeredMaterials[i];
                if (group == null) continue;

                for (int m = 0; m < group.Length; m++)
                {
                    if (group[m] != null) Destroy(group[m]);
                }
            }
        }
    }

    /// <summary>반격 오라: 발밑 성문이 제자리에서 돌고, 기울어진 장막이 허리 높이를 공전한다.</summary>
    public sealed class VfxParryAuraRunner : MonoBehaviour
    {
        private Transform _ringLow;
        private Transform _ringTilt;
        private Material _lowMaterial;
        private Material _tiltMaterial;
        private Color _color = Color.white;
        private float _duration = 0.65f;
        private Vector3 _tiltOrbitOffset = new Vector3(0f, 0.02f, 0.42f);
        private float _lowSpin;
        private float _tiltSpin;
        private float _orbitAngle;
        private float _age;
        private float _particleFinish;
        private bool _cleanedUp;

        /// <summary>자식 파티클이 다 사라질 때까지 루트 파괴를 미룬다 (스폰 기준 절대 시간).</summary>
        internal void SetParticleFinish(float seconds)
        {
            _particleFinish = Mathf.Max(0f, seconds);
        }

        public void Initialize(Transform ringLow, Transform ringTilt, Material lowMaterial,
            Material tiltMaterial, Color color, float duration)
        {
            _ringLow = ringLow;
            _ringTilt = ringTilt;
            _lowMaterial = lowMaterial;
            _tiltMaterial = tiltMaterial;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _lowSpin = 0f;
            _tiltSpin = 0f;
            _orbitAngle = 0f;
            _age = 0f;
            _cleanedUp = false;

            if (_ringTilt != null)
            {
                _tiltOrbitOffset = _ringTilt.localPosition;
            }
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);

            // 살짝 부풀었다가 가라앉는 맥동 + 마지막에 확산.
            float pulse = 1f + 0.12f * Mathf.Sin(progress * Mathf.PI * 3f);
            float expand = Mathf.Lerp(1f, 1.45f, progress * progress);
            float scale = pulse * expand;

            float fadeIn = Mathf.Clamp01(_age / 0.08f);
            float fade = fadeIn * (1f - progress * progress);

            float spin = 360f * Time.unscaledDeltaTime;
            _lowSpin = Mathf.Repeat(_lowSpin + spin, 360f);
            _tiltSpin = Mathf.Repeat(_tiltSpin - spin * 1.4f, 360f);
            _orbitAngle = Mathf.Repeat(_orbitAngle + spin * 0.55f, 360f);

            // 발밑 성문: 수평을 유지한 채 제자리에서 자전한다.
            if (_ringLow != null)
            {
                _ringLow.localScale = new Vector3(2.30f * scale, 2.30f * scale, 1f);
                _ringLow.localPosition = new Vector3(0f, -0.82f, 0f);
                _ringLow.localRotation = Quaternion.Euler(90f, 0f, 0f)
                    * Quaternion.Euler(0f, 0f, _lowSpin);
            }

            // 허리 높이 장막: 수직 축을 중심으로 공전하며 기울어진 채 함께 돈다.
            if (_ringTilt != null)
            {
                _ringTilt.localScale = new Vector3(1.55f * scale, 1.55f * scale, 1f);

                Quaternion orbit = Quaternion.AngleAxis(_orbitAngle, Vector3.up);
                _ringTilt.localPosition = orbit * _tiltOrbitOffset;

                float tiltX = 38f + Mathf.Sin(progress * Mathf.PI * 2f) * 8f;
                _ringTilt.localRotation = orbit
                    * Quaternion.Euler(tiltX, 0f, 0f)
                    * Quaternion.Euler(0f, 0f, _tiltSpin);
            }

            if (_lowMaterial != null)
            {
                Color low = _color;
                low.a = _color.a * fade * 0.85f;
                VFXHelper.SetMaterialColor(_lowMaterial, low);
            }

            if (_tiltMaterial != null)
            {
                Color tilt = Color.Lerp(_color, Color.white, 0.25f);
                tilt.a = _color.a * fade;
                VFXHelper.SetMaterialColor(_tiltMaterial, tilt);
            }

            // 링 연출은 원래 수명대로 끝나고, 루트는 파티클 잔향이 사라질 때까지 유지한다.
            float finish = Mathf.Max(_duration, _particleFinish);
            if (_age >= finish) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_lowMaterial != null) Destroy(_lowMaterial);
            if (_tiltMaterial != null) Destroy(_tiltMaterial);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            if (_lowMaterial != null) Destroy(_lowMaterial);
            if (_tiltMaterial != null) Destroy(_tiltMaterial);
        }
    }

    /// <summary>Expands a wall-aligned ring quad without billboarding, then cleans itself up.</summary>
    internal sealed class VfxWallRingRunner : MonoBehaviour
    {
        private Transform _ring;
        private Material _material;
        private Color _color = Color.white;
        private float _duration = 0.28f;
        private float _from = 0.35f;
        private float _to = 2.1f;
        private float _age;
        private bool _cleanedUp;

        public void Initialize(Material material, Color color, float duration,
            float fromScale, float toScale, Transform ring)
        {
            _material = material;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _from = Mathf.Max(0.01f, fromScale);
            _to = Mathf.Max(_from, toScale);
            _ring = ring;
            _age = 0f;
            _cleanedUp = false;

            if (_ring != null) _ring.localScale = new Vector3(_from, _from, 1f);
            VFXHelper.SetMaterialColor(_material, _color);
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);
            float eased = 1f - Mathf.Pow(1f - progress, 3f);
            float size = Mathf.Lerp(_from, _to, eased);

            if (_ring != null) _ring.localScale = new Vector3(size, size, 1f);

            Color faded = _color;
            faded.a = _color.a * (1f - progress * progress);
            VFXHelper.SetMaterialColor(_material, faded);

            if (progress >= 1f) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_material != null) Destroy(_material);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            if (_material != null) Destroy(_material);
        }
    }

    /// <summary>Ground aura ring plus rising vertical chi streaks.</summary>
    internal sealed class VfxSkillCastRunner : MonoBehaviour
    {
        private Transform _ring;
        private Material _ringMaterial;
        private LineRenderer[] _streaks;
        private Material _streakMaterial;
        private Color _color = Color.white;
        private float _radius = 2.2f;
        private float _duration = 0.45f;
        private float[] _heights;
        private float[] _delays;
        private float _age;
        private float _particleFinish;
        private bool _cleanedUp;

        /// <summary>자식 파티클이 다 사라질 때까지 루트 파괴를 미룬다 (스폰 기준 절대 시간).</summary>
        internal void SetParticleFinish(float seconds)
        {
            _particleFinish = Mathf.Max(0f, seconds);
        }

        public void Initialize(Transform ring, Material ringMaterial, LineRenderer[] streaks,
            Material streakMaterial, Color color, float radius, float duration,
            float[] heights, float[] delays)
        {
            _ring = ring;
            _ringMaterial = ringMaterial;
            _streaks = streaks;
            _streakMaterial = streakMaterial;
            _color = color;
            _radius = Mathf.Max(0.4f, radius);
            _duration = Mathf.Max(0.05f, duration);
            _heights = heights;
            _delays = delays;
            _age = 0f;
            _cleanedUp = false;

            // 지연 스트릭은 첫 프레임에 길게 보이지 않도록 납작하게 접어 둔다.
            if (_streaks != null)
            {
                for (int i = 0; i < _streaks.Length; i++)
                {
                    LineRenderer lr = _streaks[i];
                    if (lr == null) continue;
                    lr.transform.localScale = new Vector3(1f, 0.001f, 1f);
                    Color start = color;
                    start.a = 0f;
                    lr.startColor = start;
                    lr.endColor = new Color(color.r, color.g, color.b, 0f);
                }
            }
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);

            if (_ring != null)
            {
                float ringProgress = Mathf.Clamp01(progress / 0.7f);
                float eased = 1f - Mathf.Pow(1f - ringProgress, 3f);
                float diameter = Mathf.Lerp(0.4f, _radius * 2f, eased);
                _ring.localScale = new Vector3(diameter, diameter, 1f);

                Color ringColor = _color;
                ringColor.a = _color.a * (1f - progress);
                VFXHelper.SetMaterialColor(_ringMaterial, ringColor);
            }

            if (_streaks != null)
            {
                for (int i = 0; i < _streaks.Length; i++)
                {
                    LineRenderer lr = _streaks[i];
                    if (lr == null) continue;

                    float delay = _delays != null && i < _delays.Length ? _delays[i] : 0f;
                    float span = Mathf.Max(0.05f, _duration - delay);
                    float local = Mathf.Clamp01((_age - delay) / span);

                    float height = _heights != null && i < _heights.Length ? _heights[i] : 1.8f;
                    float rise = height * (1f - Mathf.Pow(1f - local, 2f));
                    lr.transform.localScale = new Vector3(1f, Mathf.Max(0.001f, rise), 1f);

                    float alpha = Mathf.Sin(local * Mathf.PI);
                    Color start = Color.Lerp(_color, Color.white, 0.5f);
                    start.a = _color.a * alpha;
                    lr.startColor = start;
                    lr.endColor = new Color(_color.r, _color.g, _color.b, 0f);
                }
            }

            // 링/스트릭은 원래 수명대로 끝나고, 루트는 파티클 잔향까지 유지한다.
            float finish = Mathf.Max(_duration, _particleFinish);
            if (_age >= finish) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_ringMaterial != null) Destroy(_ringMaterial);
            if (_streakMaterial != null) Destroy(_streakMaterial);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            if (_ringMaterial != null) Destroy(_ringMaterial);
            if (_streakMaterial != null) Destroy(_streakMaterial);
        }
    }

    /// <summary>Double ground ring plus radial jagged shock lines for heavy finishers.</summary>
    internal sealed class VfxCraterFlashRunner : MonoBehaviour
    {
        private Transform _outerRing;
        private Transform _innerRing;
        private Material _outerMaterial;
        private Material _innerMaterial;
        private LineRenderer[] _shockLines;
        private Material _lineMaterial;
        private Color _color = Color.white;
        private Color _hotColor = Color.white;
        private float _radius = 3.2f;
        private float _duration = 0.4f;
        private float _age;
        private bool _cleanedUp;

        public void Initialize(Transform outerRing, Transform innerRing, Material outerMaterial,
            Material innerMaterial, LineRenderer[] shockLines, Material lineMaterial,
            Color color, Color hotColor, float radius, float duration)
        {
            _outerRing = outerRing;
            _innerRing = innerRing;
            _outerMaterial = outerMaterial;
            _innerMaterial = innerMaterial;
            _shockLines = shockLines;
            _lineMaterial = lineMaterial;
            _color = color;
            _hotColor = hotColor;
            _radius = Mathf.Max(0.5f, radius);
            _duration = Mathf.Max(0.05f, duration);
            _age = 0f;
            _cleanedUp = false;

            if (_outerRing != null) _outerRing.localScale = Vector3.zero;
            if (_innerRing != null) _innerRing.localScale = Vector3.zero;
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);

            float outerProgress = Mathf.Clamp01(progress / 0.62f);
            float outerEase = 1f - Mathf.Pow(1f - outerProgress, 3f);
            float outerDiameter = Mathf.Lerp(0.5f, _radius * 2f, outerEase);
            if (_outerRing != null)
                _outerRing.localScale = new Vector3(outerDiameter, outerDiameter, 1f);

            float innerProgress = Mathf.Clamp01(progress / 0.42f);
            float innerEase = 1f - Mathf.Pow(1f - innerProgress, 4f);
            float innerDiameter = Mathf.Lerp(0.35f, _radius * 1.15f, innerEase);
            if (_innerRing != null)
                _innerRing.localScale = new Vector3(innerDiameter, innerDiameter, 1f);

            Color outerFade = _color;
            outerFade.a = _color.a * (1f - progress);
            VFXHelper.SetMaterialColor(_outerMaterial, outerFade);

            Color innerFade = _hotColor;
            innerFade.a = _hotColor.a * (1f - innerProgress);
            VFXHelper.SetMaterialColor(_innerMaterial, innerFade);

            float lineFade = 1f - Mathf.Clamp01(progress / 0.62f);
            if (_shockLines != null)
            {
                Color start = Color.Lerp(_color, Color.white, 0.55f);
                start.a = _color.a * lineFade;
                Color end = new Color(_color.r, _color.g, _color.b, 0f);

                for (int i = 0; i < _shockLines.Length; i++)
                {
                    LineRenderer lr = _shockLines[i];
                    if (lr == null) continue;
                    lr.startColor = start;
                    lr.endColor = end;
                }
            }

            if (progress >= 1f) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_outerMaterial != null) Destroy(_outerMaterial);
            if (_innerMaterial != null) Destroy(_innerMaterial);
            if (_lineMaterial != null) Destroy(_lineMaterial);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            if (_outerMaterial != null) Destroy(_outerMaterial);
            if (_innerMaterial != null) Destroy(_innerMaterial);
            if (_lineMaterial != null) Destroy(_lineMaterial);
        }
    }

    /// <summary>Swirling charge rings that collapse toward the muzzle.</summary>
    internal sealed class VfxLaserMuzzleRunner : MonoBehaviour
    {
        private Transform[] _rings;
        private Material _material;
        private Color _color = Color.white;
        private float _duration = 0.25f;
        private float[] _delays;
        private float[] _scales;
        private float[] _spins;
        private float _age;
        private bool _cleanedUp;

        public void Initialize(Transform[] rings, Material material, Color color, float duration,
            float[] delays, float[] scales, float[] spins)
        {
            _rings = rings;
            _material = material;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _delays = delays;
            _scales = scales;
            _spins = spins;
            _age = 0f;
            _cleanedUp = false;
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);

            if (_rings != null)
            {
                for (int i = 0; i < _rings.Length; i++)
                {
                    Transform ring = _rings[i];
                    if (ring == null) continue;

                    float delay = _delays != null && i < _delays.Length ? _delays[i] : 0f;
                    float span = Mathf.Max(0.05f, _duration - delay);
                    float local = Mathf.Clamp01((_age - delay) / span);
                    float baseScale = _scales != null && i < _scales.Length ? _scales[i] : 1f;
                    float spin = _spins != null && i < _spins.Length ? _spins[i] : 1f;

                    float size = Mathf.Lerp(1.25f, 0.10f, local) * baseScale;
                    ring.localScale = new Vector3(size, size, 1f);
                    ring.Rotate(0f, 0f, spin * 900f * Time.unscaledDeltaTime, Space.Self);
                }
            }

            Color faded = _color;
            faded.a = _color.a * (1f - progress);
            VFXHelper.SetMaterialColor(_material, faded);

            if (progress >= 1f) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_material != null) Destroy(_material);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            if (_material != null) Destroy(_material);
        }
    }

    /// <summary>Short additive speed lines rushing backwards past the silhouette.</summary>
    internal sealed class VfxSpeedLinesRunner : MonoBehaviour
    {
        private LineRenderer[] _lines;
        private Material _material;
        private Material _altMaterial;
        private Color _color = Color.white;
        private float _duration = 0.22f;
        private Vector3[] _startPositions;
        private float[] _lengths;
        private float _age;
        private bool _cleanedUp;

        public void Initialize(LineRenderer[] lines, Material material, Color color,
            float duration, float[] lengths, Material altMaterial = null)
        {
            _lines = lines;
            _material = material;
            _altMaterial = altMaterial;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _lengths = lengths;
            _age = 0f;
            _cleanedUp = false;

            int count = lines != null ? lines.Length : 0;
            _startPositions = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                if (lines[i] != null) _startPositions[i] = lines[i].transform.localPosition;
            }
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);
            float travel = Mathf.Lerp(0f, 2.2f, progress);

            if (_lines != null)
            {
                Color start = Color.Lerp(_color, Color.white, 0.6f);
                start.a = _color.a * (1f - progress);
                Color end = new Color(_color.r, _color.g, _color.b, 0f);

                for (int i = 0; i < _lines.Length; i++)
                {
                    LineRenderer lr = _lines[i];
                    if (lr == null) continue;

                    if (_startPositions != null && i < _startPositions.Length)
                        lr.transform.localPosition = _startPositions[i] + Vector3.back * travel;

                    lr.startColor = start;
                    lr.endColor = end;

                    if (_lengths != null && i < _lengths.Length)
                    {
                        float stretch = Mathf.Lerp(0.4f, 1.6f, progress);
                        lr.SetPosition(1, new Vector3(0f, 0f, 0.25f - _lengths[i] * stretch));
                    }
                }
            }

            if (progress >= 1f) Cleanup();
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_material != null) Destroy(_material);
            if (_altMaterial != null) Destroy(_altMaterial);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            if (_material != null) Destroy(_material);
            if (_altMaterial != null) Destroy(_altMaterial);
        }
    }

    /// <summary>
    /// Scales, spins and fades a single textured quad, then destroys its per-instance
    /// material and itself. The material is owned here, so nothing leaks.
    /// </summary>
    public sealed class VfxTexturedQuadRunner : MonoBehaviour
    {
        private Material _material;
        private Color _color = Color.white;
        private float _duration = 0.3f;
        private float _startScale = 1f;
        private float _endScale = 1f;
        private float _fadeIn = 0.03f;
        private float _spinDegPerSecond;
        private float _angle;
        private bool _billboard;
        private Quaternion _baseRotation = Quaternion.identity;
        private float _age;
        private Camera _camera;
        private bool _cleanedUp;

        public void Initialize(MeshRenderer quadRenderer, Material material, Color color,
            float duration, float startScale, float endScale, float fadeIn,
            float spinDegPerSecond, float startAngle, bool billboard)
        {
            _material = material;
            _color = color;
            _duration = Mathf.Max(0.03f, duration);
            _startScale = Mathf.Max(0.001f, startScale);
            _endScale = Mathf.Max(0.001f, endScale);
            _fadeIn = Mathf.Max(0.001f, fadeIn);
            _spinDegPerSecond = spinDegPerSecond;
            _angle = startAngle;
            _billboard = billboard;
            _baseRotation = transform.localRotation;
            _age = 0f;
            _cleanedUp = false;
            _camera = Camera.main;

            transform.localScale = new Vector3(_startScale, _startScale, 1f);
            Apply(0f);
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            _angle += _spinDegPerSecond * Time.unscaledDeltaTime;

            float progress = Mathf.Clamp01(_age / _duration);
            Apply(progress);

            if (progress >= 1f) Cleanup();
        }

        private void LateUpdate()
        {
            // 카메라 회전은 LateUpdate에서 적용해 카메라 이동 후의 떨림(lag)을 없앤다.
            if (!_billboard || _cleanedUp) return;

            Camera camera = _camera != null ? _camera : (_camera = Camera.main);
            if (camera == null) return;

            transform.rotation = camera.transform.rotation * Quaternion.Euler(0f, 0f, _angle);
        }

        private void Apply(float progress)
        {
            float eased = 1f - Mathf.Pow(1f - progress, 3f);
            float size = Mathf.Lerp(_startScale, _endScale, eased);
            transform.localScale = new Vector3(size, size, 1f);

            if (!_billboard)
            {
                transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, _angle);
            }

            if (_material != null)
            {
                Color faded = _color;
                float fade = Mathf.Clamp01(_age / _fadeIn) * (1f - progress * progress);
                faded.a = _color.a * fade;
                VFXHelper.SetMaterialColor(_material, faded);
            }
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_material != null) Destroy(_material);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;
            if (_material != null) Destroy(_material);
        }
    }

    /// <summary>
    /// Animated slash artwork: elastic expand plus an in-plane sweep from one angle to
    /// another over the effect lifetime. Owns its material.
    /// </summary>
    public sealed class VfxSlashSpriteRunner : MonoBehaviour
    {
        private Material _material;
        private Color _color = Color.white;
        private float _size = 1f;
        private float _startMultiplier = 0.65f;
        private float _endMultiplier = 1.25f;
        private float _fromAngle;
        private float _toAngle;
        private float _duration = 0.2f;
        private Quaternion _baseRotation = Quaternion.identity;
        private float _age;
        private bool _cleanedUp;

        public void Initialize(Material material, Color color, float size,
            float startMultiplier, float endMultiplier, float fromAngle, float toAngle,
            float duration)
        {
            _material = material;
            _color = color;
            _size = Mathf.Max(0.01f, size);
            _startMultiplier = Mathf.Max(0.01f, startMultiplier);
            _endMultiplier = Mathf.Max(0.01f, endMultiplier);
            _fromAngle = fromAngle;
            _toAngle = toAngle;
            _duration = Mathf.Max(0.03f, duration);
            _baseRotation = transform.localRotation;
            _age = 0f;
            _cleanedUp = false;

            Apply(0f);
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);
            Apply(progress);

            if (progress >= 1f) Cleanup();
        }

        private void Apply(float progress)
        {
            // Ease-out-back gives the slash a quick elastic snap instead of a linear grow.
            const float overshoot = 1.70158f;
            const float overshootPlus = overshoot + 1f;
            float u = progress - 1f;
            float elastic = 1f + overshootPlus * u * u * u + overshoot * u * u;
            float eased = Mathf.Clamp(elastic, 0f, 1.35f);

            float scale = _size * Mathf.Lerp(_startMultiplier, _endMultiplier, eased);
            transform.localScale = new Vector3(scale, scale, 1f);

            float angle = Mathf.Lerp(_fromAngle, _toAngle, eased);
            transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, angle);

            if (_material != null)
            {
                Color faded = _color;
                float fade = Mathf.Clamp01(_age / 0.02f) * (1f - progress * progress * progress);
                faded.a = _color.a * fade;
                VFXHelper.SetMaterialColor(_material, faded);
            }
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            if (_material != null) Destroy(_material);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;
            if (_material != null) Destroy(_material);
        }
    }

    /// <summary>Constant local spin for child quads (chi rings, rune circles).</summary>
    public sealed class VfxSpin : MonoBehaviour
    {
        private float _degreesPerSecond;
        private Vector3 _axis = Vector3.forward;

        public void Initialize(float degreesPerSecond, Vector3 axis)
        {
            _degreesPerSecond = degreesPerSecond;
            _axis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.forward;
        }

        private void Update()
        {
            if (Mathf.Abs(_degreesPerSecond) < 0.01f) return;
            transform.Rotate(_axis, _degreesPerSecond * Time.unscaledDeltaTime, Space.Self);
        }
    }

    /// <summary>Destroys its GameObject after a fixed lifetime (group root cleanup).</summary>
    public sealed class VfxTimedDestroy : MonoBehaviour
    {
        private float _lifetime = 0.5f;
        private float _age;

        public void Initialize(float lifetime)
        {
            _lifetime = Mathf.Max(0.02f, lifetime);
            _age = 0f;
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            if (_age >= _lifetime) Destroy(gameObject);
        }
    }
}
