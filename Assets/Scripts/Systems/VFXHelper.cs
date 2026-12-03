using UnityEngine;
using UnityEngine.Rendering;

namespace Nyangrak
{
    /// <summary>
    /// Runtime-only visual effects helper. All materials, meshes and textures are
    /// generated procedurally, so the game needs no imported VFX assets.
    /// </summary>
    public static class VFXHelper
    {
        private static Font _floatingFont;
        private static Texture2D _softCircleTexture;
        private static Texture2D _ringTexture;
        private static Material _additiveParticleMaterial;
        private static Material _alphaParticleMaterial;
        private static AnimationCurve _shrinkCurve;
        private static AnimationCurve _growCurve;

        // ------------------------------------------------------------------
        // Materials
        // ------------------------------------------------------------------

        public static Material CreateUrpLitMaterial(Color baseColor, float metallic = 0f,
            float smoothness = 0.4f, Color? emission = null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Diffuse");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Hidden/InternalErrorShader");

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
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Hidden/InternalErrorShader");

            Material material = new Material(shader)
            {
                name = "Nyangrak_UrpUnlit"
            };

            SetMaterialColor(material, baseColor);
            return material;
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
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 6.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(color, Color.white, 0.45f), color);
            main.gravityModifier = 0.85f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = burstCount + 4;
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
            shape.radius = 0.08f;
            shape.radiusThickness = 1f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(CreateAlphaFadeGradient());

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, GetShrinkCurve());

            ConfigureParticleRenderer(go, true);
            AddFlashLight(go, color, 3.5f, 2.6f);

            ps.Play(true);
            Object.Destroy(go, 0.5f);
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

            Color leafGreen = new Color(0.30f, 1f, 0.42f);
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

            ConfigureParticleRenderer(go, true);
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

            ConfigureParticleRenderer(go, false);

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

            Material mat = CreateUrpUnlitMaterial(color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);

            int lines = Mathf.Clamp(clawCount, 1, 3);
            LineRenderer[] renderers = new LineRenderer[lines];
            const int segments = 14;

            for (int c = 0; c < lines; c++)
            {
                float offsetY = (c - (lines - 1) * 0.5f) * 0.14f;
                float r = radius * (1f - Mathf.Abs(c - (lines - 1) * 0.5f) * 0.08f);

                GameObject child = new GameObject($"ClawStreak_{c}");
                child.transform.SetParent(root.transform, false);
                LineRenderer lr = child.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = segments;
                lr.material = mat;
                lr.startColor = Color.Lerp(color, Color.white, 0.45f);
                lr.endColor = new Color(color.r, color.g, color.b, 0f);
                lr.startWidth = 0.04f;
                lr.endWidth = 0.01f;
                lr.widthCurve = new AnimationCurve(
                    new Keyframe(0f, 0.15f),
                    new Keyframe(0.5f, 1.0f),
                    new Keyframe(1f, 0.05f));
                lr.widthMultiplier = lines == 1 ? 0.24f : 0.11f;
                lr.numCapVertices = 3;

                for (int i = 0; i < segments; i++)
                {
                    float u = i / (float)(segments - 1);
                    float angle = Mathf.Lerp(-72f, 72f, u) * Mathf.Deg2Rad;
                    lr.SetPosition(i, new Vector3(Mathf.Sin(angle) * r, offsetY, Mathf.Cos(angle) * r * 0.85f));
                }
                renderers[c] = lr;
            }

            SlashArcRunner runner = root.AddComponent<SlashArcRunner>();
            runner.Init(renderers, mat, color, 0.18f);
        }

        // ------------------------------------------------------------------
        // Ground shockwave
        // ------------------------------------------------------------------

        public static void SpawnShockwaveRing(Vector3 pos, Color color, float maxRadius = 2.5f)
        {
            float radius = Mathf.Clamp(maxRadius, 0.1f, 50f);

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "VFX_ShockwaveRing";
            go.transform.position = pos + Vector3.up * 0.05f;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            Collider quadCollider = go.GetComponent<Collider>();
            if (quadCollider != null)
            {
                quadCollider.enabled = false;
                Object.Destroy(quadCollider);
            }

            MeshRenderer meshRenderer = go.GetComponent<MeshRenderer>();
            if (meshRenderer != null)
            {
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }

            Material material = CreateTransparentMaterial(Color.white, true, GetRingTexture());
            SetMaterialColor(material, color);

            if (meshRenderer != null) meshRenderer.sharedMaterial = material;

            VfxShockwaveRing ring = go.AddComponent<VfxShockwaveRing>();
            ring.Initialize(meshRenderer, material, color, 0.55f, radius);
        }

        // ------------------------------------------------------------------
        // Floating 3D text (Korean-safe dynamic OS font)
        // ------------------------------------------------------------------

        public static void SpawnFloatingText(Vector3 worldPos, string text, Color color)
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
            animator.Initialize(mainText, shadow, color, worldPos, 0.9f, 0.9f);
        }

        // ------------------------------------------------------------------
        // Internal helpers
        // ------------------------------------------------------------------

        internal static void SetMaterialColor(Material material, Color color)
        {
            if (material == null) return;

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_TintColor")) material.SetColor("_TintColor", color);
        }

        private static void ConfigureParticleRenderer(GameObject go, bool additive)
        {
            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr == null) return;

            psr.sharedMaterial = GetParticleMaterial(additive);
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.alignment = ParticleSystemRenderSpace.View;
            psr.sortingOrder = 20;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        private static void AddFlashLight(GameObject go, Color color, float intensity, float range)
        {
            Light flash = go.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = color;
            flash.intensity = intensity;
            flash.range = range;
            flash.shadows = LightShadows.None;

            VfxFlashLight fader = go.AddComponent<VfxFlashLight>();
            fader.Initialize(flash, intensity, 0.16f);
        }

        private static Gradient CreateAlphaFadeGradient()
        {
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

        private static Material CreateTransparentMaterial(Color tint, bool additive, Texture2D texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Additive");
            if (shader == null) shader = Shader.Find("Hidden/InternalErrorShader");

            Material material = new Material(shader)
            {
                name = "Nyangrak_VFX_Transparent"
            };

            SetMaterialColor(material, tint);

            if (texture != null)
            {
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            }

            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", additive ? 2f : 0f);
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", (float)CullMode.Off);
            if (material.HasProperty("_AlphaClip")) material.SetFloat("_AlphaClip", 0f);

            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;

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
            texture.Apply(false, false);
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
            texture.Apply(false, false);
            _ringTexture = texture;
            return texture;
        }

        private static Font GetFloatingFont()
        {
            if (_floatingFont != null) return _floatingFont;

            _floatingFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Malgun Gothic", "맑은 고딕", "Arial" }, 28);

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
        private MeshRenderer _renderer;
        private Material _material;
        private Color _color = Color.white;
        private float _duration = 0.55f;
        private float _maxDiameter = 5f;
        private float _age;

        public void Initialize(MeshRenderer ringRenderer, Material ringMaterial, Color color,
            float duration, float maxRadius)
        {
            _renderer = ringRenderer;
            _material = ringMaterial;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _maxDiameter = Mathf.Max(0.2f, maxRadius * 2f);
            _age = 0f;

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

            Color faded = _color;
            faded.a *= 1f - progress;
            VFXHelper.SetMaterialColor(_material, faded);

            if (progress >= 1f)
            {
                if (_material != null) Destroy(_material);
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (_renderer != null) _renderer = null;
        }
    }

    /// <summary>Rises, pops, fades and billboards floating combat text.</summary>
    public sealed class VfxFloatingTextAnimator : MonoBehaviour
    {
        private TextMesh _text;
        private TextMesh _shadow;
        private Color _color = Color.white;
        private Vector3 _startPosition;
        private float _lifetime = 0.9f;
        private float _riseHeight = 0.9f;
        private float _age;
        private Camera _camera;

        public void Initialize(TextMesh text, TextMesh shadow, Color color,
            Vector3 startPosition, float lifetime, float riseHeight)
        {
            _text = text;
            _shadow = shadow;
            _color = color;
            _startPosition = startPosition;
            _lifetime = Mathf.Max(0.15f, lifetime);
            _riseHeight = riseHeight;
            _age = 0f;
            _camera = Camera.main;

            transform.position = startPosition;
            ApplyVisuals(0f);
        }

        private void LateUpdate()
        {
            if (_text == null)
            {
                Destroy(gameObject);
                return;
            }

            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _lifetime);
            ApplyVisuals(progress);

            Camera camera = _camera != null ? _camera : (_camera = Camera.main);
            if (camera != null)
            {
                transform.rotation = camera.transform.rotation;
            }

            if (_age >= _lifetime)
            {
                Destroy(gameObject);
            }
        }

        private void ApplyVisuals(float progress)
        {
            float rise = _riseHeight * (1f - Mathf.Pow(1f - progress, 3f));
            transform.position = _startPosition + Vector3.up * rise;

            float pop = Mathf.Clamp01(_age / 0.12f);
            float popScale = Mathf.Lerp(0.5f, 1f, 1f - Mathf.Pow(1f - pop, 3f));
            float endShrink = Mathf.Lerp(1f, 0.9f, Mathf.Clamp01((progress - 0.7f) / 0.3f));
            transform.localScale = Vector3.one * (popScale * endShrink);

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

    /// <summary>Quick one-shot light pulse used by impact effects.</summary>
    public sealed class VfxFlashLight : MonoBehaviour
    {
        private Light _light;
        private float _startIntensity;
        private float _duration = 0.16f;
        private float _age;

        public void Initialize(Light targetLight, float startIntensity, float duration)
        {
            _light = targetLight;
            _startIntensity = startIntensity;
            _duration = Mathf.Max(0.02f, duration);
            _age = 0f;
        }

        private void Update()
        {
            if (_light == null)
            {
                Destroy(this);
                return;
            }

            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);
            _light.intensity = _startIntensity * (1f - progress);

            if (progress >= 1f) _light.enabled = false;
        }
    }

    internal sealed class SlashArcRunner : MonoBehaviour
    {
        private LineRenderer[] _renderers;
        private Material _material;
        private Color _baseColor;
        private float _duration = 0.18f;
        private float _elapsed;

        public void Init(LineRenderer[] renderers, Material material, Color baseColor, float duration)
        {
            _renderers = renderers;
            _material = material;
            _baseColor = baseColor;
            _duration = Mathf.Max(0.06f, duration);
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(_elapsed / _duration);

            float scale = Mathf.Lerp(0.75f, 1.28f, 1f - (1f - p) * (1f - p));
            transform.localScale = Vector3.one * scale;
            transform.Rotate(Vector3.up, 210f * Time.unscaledDeltaTime, Space.Self);

            float alpha = 1f - p * p;
            if (_renderers != null)
            {
                Color cStart = Color.Lerp(_baseColor, Color.white, 0.45f * alpha);
                cStart.a = alpha;
                Color cEnd = new Color(_baseColor.r, _baseColor.g, _baseColor.b, alpha * 0.25f);
                foreach (var lr in _renderers)
                {
                    if (lr == null) continue;
                    lr.startColor = cStart;
                    lr.endColor = cEnd;
                    lr.widthMultiplier = Mathf.Lerp(lr.widthMultiplier, 0.01f, p * 0.35f);
                }
            }

            if (p >= 1f)
            {
                if (_material != null) Object.Destroy(_material);
                Object.Destroy(gameObject);
            }
        }
    }
}
