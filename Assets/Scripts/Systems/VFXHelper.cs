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
        // Fast impact burst ring
        // ------------------------------------------------------------------

        public static void SpawnHitRing(Vector3 pos, Color color, float maxRadius = 1.6f)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "VFX_HitRing";
            go.transform.position = pos;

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

            VfxImpactRingRunner runner = go.AddComponent<VfxImpactRingRunner>();
            runner.Initialize(meshRenderer, material, color, 0.22f, Mathf.Clamp(maxRadius, 0.2f, 50f));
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
            Material[] materials = new Material[ringCount];
            float[] delays = new float[ringCount];

            for (int i = 0; i < ringCount; i++)
            {
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
                ring.name = $"ChiRing_{i}";
                ring.transform.SetParent(root.transform, false);
                ring.transform.localPosition = Vector3.zero;
                ring.transform.localRotation = Quaternion.identity;
                ring.transform.localScale = new Vector3(0.55f, 0.55f, 1f);

                Collider quadCollider = ring.GetComponent<Collider>();
                if (quadCollider != null)
                {
                    quadCollider.enabled = false;
                    Object.Destroy(quadCollider);
                }

                MeshRenderer meshRenderer = ring.GetComponent<MeshRenderer>();
                if (meshRenderer != null)
                {
                    meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    meshRenderer.receiveShadows = false;
                }

                Material material = CreateTransparentMaterial(Color.white, true, GetRingTexture());
                SetMaterialColor(material, color);
                if (meshRenderer != null) meshRenderer.sharedMaterial = material;

                rings[i] = ring.transform;
                materials[i] = material;
                delays[i] = i * 0.055f;
            }

            VfxChiWaveRunner runner = root.AddComponent<VfxChiWaveRunner>();
            runner.Initialize(rings, materials, color, travelRange, duration, delays);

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

            // 발밑의 (거의) 수평 링 + 허리 높이에서 38° 기울어진 링.
            // 두 링은 플레이어의 수직 축을 중심으로 서로 반대로 선회하며 돌아간다.
            Transform ringLow = CreateAuraRing(root.transform, "AuraRing_Low",
                new Vector3(0f, -0.82f, 0f), Quaternion.Euler(80f, 0f, 0f), color,
                out Material lowMaterial);

            Transform ringTilt = CreateAuraRing(root.transform, "AuraRing_Tilt",
                new Vector3(0f, 0.02f, 0f), Quaternion.Euler(38f, 0f, 0f), color,
                out Material tiltMaterial);

            VfxParryAuraRunner runner = root.AddComponent<VfxParryAuraRunner>();
            runner.Initialize(ringLow, ringTilt, lowMaterial, tiltMaterial, color, life);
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

            GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "SpeedySilhouette";
            capsule.transform.SetParent(root.transform, false);
            capsule.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            capsule.transform.localRotation = Quaternion.identity;
            capsule.transform.localScale = new Vector3(0.66f, 0.9f, 0.66f);

            Collider capsuleCollider = capsule.GetComponent<Collider>();
            if (capsuleCollider != null)
            {
                capsuleCollider.enabled = false;
                Object.Destroy(capsuleCollider);
            }

            Color bodyColor = color;
            bodyColor.a = 0.42f;

            Material bodyMaterial = CreateTransparentMaterial(bodyColor, false, null);
            MeshRenderer capsuleRenderer = capsule.GetComponent<MeshRenderer>();
            if (capsuleRenderer != null)
            {
                capsuleRenderer.sharedMaterial = bodyMaterial;
                capsuleRenderer.shadowCastingMode = ShadowCastingMode.Off;
                capsuleRenderer.receiveShadows = false;
            }

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ring.name = "SpeedRing";
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.05f, 0f);

            Collider ringCollider = ring.GetComponent<Collider>();
            if (ringCollider != null)
            {
                ringCollider.enabled = false;
                Object.Destroy(ringCollider);
            }

            Color ringColor = color;
            ringColor.a = 0.8f;
            Material ringMaterial = CreateTransparentMaterial(Color.white, true, GetRingTexture());
            SetMaterialColor(ringMaterial, ringColor);

            MeshRenderer ringRenderer = ring.GetComponent<MeshRenderer>();
            if (ringRenderer != null)
            {
                ringRenderer.sharedMaterial = ringMaterial;
                ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
                ringRenderer.receiveShadows = false;
            }

            VfxAfterimageRunner runner = root.AddComponent<VfxAfterimageRunner>();
            runner.Initialize(bodyMaterial, bodyColor, ring.transform, ringMaterial, ringColor, 0.25f);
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

            LineRenderer[] lines = new LineRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject lineObj = new GameObject($"Cross_{i}");
                lineObj.transform.SetParent(root.transform, false);

                LineRenderer lr = lineObj.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.material = material;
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

        /// <summary>링 텍스처 쿼드 한 장을 만들어 부모 아래에 배치하고 머티리얼을 반환한다.</summary>
        private static Transform CreateAuraRing(Transform parent, string ringName, Vector3 localPos,
            Quaternion localRot, Color color, out Material material)
        {
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ring.name = ringName;
            ring.transform.SetParent(parent, false);
            ring.transform.localPosition = localPos;
            ring.transform.localRotation = localRot;
            ring.transform.localScale = new Vector3(1.5f, 1.5f, 1f);

            Collider quadCollider = ring.GetComponent<Collider>();
            if (quadCollider != null)
            {
                quadCollider.enabled = false;
                Object.Destroy(quadCollider);
            }

            MeshRenderer meshRenderer = ring.GetComponent<MeshRenderer>();
            if (meshRenderer != null)
            {
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }

            material = CreateTransparentMaterial(Color.white, true, GetRingTexture());
            SetMaterialColor(material, color);
            if (meshRenderer != null) meshRenderer.sharedMaterial = material;

            return ring.transform;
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
        private float _baseScale = 1f;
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
        private MeshRenderer _renderer;
        private Material _material;
        private Color _color = Color.white;
        private float _duration = 0.22f;
        private float _maxRadius = 1.6f;
        private float _age;

        public void Initialize(MeshRenderer ringRenderer, Material ringMaterial, Color color,
            float duration, float maxRadius)
        {
            _renderer = ringRenderer;
            _material = ringMaterial;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _maxRadius = Mathf.Max(0.15f, maxRadius);
            _age = 0f;

            transform.localScale = new Vector3(0.15f, 0.15f, 1f);
            VFXHelper.SetMaterialColor(_material, _color);

            FaceCamera();
        }

        private void FaceCamera()
        {
            Camera cam = Camera.main;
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

    /// <summary>Fading dodge silhouette plus an expanding speed ring.</summary>
    public sealed class VfxAfterimageRunner : MonoBehaviour
    {
        private Material _bodyMaterial;
        private Color _bodyColor = Color.white;
        private Transform _ring;
        private Material _ringMaterial;
        private Color _ringColor = Color.white;
        private float _duration = 0.25f;
        private float _age;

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

                Camera cam = Camera.main;
                if (cam != null) _ring.rotation = cam.transform.rotation;
            }

            if (progress >= 1f)
            {
                if (_bodyMaterial != null) Destroy(_bodyMaterial);
                if (_ringMaterial != null) Destroy(_ringMaterial);
                Destroy(gameObject);
            }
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
        }

        private void LateUpdate()
        {
            _age += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_age / _duration);

            // Two quick flickers so it reads as a warning, not a steady glow.
            float flicker = Mathf.Abs(Mathf.Sin(progress * Mathf.PI * 4f));
            float pump = Mathf.Lerp(1f, 1.35f, flicker);
            transform.localScale = Vector3.one * pump;

            Camera cam = Camera.main;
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

            if (progress >= 1f)
            {
                if (_material != null) Destroy(_material);
                Destroy(gameObject);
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

    /// <summary>전방으로 흐르며 커지고 사라지는 장풍 링 3장을 구동한다.</summary>
    public sealed class VfxChiWaveRunner : MonoBehaviour
    {
        private Transform[] _rings;
        private Material[] _materials;
        private float[] _delays;
        private Color _color = Color.white;
        private float _range = 4.5f;
        private float _duration = 0.34f;
        private float _age;
        private bool _cleanedUp;

        public void Initialize(Transform[] rings, Material[] materials, Color color,
            float range, float duration, float[] delays)
        {
            _rings = rings;
            _materials = materials;
            _delays = delays;
            _color = color;
            _range = Mathf.Max(0.5f, range);
            _duration = Mathf.Max(0.05f, duration);
            _age = 0f;
            _cleanedUp = false;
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

                    Material material = _materials != null && i < _materials.Length ? _materials[i] : null;
                    if (material != null)
                    {
                        Color faded = _color;
                        faded.a = _color.a * (1f - progress) * (1f - progress);
                        VFXHelper.SetMaterialColor(material, faded);
                    }
                }
            }

            if (!_cleanedUp && _age >= lastDelay + _duration)
            {
                Cleanup();
            }
        }

        private void Cleanup()
        {
            _cleanedUp = true;

            if (_materials != null)
            {
                for (int i = 0; i < _materials.Length; i++)
                {
                    if (_materials[i] != null) Destroy(_materials[i]);
                }
            }

            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            // 안전망: 파괴 경로가 겹쳐도 머티리얼이 누수되지 않도록 한다.
            if (!_cleanedUp && _materials != null)
            {
                for (int i = 0; i < _materials.Length; i++)
                {
                    if (_materials[i] != null) Destroy(_materials[i]);
                }
            }
        }
    }

    /// <summary>반격 오라: 두 링이 서로 반대로 선회하며 부드럽게 맥동하다 사라진다.</summary>
    public sealed class VfxParryAuraRunner : MonoBehaviour
    {
        private Transform _ringLow;
        private Transform _ringTilt;
        private Material _lowMaterial;
        private Material _tiltMaterial;
        private Color _color = Color.white;
        private float _duration = 0.65f;
        private Vector3 _lowOffset = new Vector3(0.2f, -0.82f, 0f);
        private float _lowYaw;
        private float _tiltYaw;
        private float _age;

        public void Initialize(Transform ringLow, Transform ringTilt, Material lowMaterial,
            Material tiltMaterial, Color color, float duration)
        {
            _ringLow = ringLow;
            _ringTilt = ringTilt;
            _lowMaterial = lowMaterial;
            _tiltMaterial = tiltMaterial;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);
            _lowYaw = 0f;
            _tiltYaw = 0f;
            _age = 0f;

            if (_ringLow != null)
            {
                _lowOffset = new Vector3(0.2f, _ringLow.localPosition.y, 0f);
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

            // 링은 방사 대칭이라 제자리 자전이 보이지 않는다.
            // 수직 축을 중심으로 서로 반대 방향으로 선회시켜 회전이 읽히게 한다.
            float spin = 360f * Time.unscaledDeltaTime;
            _lowYaw = Mathf.Repeat(_lowYaw + spin, 360f);
            _tiltYaw = Mathf.Repeat(_tiltYaw - spin, 360f);

            Quaternion lowYawRot = Quaternion.AngleAxis(_lowYaw, Vector3.up);
            Quaternion tiltYawRot = Quaternion.AngleAxis(_tiltYaw, Vector3.up);

            if (_ringLow != null)
            {
                _ringLow.localScale = new Vector3(1.5f * scale, 1.5f * scale, 1f);
                _ringLow.localPosition = lowYawRot * _lowOffset;
                _ringLow.localRotation = lowYawRot * Quaternion.Euler(80f, 0f, 0f);
            }

            if (_ringTilt != null)
            {
                _ringTilt.localScale = new Vector3(1.35f * scale, 1.35f * scale, 1f);

                // 기울기를 천천히 흔들어 태극 문양처럼 일렁이게 한다.
                float tiltX = 38f + Mathf.Sin(progress * Mathf.PI * 2f) * 8f;
                _ringTilt.localRotation = tiltYawRot * Quaternion.Euler(tiltX, 0f, 0f);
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

            if (progress >= 1f)
            {
                if (_lowMaterial != null) Destroy(_lowMaterial);
                if (_tiltMaterial != null) Destroy(_tiltMaterial);
                Destroy(gameObject);
            }
        }
    }
}
