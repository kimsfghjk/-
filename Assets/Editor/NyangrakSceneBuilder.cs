#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Nyangrak.Editor;

namespace Nyangrak.EditorTools
{
    public static class NyangrakSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/NyangrakMain.unity";
        private const string MatFolder = "Assets/Materials/Nyangrak";
        private const string ArtFolder = "Assets/Art";
        private const string KittyFbxPath = "Assets/Art/StrayCat/Meshes/Kitty_001.fbx";
        private const string KittyFurMeshPath = "Assets/Art/StrayCat/Kitty_Fur.asset";
        private const string KittyControllerPath = "Assets/Art/StrayCat/Animations/Kitty.controller";
        private const string CatCollarMeshPath = "Assets/Art/StrayCat/CatCollar.asset";

        /// <summary>캠페인 밸런스 데이터 에셋 경로 (NyangrakResourcePaths 기준 파생).</summary>
        private static string CampaignBalanceAssetPath =>
            "Assets/Resources/" + NyangrakResourcePaths.CampaignBalanceAssetPath + ".asset";

        /// <summary>상점 카탈로그 데이터 에셋 경로 (NyangrakResourcePaths 기준 파생).</summary>
        private static string ShopCatalogAssetPath =>
            "Assets/Resources/" + NyangrakResourcePaths.ShopCatalogAssetPath + ".asset";

        private static void WarnIfLayerMissing(string layerName, int layer)
        {
            if (layer < 0)
            {
                Debug.LogWarning("[NyangrakSceneBuilder] TagManager에 '" + layerName +
                                 "' 레이어가 정의되어 있지 않아 레이어 할당이 생략됩니다.");
            }
        }

        /// <summary>UI 표시용 단축키 라벨: 현재 바인딩 표시 문자열 → GameplayRules 상수 폴백.</summary>
        private static string KeyLabel(string actionName, string fallback)
        {
            return NyangrakInput.GetDisplayLabel(actionName, fallback);
        }

        private static readonly Dictionary<string, Material> MatCache = new Dictionary<string, Material>();
        private static Sprite _whiteSprite;
        private static Mesh _kittyHeadMesh;
        private static Mesh _bipedalBackHeadCapMesh;
        private static Mesh _bipedalTorsoMesh;
        private static Mesh _bipedalUpperArmMesh;
        private static Mesh _bipedalForearmPawMesh;
        private static Mesh _bipedalThighMesh;
        private static Mesh _bipedalShinFootMesh;
        private static readonly Mesh[] _bipedalTailMeshes = new Mesh[5];

        [MenuItem("Nyangrak/Build Complete Game Scene")]
        public static void BuildCompleteGameScene()
        {
            MatCache.Clear();
            EnsureDirectories();
            _whiteSprite = EnsureWhiteSprite();

            // 0. 데이터 에셋(ShopCatalog / CampaignBalance / AudioLibrary / VfxTextureCatalog)을 먼저 보증한다.
            NyangrakDataAssetGenerator.EnsureAllDataAssets(false);
            WarnIfLayerMissing(NyangrakLayers.PlayerLayerName, NyangrakLayers.PlayerLayer);
            WarnIfLayerMissing(NyangrakLayers.EnemyLayerName, NyangrakLayers.EnemyLayer);
            WarnIfLayerMissing(NyangrakLayers.InteractableLayerName, NyangrakLayers.InteractableLayer);

            // Generate all procedural PBR textures & sculpted 3D meshes (cached if already built)
            NyangrakTextureFactory.EnsureAllTextures(false);
            NyangrakMeshFactory.EnsureAllMeshes(false);
            _kittyHeadMesh = NyangrakBipedalCatMeshFactory.GetKittyHeadOnlyMesh(KittyFbxPath);
            _bipedalBackHeadCapMesh = NyangrakBipedalCatMeshFactory.GetBipedalBackHeadCapMesh();
            _bipedalTorsoMesh = NyangrakBipedalCatMeshFactory.GetBipedalTorsoMesh();
            _bipedalUpperArmMesh = NyangrakBipedalCatMeshFactory.GetBipedalUpperArmMesh();
            _bipedalForearmPawMesh = NyangrakBipedalCatMeshFactory.GetBipedalForearmPawMesh();
            _bipedalThighMesh = NyangrakBipedalCatMeshFactory.GetBipedalThighMesh();
            _bipedalShinFootMesh = NyangrakBipedalCatMeshFactory.GetBipedalShinFootMesh();
            for (int ti = 0; ti < 5; ti++)
                _bipedalTailMeshes[ti] = NyangrakBipedalCatMeshFactory.GetBipedalTailSegMesh(ti);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // NewScene()이 미참조 에셋을 언로드하므로, 씬 생성 직후에 CampaignBalance.asset을 로드한다.
            CampaignBalanceAsset campaignBalance =
                AssetDatabase.LoadAssetAtPath<CampaignBalanceAsset>(CampaignBalanceAssetPath);
            if (campaignBalance == null)
            {
                Debug.LogError("[NyangrakSceneBuilder] CampaignBalance.asset 로드 실패 — 메모리 기본값으로 폴백합니다. " +
                               CampaignBalanceAssetPath + " 생성을 확인하십시오.");
                campaignBalance = ScriptableObject.CreateInstance<CampaignBalanceAsset>();
            }

            // 1. Sunset Skybox, Lighting & URP Bloom/Tonemapping Volume
            SetupLightingAndAtmosphere();

            // 2. Managers & Camera (with URP Post-Processing enabled)
            GameObject managersRoot = new GameObject("--- MANAGERS ---");
            GameManager gm = managersRoot.AddComponent<GameManager>();

            // Keep the audio singleton on its own root: SoundManager calls
            // DontDestroyOnLoad(gameObject), which would otherwise keep the
            // GameManager (and its stale scene references) alive across restarts.
            GameObject soundObj = new GameObject("SoundManager");
            soundObj.AddComponent<SoundManager>();

            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            Camera cam = camObj.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 58f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 240f;
            UniversalAdditionalCameraData camData = camObj.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            camObj.AddComponent<AudioListener>();
            ThirdPersonCamera tpc = camObj.AddComponent<ThirdPersonCamera>();
            gm.cameraController = tpc;

            // 3. Detailed Korean Back-Alley ('실외기 뒷골목' — 5-Zone Grand Campaign)
            GameObject envRoot = new GameObject("--- ENVIRONMENT (실외기 뒷골목) ---");
            BuildAlleyEnvironment(envRoot.transform);

            // 4. Reusable Sculpted Templates (Box-Helmet Ally Cat & Crimped Bottle Cap)
            GameObject templatesRoot = new GameObject("--- TEMPLATES ---");
            GameObject allyTemplate = BuildAllyCatTemplate(templatesRoot.transform);
            allyTemplate.SetActive(false);
            gm.allyCatTemplate = allyTemplate;

            GameObject capTemplate = BuildBottleCapTemplate(templatesRoot.transform, campaignBalance.defaultCapTemplateValue);
            capTemplate.SetActive(false);
            gm.bottleCapTemplate = capTemplate;

            // 4.5 Bonus Golden Bottle Caps atop Parkour Catwalks & Platforms
            // 보너스 병뚜껑 가치는 CampaignBalanceAsset.bonusCapValueSmall/Large에서 읽는다.
            int capSmall = campaignBalance.bonusCapValueSmall;
            int capLarge = campaignBalance.bonusCapValueLarge;
            Transform bonusCapsRoot = new GameObject("BonusParkourCaps").transform;
            bonusCapsRoot.SetParent(envRoot.transform, false);
            PlaceBonusBottleCap(bonusCapsRoot, capTemplate, "BonusCap_Z3_Catwalk2", new Vector3(33.5f, 3.95f, 41.9f), capSmall);
            PlaceBonusBottleCap(bonusCapsRoot, capTemplate, "BonusCap_Z3_Catwalk3", new Vector3(41.5f, 4.65f, 41.9f), capLarge);
            PlaceBonusBottleCap(bonusCapsRoot, capTemplate, "BonusCap_Z3_CenterPocha", new Vector3(35.5f, 2.75f, 33.8f), capSmall);
            PlaceBonusBottleCap(bonusCapsRoot, capTemplate, "BonusCap_Z4_WallRunW1", new Vector3(36.1f, 2.95f, 19.2f), capSmall);
            PlaceBonusBottleCap(bonusCapsRoot, capTemplate, "BonusCap_Z4_WallRunE1", new Vector3(49.9f, 4.05f, 13.8f), capSmall);
            PlaceBonusBottleCap(bonusCapsRoot, capTemplate, "BonusCap_Z5_CornerDeckNW", new Vector3(64.0f, 2.75f, 14.5f), capSmall);

            // 5. Zone Barricades (Zone 1->2, Zone 3->4, Zone 4->Outpost)
            ZoneBarricade barricade1 = BuildBarricade(envRoot.transform, "ZoneBarricade_Z1", new Vector3(0f, 0f, 24.5f), Quaternion.identity, 11f);
            gm.zoneBarricade = barricade1;
            ZoneBarricade barricade3 = BuildBarricade(envRoot.transform, "ZoneBarricade_Z3", new Vector3(43f, 0f, 25.0f), Quaternion.identity, 16f);
            ZoneBarricade barricade4 = BuildBarricade(envRoot.transform, "ZoneBarricade_Z4", new Vector3(51.0f, 0f, 3.0f), Quaternion.Euler(0f, 90f, 0f), 14f);

            // 6. Player ('나비')
            GameObject charsRoot = new GameObject("--- CHARACTERS ---");
            GameObject playerObj = BuildPlayerNabi(charsRoot.transform, new Vector3(0f, 0.02f, 0.8f));
            gm.player = playerObj.GetComponent<PlayerController>();
            gm.playerCombat = playerObj.GetComponent<PlayerCombat>();
            tpc.target = playerObj.transform;

            // 7. Zone 1, 3, 4 Enemies, Elite Captain, Mid-Boss & ZoneEncounters (CampaignBalance.asset 구동)
            GameObject encountersRoot = new GameObject("--- ENCOUNTERS ---");
            BuildCampaignEncounters(encountersRoot.transform, charsRoot.transform, campaignBalance,
                barricade1, barricade3, barricade4);

            // 8. Shop 1 (Zone 2) & Shop 2 (Zone 4 Outpost before Final Boss)
            BuildShopStallAndNpc(envRoot.transform, charsRoot.transform,
                "Yangmal_BlackMarketStall", "NPC_Yangmal_Shop",
                new Vector3(4.5f, 0f, 38.2f), Quaternion.identity, "양말이 암시장 [G]");
            BuildShopStallAndNpc(envRoot.transform, charsRoot.transform,
                "Yangmal_OutpostStall", "NPC_Yangmal_Outpost",
                new Vector3(56.0f, 0f, 8.6f), Quaternion.identity, "양말이 출장점 [G]");

            // 9. Zone 5 Final Boss ('골목대장 뚱호') + Phase-2 Escort Summons + Arena Trigger
            //    보스 스탯·위치·스케일·배너·초상화 키는 CampaignBalanceAsset.finalBossDtungho에서 읽는다.
            BossUnitSpec finalBossSpec = campaignBalance.finalBossDtungho;
            if (finalBossSpec == null)
            {
                Debug.LogError("[NyangrakSceneBuilder] finalBossDtungho 스펙이 비어 있습니다.");
                finalBossSpec = new BossUnitSpec();
            }
            ResolveCatVisuals(finalBossSpec.furStyle, false, true,
                out _, out Color bossBelly, out Color bossEye, out CatAccessoryStyle bossAccessory);
            BossAI finalBoss = BuildBossCat(
                charsRoot.transform,
                finalBossSpec.objectName,
                finalBossSpec.spawnPosition,
                Quaternion.Euler(0f, -90f, 0f),
                finalBossSpec.scale,
                finalBossSpec.furStyle,
                bossBelly,
                bossEye,
                bossAccessory,
                bossName: finalBossSpec.bossName,
                isFinalBoss: finalBossSpec.isFinalBoss,
                maxHP: finalBossSpec.maxHp,
                moveSpeed: finalBossSpec.moveSpeed,
                chargeSpeed: finalBossSpec.chargeSpeed,
                punchDamage: finalBossSpec.punchDamage,
                punchDamagePhase2: finalBossSpec.punchDamagePhase2,
                bottleCapDrop: finalBossSpec.bottleCapDrop,
                introBanner: finalBossSpec.introBanner,
                phase2Banner: finalBossSpec.phase2Banner);
            finalBoss.portraitResourceName = finalBossSpec.portraitResourceName;

            // 2페이즈 호위대 2마리도 데이터 에셋 스펙으로 생성한다.
            EnemyUnitSpec[] summonSpecs = campaignBalance.finalBossPhase2Summons;
            if (summonSpecs == null || summonSpecs.Length == 0)
            {
                Debug.LogWarning("[NyangrakSceneBuilder] finalBossPhase2Summons가 비어 있어 2페이즈 호위대 없이 진행합니다.");
            }
            List<EnemyAI> phase2Summons = new List<EnemyAI>();
            for (int si = 0; si < summonSpecs.Length; si++)
            {
                EnemyUnitSpec summonSpec = summonSpecs[si];
                if (summonSpec == null) continue;

                ResolveCatVisuals(summonSpec.furStyle, summonSpec.isElite, false,
                    out Color summonFur, out Color summonBelly, out Color summonEye, out CatAccessoryStyle summonAccessory);
                GameObject summonObj = BuildEnemyCat(
                    charsRoot.transform,
                    summonSpec.unitName,
                    summonSpec.spawnPosition,
                    summonSpec.furStyle,
                    summonFur,
                    summonBelly,
                    summonEye,
                    summonAccessory,
                    scale: summonSpec.scale,
                    maxHp: summonSpec.maxHp,
                    damage: summonSpec.damage,
                    speed: summonSpec.speed,
                    caps: summonSpec.bottleCapDrop,
                    isElite: summonSpec.isElite,
                    title: summonSpec.enemyTitle,
                    isZone1Enemy: false,
                    yaw: summonSpec.yaw);
                summonObj.SetActive(false);
                phase2Summons.Add(summonObj.GetComponent<EnemyAI>());
            }
            finalBoss.phase2Summons = phase2Summons.ToArray();

            gm.boss = finalBoss;
            BuildBossArenaTrigger(envRoot.transform, finalBoss);

            // 10. Complete UI Canvas (Title, HUD, Shop, Boss Bar, Victory, Game Over)
            BuildUICanvas(finalBoss.maxHP);

            // 10.5 Save scene to disk BEFORE baking NavMesh so Unity never opens
            // the modal "The untitled scene needs saving" dialog, then save again with NavMesh linked.
            EditorSceneManager.SaveScene(scene, ScenePath);
#pragma warning disable CS0618
            UnityEditor.AI.NavMeshBuilder.BuildNavMesh();
#pragma warning restore CS0618

            // 11. Save Scene & Register in Build Settings
            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterSceneInBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[NyangrakSceneBuilder] Built high-quality sculpted Nyangrak scene at " + ScenePath);
        }

        private enum CatAccessoryStyle
        {
            None,
            HeroScarf,
            PunkCollar,
            ScarredThug,
            TuxedoBowTie,
            MerchantYangmal,
            BossDtungho,
            BoxHelmetAlly
        }

        private static void EnsureDirectories()
        {
            if (!Directory.Exists("Assets/Scenes")) Directory.CreateDirectory("Assets/Scenes");
            if (!Directory.Exists(MatFolder)) Directory.CreateDirectory(MatFolder);
            if (!Directory.Exists(ArtFolder)) Directory.CreateDirectory(ArtFolder);
        }

        private static Sprite EnsureWhiteSprite()
        {
            string texPath = ArtFolder + "/WhiteSquare.png";
            if (!File.Exists(texPath))
            {
                Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                Color[] pixels = new Color[16];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
                tex.SetPixels(pixels);
                tex.Apply();
                File.WriteAllBytes(texPath, tex.EncodeToPNG());
                AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spritePixelsPerUnit = 4f;
                importer.filterMode = FilterMode.Point;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(texPath);
        }

        private static Material GetMat(
            string name,
            Color baseColor,
            float metallic = 0f,
            float smoothness = 0.35f,
            Color? emission = null,
            Texture2D albedoTex = null,
            Texture2D normalTex = null,
            Vector2? tiling = null,
            float bumpScale = 1.0f)
        {
            if (MatCache.TryGetValue(name, out Material cached) && cached != null)
                return cached;

            string path = $"{MatFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(NyangrakShaders.UrpLitShaderName);
            if (shader == null)
            {
                Debug.LogWarning("[NyangrakSceneBuilder] " + NyangrakShaders.UrpLitShaderName +
                                 " 셰이더를 찾지 못해 " + NyangrakShaders.StandardShaderName + "로 폴백합니다.");
                shader = Shader.Find(NyangrakShaders.StandardShaderName);
            }
            if (shader == null)
            {
                Debug.LogError("[NyangrakSceneBuilder] 표준 셰이더를 전혀 찾지 못했습니다: " +
                               NyangrakShaders.UrpLitShaderName + " / " + NyangrakShaders.StandardShaderName);
                shader = Shader.Find(NyangrakShaders.InternalErrorShaderName);
            }

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.color = baseColor;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedoTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", albedoTex);

            if (tiling.HasValue)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", tiling.Value);
                if (mat.HasProperty("_MainTex")) mat.SetTextureScale("_MainTex", tiling.Value);
            }

            if (normalTex != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normalTex);
                mat.SetFloat("_BumpScale", bumpScale);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                if (albedoTex != null && mat.HasProperty("_EmissionMap"))
                {
                    mat.SetTexture("_EmissionMap", albedoTex);
                }
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", Color.black);
                mat.DisableKeyword("_EMISSION");
            }

            EditorUtility.SetDirty(mat);
            MatCache[name] = mat;
            return mat;
        }

        private static void SetupLightingAndAtmosphere()
        {
            // Sunset Procedural Skybox
            Shader skyShader = Shader.Find(NyangrakShaders.SkyboxProceduralShaderName);
            if (skyShader != null)
            {
                string skyPath = $"{MatFolder}/SunsetSkybox.mat";
                Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
                if (skyMat == null)
                {
                    skyMat = new Material(skyShader);
                    AssetDatabase.CreateAsset(skyMat, skyPath);
                }
                else
                {
                    skyMat.shader = skyShader;
                }

                if (skyMat.HasProperty("_SunSize")) skyMat.SetFloat("_SunSize", 0.08f);
                if (skyMat.HasProperty("_SunSizeConvergence")) skyMat.SetFloat("_SunSizeConvergence", 5f);
                if (skyMat.HasProperty("_AtmosphereThickness")) skyMat.SetFloat("_AtmosphereThickness", 2.4f);
                if (skyMat.HasProperty("_SkyTint")) skyMat.SetColor("_SkyTint", new Color(0.46f, 0.25f, 0.48f));
                if (skyMat.HasProperty("_GroundColor")) skyMat.SetColor("_GroundColor", new Color(0.22f, 0.12f, 0.16f));
                if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 1.3f);
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }
            else
            {
                Debug.LogError("[NyangrakSceneBuilder] Skybox 셰이더를 찾지 못했습니다: " +
                               NyangrakShaders.SkyboxProceduralShaderName);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.44f, 0.42f);
            RenderSettings.ambientEquatorColor = new Color(0.50f, 0.30f, 0.32f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.16f, 0.22f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.30f, 0.16f, 0.22f);
            RenderSettings.fogDensity = 0.0075f;

            // Main Sunset Directional Light
            GameObject sunObj = new GameObject("Sunset Directional Light");
            Light sun = sunObj.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.60f, 0.28f);
            sun.intensity = 2.15f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.72f;
            sunObj.transform.rotation = Quaternion.Euler(46f, -22f, 0f);
            RenderSettings.sun = sun;

            // Subtle Cool Rim Fill Light from opposite twilight sky
            GameObject rimObj = new GameObject("Twilight Rim Light");
            Light rim = rimObj.AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.color = new Color(0.48f, 0.42f, 0.85f);
            rim.intensity = 0.45f;
            rim.shadows = LightShadows.None;
            rimObj.transform.rotation = Quaternion.Euler(32f, 155f, 0f);

            // URP Global Post-Processing Volume (Bloom + ACES Tonemapping + Vignette)
            GameObject volObj = new GameObject("Global PostProcess Volume");
            Volume vol = volObj.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 5f;

            string profilePath = "Assets/Settings/NyangrakVolumeProfile.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
            bloom.active = true;
            bloom.threshold.Override(0.92f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.65f);
            bloom.highQualityFiltering.Override(true);

            if (!profile.TryGet(out Tonemapping tone)) tone = profile.Add<Tonemapping>(true);
            tone.active = true;
            tone.mode.Override(TonemappingMode.ACES);

            if (!profile.TryGet(out Vignette vig)) vig = profile.Add<Vignette>(true);
            vig.active = true;
            vig.intensity.Override(0.20f);
            vig.smoothness.Override(0.35f);

            EditorUtility.SetDirty(profile);
            vol.sharedProfile = profile;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, bool isStatic = true, bool collider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider)
            {
                Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            if (isStatic) go.isStatic = true;
            return go;
        }

        private static GameObject CreateMeshPart(
            Mesh mesh,
            Transform parent,
            string name,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Material mat,
            bool isStatic = false,
            bool addBoxCollider = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            if (addBoxCollider)
            {
                go.AddComponent<BoxCollider>();
            }
            if (isStatic) go.isStatic = true;
            return go;
        }

        private static void BuildAlleyEnvironment(Transform root)
        {
            Texture2D brickTex = NyangrakTextureFactory.GetBrickAlbedo();
            Texture2D brickNorm = NyangrakTextureFactory.GetBrickNormal();
            Texture2D concTex = NyangrakTextureFactory.GetConcreteAlbedo();
            Texture2D concNorm = NyangrakTextureFactory.GetConcreteNormal();
            Texture2D asphaltTex = NyangrakTextureFactory.GetAsphaltAlbedo();
            Texture2D asphaltNorm = NyangrakTextureFactory.GetAsphaltNormal();
            Texture2D cardTex = NyangrakTextureFactory.GetCardboardAlbedo();
            Texture2D cardNorm = NyangrakTextureFactory.GetCardboardNormal();
            Texture2D acTex = NyangrakTextureFactory.GetACLouverAlbedo();
            Texture2D acNorm = NyangrakTextureFactory.GetACLouverNormal();

            Material asphaltZ1 = GetMat("Asphalt_Z1", Color.white, 0.05f, 0.48f, null, asphaltTex, asphaltNorm, new Vector2(2.4f, 6.5f), 0.9f);
            Material asphaltZ2 = GetMat("Asphalt_Z2", Color.white, 0.05f, 0.48f, null, asphaltTex, asphaltNorm, new Vector2(5.5f, 3.5f), 0.9f);
            Material asphaltZ3 = GetMat("Asphalt_Z3", Color.white, 0.05f, 0.50f, null, asphaltTex, asphaltNorm, new Vector2(6.5f, 4.0f), 0.9f);
            Material asphaltZ4 = GetMat("Asphalt_Z4", Color.white, 0.05f, 0.50f, null, asphaltTex, asphaltNorm, new Vector2(3.5f, 6.8f), 0.9f);
            Material asphaltOutpost = GetMat("Asphalt_Outpost", Color.white, 0.05f, 0.48f, null, asphaltTex, asphaltNorm, new Vector2(2.4f, 3.2f), 0.9f);
            Material asphaltBoss = GetMat("Asphalt_Boss", Color.white, 0.05f, 0.52f, null, asphaltTex, asphaltNorm, new Vector2(6.0f, 6.0f), 0.9f);
            Material parkourDeckMat = GetMat("ParkourDeck_Steel", new Color(0.28f, 0.34f, 0.42f), 0.65f, 0.55f, new Color(0.05f, 0.14f, 0.22f), concTex, concNorm, new Vector2(2f, 1f), 1.0f);
            Material pochaCanopyMat = GetMat("PochaCanopy_Deck", Color.white, 0.05f, 0.35f, new Color(0.18f, 0.06f, 0.03f), NyangrakTextureFactory.GetAwningStripeAlbedo(), null, new Vector2(2f, 2f));

            Material brickLong = GetMat("BrickWall_Long", new Color(0.95f, 0.88f, 0.85f), 0f, 0.25f, null, brickTex, brickNorm, new Vector2(9f, 2.4f), 1.35f);
            Material brickMed = GetMat("BrickWall_Med", new Color(0.95f, 0.88f, 0.85f), 0f, 0.25f, null, brickTex, brickNorm, new Vector2(6f, 2.4f), 1.35f);
            Material concLong = GetMat("ConcreteWall_Long", new Color(0.9f, 0.88f, 0.9f), 0f, 0.22f, null, concTex, concNorm, new Vector2(7f, 2.2f), 1.15f);
            Material concMed = GetMat("ConcreteWall_Med", new Color(0.9f, 0.88f, 0.9f), 0f, 0.22f, null, concTex, concNorm, new Vector2(4f, 2.2f), 1.15f);
            Material curbMat = GetMat("Curb_Concrete", new Color(0.75f, 0.74f, 0.72f), 0f, 0.25f, null, concTex, concNorm, new Vector2(8f, 0.5f), 0.8f);
            Material parapetMat = GetMat("RoofParapet", new Color(0.24f, 0.22f, 0.25f), 0.1f, 0.35f);
            Material dadoMat = GetMat("WallDado", new Color(0.28f, 0.27f, 0.30f), 0.05f, 0.3f, null, concTex, concNorm, new Vector2(8f, 0.6f), 0.9f);

            Material cardboard = GetMat("Cardboard_PBR", Color.white, 0f, 0.18f, null, cardTex, cardNorm, Vector2.one, 1.0f);
            Material acMetal = GetMat("ACUnit_PBR", new Color(0.92f, 0.93f, 0.90f), 0.3f, 0.48f, null, acTex, acNorm, Vector2.one, 1.1f);
            Material acDark = GetMat("ACUnitDark", new Color(0.11f, 0.12f, 0.14f), 0.35f, 0.4f);
            Material acBladeMat = GetMat("ACFanBlade", new Color(0.55f, 0.58f, 0.62f), 0.45f, 0.5f);
            Material copperPipeMat = GetMat("ACInsulatedPipe", new Color(0.78f, 0.76f, 0.72f), 0.15f, 0.35f);
            Material darkMetal = GetMat("DarkSteel", new Color(0.16f, 0.17f, 0.20f), 0.75f, 0.52f);
            Material pipeMat = GetMat("MetalPipe", new Color(0.45f, 0.44f, 0.46f), 0.72f, 0.58f);
            Material trashBagBlack = GetMat("TrashBagBlack", new Color(0.10f, 0.12f, 0.16f), 0.08f, 0.78f);
            Material trashBagBlue = GetMat("TrashBagBlue", new Color(0.12f, 0.28f, 0.48f), 0.08f, 0.75f);
            Material dumpsterMat = GetMat("DumpsterGreen", new Color(0.14f, 0.38f, 0.24f), 0.35f, 0.42f);
            Material crateYellow = GetMat("PlasticCrateYellow", new Color(0.95f, 0.76f, 0.12f), 0.05f, 0.55f);
            Material crateBlue = GetMat("PlasticCrateBlue", new Color(0.16f, 0.48f, 0.88f), 0.05f, 0.55f);
            Material bottleGreen = GetMat("SojuBottleGreen", new Color(0.12f, 0.62f, 0.26f), 0.1f, 0.92f);
            Material yellowLineMat = GetMat("RoadYellowLine", new Color(0.92f, 0.72f, 0.16f), 0f, 0.3f);
            Material manholeMat = GetMat("ManholeIron", new Color(0.22f, 0.22f, 0.24f), 0.7f, 0.4f, null, concTex, concNorm, Vector2.one, 1.4f);
            Material poleConcrete = GetMat("UtilityPole", new Color(0.58f, 0.57f, 0.55f), 0.05f, 0.25f, null, concTex, concNorm, new Vector2(1f, 4f), 0.8f);
            Material cableMat = GetMat("PowerCable", new Color(0.06f, 0.06f, 0.08f), 0.2f, 0.4f);
            Material warmWinMat = GetMat("WindowWarmGlow", new Color(1f, 0.82f, 0.46f), 0f, 0.85f, new Color(1.5f, 1.05f, 0.42f));
            Material coolWinMat = GetMat("WindowCoolGlow", new Color(0.55f, 0.80f, 0.95f), 0f, 0.85f, new Color(0.45f, 0.82f, 1.2f));
            Material darkWinMat = GetMat("WindowDark", new Color(0.10f, 0.12f, 0.18f), 0.2f, 0.92f);
            Material bulbGlowMat = GetMat("LampBulbGlow", new Color(1f, 0.90f, 0.65f), 0f, 0.9f, new Color(3.2f, 2.4f, 1.2f));

            // 1. Walkable Asphalt Floor Sections (Static for NavMesh, seamless edge-to-edge at y = -0.5, height = 1.0 -> top y = 0.0)
            CreateBox(root, "Floor_Zone1", new Vector3(0f, -0.5f, 10.5f), new Vector3(11f, 1f, 29f), asphaltZ1, true, true);
            CreateBox(root, "Floor_Zone2", new Vector3(7.75f, -0.5f, 32.5f), new Vector3(26.5f, 1f, 15f), asphaltZ2, true, true);
            CreateBox(root, "Floor_Zone3", new Vector3(36f, -0.5f, 34f), new Vector3(30f, 1f, 18f), asphaltZ3, true, true);
            CreateBox(root, "Floor_Zone4_Alley", new Vector3(43f, -0.5f, 9.5f), new Vector3(16f, 1f, 31f), asphaltZ4, true, true);
            CreateBox(root, "Floor_Zone4_Outpost", new Vector3(56f, -0.5f, 3f), new Vector3(10f, 1f, 14f), asphaltOutpost, true, true);
            CreateBox(root, "Floor_Zone5_BossArena", new Vector3(75f, -0.5f, 3f), new Vector3(28f, 1f, 28f), asphaltBoss, true, true);

            // Side Curbs, Road Markings & Manhole Covers across all 5 Zones
            CreateBox(root, "Curb_Z1_L", new Vector3(-4.9f, 0.09f, 10.5f), new Vector3(0.75f, 0.18f, 28.5f), curbMat, true, false);
            CreateBox(root, "Curb_Z1_R", new Vector3(4.9f, 0.09f, 10.5f), new Vector3(0.75f, 0.18f, 28.5f), curbMat, true, false);
            CreateBox(root, "YellowEdge_Z1_L", new Vector3(-4.2f, 0.01f, 10.5f), new Vector3(0.12f, 0.02f, 26f), yellowLineMat, true, false);
            CreateBox(root, "YellowEdge_Z1_R", new Vector3(4.2f, 0.01f, 10.5f), new Vector3(0.12f, 0.02f, 26f), yellowLineMat, true, false);

            CreateBox(root, "YellowEdge_Z3_N", new Vector3(36f, 0.01f, 41.8f), new Vector3(26f, 0.02f, 0.12f), yellowLineMat, true, false);
            CreateBox(root, "Curb_Z4_L", new Vector3(35.4f, 0.09f, 9.5f), new Vector3(0.70f, 0.18f, 30f), curbMat, true, false);
            CreateBox(root, "Curb_Z4_R_N", new Vector3(50.6f, 0.09f, 17.5f), new Vector3(0.70f, 0.18f, 14.5f), curbMat, true, false);
            CreateBox(root, "YellowEdge_Z4_L", new Vector3(36.2f, 0.01f, 9.5f), new Vector3(0.12f, 0.02f, 28f), yellowLineMat, true, false);
            CreateBox(root, "YellowEdge_Z4_R_N", new Vector3(49.8f, 0.01f, 17.5f), new Vector3(0.12f, 0.02f, 14f), yellowLineMat, true, false);

            CreateManhole(root, "Manhole_Z1_1", new Vector3(0.6f, 0.015f, 6.2f), manholeMat);
            CreateManhole(root, "Manhole_Z1_2", new Vector3(-0.8f, 0.015f, 17.5f), manholeMat);
            CreateManhole(root, "Manhole_Z2", new Vector3(11.5f, 0.015f, 31.5f), manholeMat);
            CreateManhole(root, "Manhole_Z3_W", new Vector3(28.5f, 0.015f, 33.5f), manholeMat, 1.4f);
            CreateManhole(root, "Manhole_Z3_E", new Vector3(44.5f, 0.015f, 34.0f), manholeMat, 1.4f);
            CreateManhole(root, "Manhole_Z4", new Vector3(43.0f, 0.015f, 12.0f), manholeMat, 1.5f);
            CreateManhole(root, "Manhole_Outpost", new Vector3(56.0f, 0.015f, 1.8f), manholeMat, 1.25f);
            CreateManhole(root, "Manhole_Boss", new Vector3(75.0f, 0.015f, 3.0f), manholeMat, 2.4f);

            // 2. Alley Boundary Walls + Base Dado + Roofline Parapets (sealed perimeter, open corridors)
            // Zone 1 & 2
            BuildDetailedWall(root, "Wall_StartBack", new Vector3(0f, 4.5f, -4.5f), new Vector3(12.2f, 9f, 1.0f), concMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_West", new Vector3(-6.1f, 4.8f, 18f), new Vector3(1.2f, 9.6f, 45.6f), brickLong, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Zone1_East", new Vector3(6.1f, 4.6f, 10.5f), new Vector3(1.2f, 9.2f, 30.2f), concLong, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Zone2_North", new Vector3(7.75f, 4.8f, 40.6f), new Vector3(27.6f, 9.6f, 1.2f), brickMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Zone2_South", new Vector3(13.25f, 4.5f, 24.4f), new Vector3(15.5f, 9f, 1.2f), concMed, dadoMat, parapetMat);
            CreateBox(root, "Zone2_3_ArchBeam", new Vector3(21f, 8.2f, 32.5f), new Vector3(1.4f, 2.4f, 15.6f), parapetMat, true, false);

            // Zone 3
            BuildDetailedWall(root, "Wall_Z3_WestStepN", new Vector3(20.6f, 5.2f, 42.0f), new Vector3(1.2f, 10.4f, 4.0f), brickMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Z3_North", new Vector3(36f, 5.2f, 43.6f), new Vector3(31.6f, 10.4f, 1.2f), brickLong, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Z3_East", new Vector3(51.6f, 5.2f, 34f), new Vector3(1.2f, 10.4f, 20.4f), concMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Z3_SouthWest", new Vector3(28f, 5.0f, 24.4f), new Vector3(14.4f, 10f, 1.2f), concMed, dadoMat, parapetMat);
            CreateBox(root, "Zone3_4_ArchBeam", new Vector3(43f, 8.4f, 25f), new Vector3(16.4f, 2.2f, 1.4f), parapetMat, true, false);

            // Zone 4 & Outpost
            BuildDetailedWall(root, "Wall_Z4_West", new Vector3(34.4f, 5.2f, 9.5f), new Vector3(1.2f, 10.4f, 32.2f), brickLong, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Z4_South", new Vector3(43f, 5.2f, -6.6f), new Vector3(18.4f, 10.4f, 1.2f), brickMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Z4_EastNorth", new Vector3(51.6f, 5.2f, 17.5f), new Vector3(1.2f, 10.4f, 15.6f), concMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Z4_EastSouth", new Vector3(51.6f, 5.2f, -5.3f), new Vector3(1.2f, 10.4f, 3.0f), concMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Outpost_North", new Vector3(56f, 5.0f, 10.6f), new Vector3(11.2f, 10f, 1.2f), brickMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Outpost_South", new Vector3(56f, 5.0f, -4.6f), new Vector3(11.2f, 10f, 1.2f), concMed, dadoMat, parapetMat);

            // Zone 5 Boss Arena
            BuildDetailedWall(root, "Wall_Boss_North", new Vector3(75f, 5.5f, 17.6f), new Vector3(29.6f, 11f, 1.2f), brickLong, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Boss_South", new Vector3(75f, 5.5f, -11.6f), new Vector3(29.6f, 11f, 1.2f), brickLong, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Boss_East", new Vector3(89.6f, 5.8f, 3f), new Vector3(1.2f, 11.6f, 30.4f), concLong, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Boss_GateN", new Vector3(60.8f, 5.5f, 14.0f), new Vector3(1.2f, 11f, 8.0f), brickMed, dadoMat, parapetMat);
            BuildDetailedWall(root, "Wall_Boss_GateS", new Vector3(60.8f, 5.5f, -8.0f), new Vector3(1.2f, 11f, 8.0f), brickMed, dadoMat, parapetMat);
            CreateBox(root, "BossArena_ArchBeam", new Vector3(61f, 8.6f, 3f), new Vector3(1.4f, 2.4f, 14.8f), parapetMat, true, false);

            // 2.5 Parkour Platforms & Catwalks (2-Step Jump & Wall-Run Playground!)
            CreateParkourPlatform(root, "Z3_Platform_1", new Vector3(26.5f, 1.65f, 41.9f), new Vector3(3.2f, 0.30f, 2.0f), parkourDeckMat, darkMetal);
            CreateParkourPlatform(root, "Z3_Platform_2", new Vector3(33.5f, 3.15f, 41.9f), new Vector3(3.8f, 0.30f, 2.0f), parkourDeckMat, darkMetal);
            CreateParkourPlatform(root, "Z3_Platform_3", new Vector3(41.5f, 3.85f, 41.9f), new Vector3(4.2f, 0.30f, 2.0f), parkourDeckMat, darkMetal);

            // Zone 3 Center Pocha Canopy Platform with 4 slim corner pillars
            CreateParkourPlatform(root, "Z3_CenterPochaPlatform", new Vector3(35.5f, 1.95f, 33.8f), new Vector3(3.8f, 0.30f, 2.8f), pochaCanopyMat, darkMetal);
            for (int px = -1; px <= 1; px += 2)
            {
                for (int pz = -1; pz <= 1; pz += 2)
                {
                    CreateBox(root, $"Z3_PochaPillar_{px}_{pz}",
                        new Vector3(35.5f + px * 1.65f, 0.90f, 33.8f + pz * 1.15f),
                        new Vector3(0.16f, 1.80f, 0.16f), darkMetal, true, true);
                }
            }
            CreatePointLight(root, "Z3_PochaWarmLight", new Vector3(35.5f, 1.55f, 33.8f), new Color(1f, 0.78f, 0.42f), 14f, 14f);

            // Zone 4 Alternating Wall-Run + Double-Jump Platforms
            CreateParkourPlatform(root, "Z4_Platform_W1", new Vector3(36.1f, 2.15f, 19.2f), new Vector3(2.2f, 0.30f, 3.6f), parkourDeckMat, darkMetal);
            CreateParkourPlatform(root, "Z4_Platform_E1", new Vector3(49.9f, 3.25f, 13.8f), new Vector3(2.2f, 0.30f, 3.6f), parkourDeckMat, darkMetal);

            // Zone 5 Tactical High-Ground Deck
            CreateParkourPlatform(root, "Z5_CornerDeck_NW", new Vector3(64.0f, 1.95f, 14.5f), new Vector3(3.2f, 0.30f, 3.2f), parkourDeckMat, darkMetal);

            // 3. Recessed Apartment Windows on Upper Walls (gives rich architectural scale!)
            CreateBuildingWindow(root, "Win_W1", new Vector3(-5.45f, 5.8f, 3.5f), Quaternion.Euler(0f, 90f, 0f), darkMetal, warmWinMat);
            CreateBuildingWindow(root, "Win_W2", new Vector3(-5.45f, 6.2f, 14.5f), Quaternion.Euler(0f, 90f, 0f), darkMetal, darkWinMat);
            CreateBuildingWindow(root, "Win_W3", new Vector3(-5.45f, 5.8f, 27.5f), Quaternion.Euler(0f, 90f, 0f), darkMetal, coolWinMat);
            CreateBuildingWindow(root, "Win_E1", new Vector3(5.45f, 6.0f, 6.0f), Quaternion.Euler(0f, -90f, 0f), darkMetal, coolWinMat);
            CreateBuildingWindow(root, "Win_E2", new Vector3(5.45f, 6.0f, 19.5f), Quaternion.Euler(0f, -90f, 0f), darkMetal, warmWinMat);
            CreateBuildingWindow(root, "Win_Z2N", new Vector3(13.5f, 6.4f, 39.95f), Quaternion.Euler(0f, 180f, 0f), darkMetal, warmWinMat);
            // Zone 3 Windows
            CreateBuildingWindow(root, "Win_Z3N1", new Vector3(28.5f, 6.8f, 42.95f), Quaternion.Euler(0f, 180f, 0f), darkMetal, warmWinMat);
            CreateBuildingWindow(root, "Win_Z3N2", new Vector3(44.5f, 6.8f, 42.95f), Quaternion.Euler(0f, 180f, 0f), darkMetal, coolWinMat);
            CreateBuildingWindow(root, "Win_Z3E", new Vector3(50.95f, 6.6f, 34.0f), Quaternion.Euler(0f, -90f, 0f), darkMetal, warmWinMat);
            // Zone 4 Windows
            CreateBuildingWindow(root, "Win_Z4W1", new Vector3(35.05f, 6.5f, 20.5f), Quaternion.Euler(0f, 90f, 0f), darkMetal, coolWinMat);
            CreateBuildingWindow(root, "Win_Z4W2", new Vector3(35.05f, 6.5f, 5.5f), Quaternion.Euler(0f, 90f, 0f), darkMetal, warmWinMat);
            CreateBuildingWindow(root, "Win_Z4S", new Vector3(38.5f, 7.4f, -5.95f), Quaternion.identity, darkMetal, darkWinMat);
            // Zone 5 Windows
            CreateBuildingWindow(root, "Win_BossN1", new Vector3(69.5f, 7.2f, 16.95f), Quaternion.Euler(0f, 180f, 0f), darkMetal, warmWinMat);
            CreateBuildingWindow(root, "Win_BossN2", new Vector3(81.5f, 7.2f, 16.95f), Quaternion.Euler(0f, 180f, 0f), darkMetal, darkWinMat);
            CreateBuildingWindow(root, "Win_BossS1", new Vector3(74.0f, 7.2f, -10.95f), Quaternion.identity, darkMetal, coolWinMat);
            CreateBuildingWindow(root, "Win_BossE", new Vector3(88.95f, 7.8f, 10.5f), Quaternion.Euler(0f, -90f, 0f), darkMetal, warmWinMat);

            // 4. Detailed AC Outdoor Units (실외기 with L-brackets, grilles, spinning curved propeller, copper pipes!)
            CreateDetailedACUnit(root, "ACUnit_1", new Vector3(-5.15f, 1.9f, 5.2f), Quaternion.Euler(0f, 90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_2", new Vector3(-5.15f, 3.35f, 5.2f), Quaternion.Euler(0f, 90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_3", new Vector3(5.15f, 2.2f, 11.8f), Quaternion.Euler(0f, -90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_4", new Vector3(-5.15f, 2.0f, 18.2f), Quaternion.Euler(0f, 90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_5", new Vector3(11.8f, 2.4f, 39.65f), Quaternion.Euler(0f, 180f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            // Zone 3 AC Units
            CreateDetailedACUnit(root, "ACUnit_Z3_1", new Vector3(23.5f, 2.6f, 42.65f), Quaternion.Euler(0f, 180f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_Z3_2", new Vector3(50.65f, 2.8f, 38.5f), Quaternion.Euler(0f, -90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_Z3_3", new Vector3(50.65f, 4.3f, 30.0f), Quaternion.Euler(0f, -90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            // Zone 4 AC Units
            CreateDetailedACUnit(root, "ACUnit_Z4_1", new Vector3(35.35f, 2.4f, 11.5f), Quaternion.Euler(0f, 90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_Z4_2", new Vector3(50.65f, 2.6f, 21.5f), Quaternion.Euler(0f, -90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_Z4_3", new Vector3(39.0f, 2.8f, -5.65f), Quaternion.identity, acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            // Zone 5 AC Units
            CreateDetailedACUnit(root, "ACUnit_Z5_1", new Vector3(75.0f, 3.2f, 16.65f), Quaternion.Euler(0f, 180f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_Z5_2", new Vector3(88.65f, 3.0f, -4.5f), Quaternion.Euler(0f, -90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);
            CreateDetailedACUnit(root, "ACUnit_Z5_3", new Vector3(88.65f, 4.5f, 10.5f), Quaternion.Euler(0f, -90f, 0f), acMetal, acDark, acBladeMat, darkMetal, copperPipeMat);

            // 5. Authentic Glowing Korean Neon Signboards (BMP symbols only — no color emojis!)
            CreateKoreanNeonSign(root, "Neon_Nyangrak24", "냥락 24시",
                new Vector3(-5.25f, 4.9f, 9.2f), Quaternion.Euler(0f, -90f, 0f), new Vector2(3.3f, 1.35f),
                new Color(0.16f, 0.03f, 0.14f), new Color(1f, 0.25f, 0.72f), new Color(1f, 0.85f, 0.95f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_TunaPocha", "참치 포차",
                new Vector3(5.25f, 4.6f, 16.8f), Quaternion.Euler(0f, 90f, 0f), new Vector2(3.1f, 1.25f),
                new Color(0.03f, 0.12f, 0.18f), new Color(0.15f, 0.92f, 1f), new Color(0.85f, 0.98f, 1f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_Z2_Arrow", "3구간 난투 광장 →",
                new Vector3(13.5f, 4.2f, 39.75f), Quaternion.Euler(0f, 0f, 0f), new Vector2(4.2f, 1.2f),
                new Color(0.18f, 0.08f, 0.02f), new Color(1f, 0.58f, 0.12f), new Color(1f, 0.92f, 0.55f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_Z2_Gate", "포장마차 광장 ★",
                new Vector3(20.15f, 6.2f, 32.5f), Quaternion.Euler(0f, 90f, 0f), new Vector2(4.6f, 1.4f),
                new Color(0.16f, 0.04f, 0.12f), new Color(1f, 0.35f, 0.65f), new Color(1f, 0.92f, 0.78f), darkMetal);

            // Zone 3 Neon Signs
            CreateKoreanNeonSign(root, "Neon_Z3_Pocha", "포장마차 난투 ⚡",
                new Vector3(36.0f, 5.8f, 42.75f), Quaternion.identity, new Vector2(4.8f, 1.45f),
                new Color(0.18f, 0.06f, 0.02f), new Color(1f, 0.45f, 0.12f), new Color(1f, 0.94f, 0.68f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_Z3_Parkour", "실외기 파쿠르 ↑",
                new Vector3(26.5f, 4.8f, 42.75f), Quaternion.identity, new Vector2(3.9f, 1.2f),
                new Color(0.03f, 0.14f, 0.18f), new Color(0.20f, 0.92f, 1f), new Color(0.88f, 0.98f, 1f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_Z3_ToZ4", "4구간 야시장 ↓",
                new Vector3(43.0f, 6.4f, 25.85f), Quaternion.Euler(0f, 180f, 0f), new Vector2(4.4f, 1.35f),
                new Color(0.14f, 0.03f, 0.18f), new Color(0.88f, 0.25f, 1f), new Color(0.98f, 0.88f, 1f), darkMetal);

            // Zone 4 Neon Signs
            CreateKoreanNeonSign(root, "Neon_Z4_ChuruClub", "심야 츄르 클럽",
                new Vector3(35.25f, 4.9f, 15.8f), Quaternion.Euler(0f, -90f, 0f), new Vector2(4.1f, 1.35f),
                new Color(0.18f, 0.02f, 0.12f), new Color(1f, 0.22f, 0.68f), new Color(1f, 0.86f, 0.96f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_Z4_Market24", "네온 야시장 24시",
                new Vector3(50.75f, 5.2f, 17.5f), Quaternion.Euler(0f, 90f, 0f), new Vector2(4.3f, 1.35f),
                new Color(0.03f, 0.12f, 0.18f), new Color(0.18f, 0.88f, 1f), new Color(0.88f, 0.98f, 1f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_Z4_KamiZone", "행동대장 까미 구역",
                new Vector3(43.0f, 5.4f, -5.75f), Quaternion.Euler(0f, 180f, 0f), new Vector2(5.2f, 1.5f),
                new Color(0.20f, 0.03f, 0.05f), new Color(1f, 0.20f, 0.22f), new Color(1f, 0.85f, 0.72f), darkMetal);

            // Outpost & Zone 5 Neon Signs
            CreateKoreanNeonSign(root, "Neon_Outpost_ToBoss", "최종 보스 뚱호 →",
                new Vector3(58.5f, 4.5f, 9.75f), Quaternion.identity, new Vector2(4.0f, 1.2f),
                new Color(0.18f, 0.06f, 0.02f), new Color(1f, 0.52f, 0.14f), new Color(1f, 0.92f, 0.62f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_BossGate", "뚱호 구역 ☠",
                new Vector3(60.15f, 6.2f, 3.0f), Quaternion.Euler(0f, 90f, 0f), new Vector2(4.8f, 1.45f),
                new Color(0.20f, 0.02f, 0.03f), new Color(1f, 0.15f, 0.15f), new Color(1f, 0.82f, 0.75f), darkMetal);

            CreateKoreanNeonSign(root, "Neon_BossThrone", "골목대장 뚱호",
                new Vector3(88.75f, 6.2f, 3.0f), Quaternion.Euler(0f, 90f, 0f), new Vector2(6.8f, 1.95f),
                new Color(0.20f, 0.02f, 0.10f), new Color(1f, 0.18f, 0.42f), new Color(1f, 0.88f, 0.35f), darkMetal);

            // 6. Pipes + Utility Poles (전봇대) + Overhead Sagging Power Wires across all 5 Zones!
            CreateWallPipeRun(root, "Pipe_West", new Vector3(-5.3f, 5.9f, 14f), 34f, true, pipeMat, darkMetal);
            CreateWallPipeRun(root, "Pipe_East", new Vector3(5.3f, 5.2f, 10f), 24f, true, pipeMat, darkMetal);
            CreateWallPipeRun(root, "Pipe_Z3_North", new Vector3(36f, 6.4f, 42.8f), 26f, false, pipeMat, darkMetal);
            CreateWallPipeRun(root, "Pipe_Z4_West", new Vector3(35.2f, 5.8f, 10f), 26f, true, pipeMat, darkMetal);
            CreateWallPipeRun(root, "Pipe_Z5_South", new Vector3(75f, 6.6f, -10.8f), 24f, false, pipeMat, darkMetal);

            CreateUtilityPole(root, "UtilityPole_1", new Vector3(-4.65f, 0f, 1.8f), poleConcrete, darkMetal);
            CreateUtilityPole(root, "UtilityPole_2", new Vector3(4.65f, 0f, 22.0f), poleConcrete, darkMetal);
            CreateUtilityPole(root, "UtilityPole_3", new Vector3(-4.5f, 0f, 38.5f), poleConcrete, darkMetal);
            CreateUtilityPole(root, "UtilityPole_4", new Vector3(22.2f, 0f, 26.2f), poleConcrete, darkMetal);
            CreateUtilityPole(root, "UtilityPole_5", new Vector3(49.6f, 0f, 41.2f), poleConcrete, darkMetal);
            CreateUtilityPole(root, "UtilityPole_6", new Vector3(36.2f, 0f, -4.6f), poleConcrete, darkMetal);
            CreateUtilityPole(root, "UtilityPole_7", new Vector3(62.2f, 0f, -9.6f), poleConcrete, darkMetal);
            CreateUtilityPole(root, "UtilityPole_8", new Vector3(87.6f, 0f, 15.6f), poleConcrete, darkMetal);

            CreateOverheadCableSpan(root, "CableSpan_1", new Vector3(-4.65f, 7.6f, 1.8f), new Vector3(4.65f, 7.6f, 22.0f), cableMat);
            CreateOverheadCableSpan(root, "CableSpan_2", new Vector3(-4.9f, 7.2f, 7.5f), new Vector3(4.9f, 7.0f, 12.5f), cableMat);
            CreateOverheadCableSpan(root, "CableSpan_3", new Vector3(-4.5f, 7.6f, 38.5f), new Vector3(22.2f, 7.6f, 26.2f), cableMat);
            CreateOverheadCableSpan(root, "CableSpan_4", new Vector3(22.2f, 7.6f, 26.2f), new Vector3(49.6f, 7.6f, 41.2f), cableMat);
            CreateOverheadCableSpan(root, "CableSpan_5", new Vector3(49.6f, 7.6f, 41.2f), new Vector3(36.2f, 7.6f, -4.6f), cableMat);
            CreateOverheadCableSpan(root, "CableSpan_6", new Vector3(62.2f, 7.6f, -9.6f), new Vector3(87.6f, 7.6f, 15.6f), cableMat);

            // 7. Rich Korean Back-Alley Ground Props (tucked along walls, never blocking spawns or corridors!)
            CreateBoxStack(root, "Boxes_Z1_A", new Vector3(-4.15f, 0f, 3.2f), cardboard);
            CreateBoxStack(root, "Boxes_Z1_B", new Vector3(4.05f, 0f, 16.5f), cardboard);
            CreateBoxStack(root, "Boxes_Z2_A", new Vector3(-3.8f, 0f, 37.2f), cardboard);
            CreateBoxStack(root, "Boxes_Z3_SE", new Vector3(49.4f, 0f, 26.2f), cardboard);
            CreateBoxStack(root, "Boxes_Z4_SW", new Vector3(36.4f, 0f, -4.4f), cardboard);
            CreateBoxStack(root, "Boxes_Outpost_SW", new Vector3(52.3f, 0f, -2.8f), cardboard);
            CreateBoxStack(root, "Boxes_Boss_NE", new Vector3(87.2f, 0f, 14.8f), cardboard);
            CreateBoxStack(root, "Boxes_Boss_SE", new Vector3(87.2f, 0f, -9.2f), cardboard);

            // Plastic Bottle Crates (노랑/파랑 맥주·소주 궤짝!)
            CreateBottleCrateStack(root, "Crates_Z1", new Vector3(4.05f, 0f, 3.5f), crateYellow, crateBlue, bottleGreen);
            CreateBottleCrateStack(root, "Crates_Z2", new Vector3(9.6f, 0f, 38.5f), crateBlue, crateYellow, bottleGreen);
            CreateBottleCrateStack(root, "Crates_Z3", new Vector3(24.0f, 0f, 26.0f), crateYellow, crateBlue, bottleGreen);
            CreateBottleCrateStack(root, "Crates_Z4", new Vector3(49.5f, 0f, 21.8f), crateBlue, crateYellow, bottleGreen);
            CreateBottleCrateStack(root, "Crates_Outpost", new Vector3(59.4f, 0f, -2.9f), crateYellow, crateYellow, bottleGreen);
            CreateBottleCrateStack(root, "Crates_Boss", new Vector3(62.8f, 0f, -9.6f), crateYellow, crateBlue, bottleGreen);

            // Sculpted Tied-Top Trash Bags
            CreateTrashBagCluster(root, "Trash_Z1_A", new Vector3(3.95f, 0f, 7.4f), trashBagBlack, trashBagBlue);
            CreateTrashBagCluster(root, "Trash_Z1_B", new Vector3(-4.0f, 0f, 14.8f), trashBagBlue, trashBagBlack);
            CreateTrashBagCluster(root, "Trash_Z2_A", new Vector3(14.5f, 0f, 26.2f), trashBagBlack, trashBagBlue);
            CreateTrashBagCluster(root, "Trash_Z3", new Vector3(33.2f, 0f, 26.0f), trashBagBlack, trashBagBlue);
            CreateTrashBagCluster(root, "Trash_Z4", new Vector3(36.2f, 0f, 7.8f), trashBagBlue, trashBagBlack);
            CreateTrashBagCluster(root, "Trash_Boss", new Vector3(72.0f, 0f, -9.8f), trashBagBlack, trashBagBlue);

            // Detailed Metal Dumpsters with Lids & Wheels
            CreateDetailedDumpster(root, "Dumpster_Z1", new Vector3(-4.05f, 0f, 21.4f), Quaternion.Euler(0f, 90f, 0f), dumpsterMat, darkMetal);
            CreateDetailedDumpster(root, "Dumpster_Z3", new Vector3(48.8f, 0f, 41.6f), Quaternion.identity, dumpsterMat, darkMetal);
            CreateDetailedDumpster(root, "Dumpster_Z4", new Vector3(48.8f, 0f, -4.8f), Quaternion.identity, dumpsterMat, darkMetal);
            CreateDetailedDumpster(root, "Dumpster_Boss", new Vector3(79.5f, 0f, 15.6f), Quaternion.identity, dumpsterMat, darkMetal);

            // 8. Alley Street Lamps (Physical fixture + warm glow + real illumination across all 5 Zones)
            CreateStreetLamp(root, "Lamp_Start", new Vector3(-4.75f, 0f, 3.8f), Quaternion.Euler(0f, 90f, 0f), darkMetal, bulbGlowMat, new Color(1f, 0.78f, 0.48f), 18f, 24f);
            CreateStreetLamp(root, "Lamp_Mid", new Vector3(4.75f, 0f, 15.5f), Quaternion.Euler(0f, -90f, 0f), darkMetal, bulbGlowMat, new Color(1f, 0.74f, 0.44f), 20f, 24f);
            CreateStreetLamp(root, "Lamp_Shop1", new Vector3(-4.5f, 0f, 32.5f), Quaternion.Euler(0f, 90f, 0f), darkMetal, bulbGlowMat, new Color(1f, 0.84f, 0.56f), 24f, 26f);
            CreateStreetLamp(root, "Lamp_Z3_West", new Vector3(28.0f, 0f, 25.6f), Quaternion.identity, darkMetal, bulbGlowMat, new Color(1f, 0.76f, 0.44f), 26f, 28f);
            CreateStreetLamp(root, "Lamp_Z3_East", new Vector3(49.8f, 0f, 34.0f), Quaternion.Euler(0f, -90f, 0f), darkMetal, bulbGlowMat, new Color(1f, 0.72f, 0.48f), 26f, 28f);
            CreateStreetLamp(root, "Lamp_Z4_North", new Vector3(36.0f, 0f, 14.5f), Quaternion.Euler(0f, 90f, 0f), darkMetal, bulbGlowMat, new Color(0.95f, 0.65f, 0.95f), 24f, 26f);
            CreateStreetLamp(root, "Lamp_Z4_Kami", new Vector3(49.8f, 0f, -3.5f), Quaternion.Euler(0f, -90f, 0f), darkMetal, bulbGlowMat, new Color(1f, 0.58f, 0.42f), 26f, 28f);
            CreateStreetLamp(root, "Lamp_Outpost", new Vector3(56.0f, 0f, -3.6f), Quaternion.identity, darkMetal, bulbGlowMat, new Color(1f, 0.86f, 0.58f), 24f, 24f);
            CreateStreetLamp(root, "Lamp_Boss_N", new Vector3(75.0f, 0f, 16.2f), Quaternion.Euler(0f, 180f, 0f), darkMetal, bulbGlowMat, new Color(1f, 0.68f, 0.42f), 32f, 34f);
            CreateStreetLamp(root, "Lamp_Boss_S", new Vector3(75.0f, 0f, -10.2f), Quaternion.identity, darkMetal, bulbGlowMat, new Color(1f, 0.62f, 0.42f), 30f, 32f);
            CreatePointLight(root, "Z3_ArenaFill", new Vector3(36f, 6.2f, 34f), new Color(1f, 0.68f, 0.42f), 20f, 28f);
            CreatePointLight(root, "Z4_AlleyFill", new Vector3(43f, 6.0f, 5.5f), new Color(0.95f, 0.45f, 0.72f), 20f, 28f);
            CreatePointLight(root, "BossArena_DramaticFill", new Vector3(77f, 7.0f, 3.0f), new Color(1f, 0.55f, 0.35f), 28f, 34f);
        }

        private static void CreateParkourPlatform(Transform parent, string name, Vector3 pos, Vector3 size, Material deckMat, Material steelMat)
        {
            CreateBox(parent, name, pos, size, deckMat, true, true);
            // Parent trim & underside brackets to env root so deck scale never distorts them (non-collider so jump/wall-run never snags)
            CreateBox(parent, name + "_RimTrim", pos - new Vector3(0f, size.y * 0.5f + 0.04f, 0f),
                new Vector3(size.x + 0.08f, 0.08f, size.z + 0.08f), steelMat, true, false);
            float bracketOffsetX = Mathf.Max(0.45f, size.x * 0.32f);
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject strut = CreateBox(parent, $"{name}_SupportBracket_{side}",
                    pos + new Vector3(side * bracketOffsetX, -size.y * 0.5f - 0.24f, 0f),
                    new Vector3(0.14f, 0.48f, size.z * 0.72f), steelMat, true, false);
                strut.transform.rotation = Quaternion.Euler(0f, 0f, side * 14f);
            }
        }

        private static void PlaceBonusBottleCap(Transform parent, GameObject capTemplate, string name, Vector3 pos, int capValue)
        {
            if (capTemplate == null) return;
            GameObject capObj = Object.Instantiate(capTemplate, parent);
            capObj.name = name;
            capObj.transform.position = pos;
            capObj.transform.rotation = Quaternion.identity;
            capObj.SetActive(true);
            BottleCapPickup pickup = capObj.GetComponent<BottleCapPickup>();
            if (pickup != null)
            {
                pickup.capAmount = capValue;
            }
        }

        private static void BuildDetailedWall(Transform parent, string name, Vector3 pos, Vector3 scale, Material mainMat, Material dadoMat, Material parapetMat)
        {
            CreateBox(parent, name, pos, scale, mainMat, true, true);
            // Concrete lower dado trim (parented to env root so wall scale never multiplies it!)
            CreateBox(parent, name + "_Dado", new Vector3(pos.x, 0.55f, pos.z), new Vector3(scale.x + 0.08f, 1.1f, scale.z + 0.08f), dadoMat, true, false);
            // Roofline parapet cap
            CreateBox(parent, name + "_Parapet", new Vector3(pos.x, pos.y + scale.y * 0.5f + 0.18f, pos.z), new Vector3(scale.x + 0.24f, 0.38f, scale.z + 0.24f), parapetMat, true, false);
        }

        private static void CreateManhole(Transform parent, string name, Vector3 pos, Material mat, float diameter = 1.15f)
        {
            GameObject mh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mh.name = name;
            mh.transform.SetParent(parent, false);
            mh.transform.position = pos;
            mh.transform.localScale = new Vector3(diameter, 0.02f, diameter);
            mh.GetComponent<Renderer>().sharedMaterial = mat;
            Object.DestroyImmediate(mh.GetComponent<Collider>());
            mh.isStatic = true;
        }

        private static void CreateBuildingWindow(Transform parent, string name, Vector3 pos, Quaternion rot, Material frameMat, Material glassMat)
        {
            GameObject win = new GameObject(name);
            win.transform.SetParent(parent, false);
            win.transform.position = pos;
            win.transform.rotation = rot;

            // Outer Frame
            CreateLocalBox(win.transform, "Frame", Vector3.zero, new Vector3(1.85f, 1.45f, 0.16f), frameMat, true);
            // Lit Glass Pane
            CreateLocalBox(win.transform, "Glass", new Vector3(0f, 0f, 0.06f), new Vector3(1.62f, 1.22f, 0.06f), glassMat, true);
            // Window Sill + Mullion + Security Bars
            CreateLocalBox(win.transform, "Sill", new Vector3(0f, -0.76f, 0.14f), new Vector3(2.05f, 0.12f, 0.32f), frameMat, true);
            CreateLocalBox(win.transform, "MullionV", new Vector3(0f, 0f, 0.10f), new Vector3(0.08f, 1.25f, 0.06f), frameMat, true);
            CreateLocalBox(win.transform, "MullionH", new Vector3(0f, 0.12f, 0.10f), new Vector3(1.65f, 0.07f, 0.06f), frameMat, true);
        }

        private static void CreateLocalBox(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool isStatic = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (isStatic) go.isStatic = true;
        }

        private static void CreateDetailedACUnit(
            Transform parent, string name, Vector3 pos, Quaternion rot,
            Material metal, Material dark, Material bladeMat, Material bracketMat, Material pipeMat)
        {
            GameObject unit = new GameObject(name);
            unit.transform.SetParent(parent, false);
            unit.transform.position = pos;
            unit.transform.rotation = rot;

            // Main housing + top lid lip
            CreateLocalBox(unit.transform, "Housing", Vector3.zero, new Vector3(1.26f, 0.86f, 0.56f), metal, true);
            CreateLocalBox(unit.transform, "TopCap", new Vector3(0f, 0.45f, 0f), new Vector3(1.30f, 0.06f, 0.60f), metal, true);

            // Steel L-Brackets mounted to wall
            CreateLocalBox(unit.transform, "BracketL_V", new Vector3(-0.46f, -0.58f, -0.25f), new Vector3(0.07f, 0.45f, 0.07f), bracketMat, true);
            CreateLocalBox(unit.transform, "BracketL_H", new Vector3(-0.46f, -0.46f, 0f), new Vector3(0.07f, 0.06f, 0.58f), bracketMat, true);
            CreateLocalBox(unit.transform, "BracketR_V", new Vector3(0.46f, -0.58f, -0.25f), new Vector3(0.07f, 0.45f, 0.07f), bracketMat, true);
            CreateLocalBox(unit.transform, "BracketR_H", new Vector3(0.46f, -0.46f, 0f), new Vector3(0.07f, 0.06f, 0.58f), bracketMat, true);

            // Recessed circular fan shroud
            GameObject cavity = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cavity.name = "FanCavity";
            cavity.transform.SetParent(unit.transform, false);
            cavity.transform.localPosition = new Vector3(-0.20f, 0f, 0.255f);
            cavity.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            cavity.transform.localScale = new Vector3(0.62f, 0.04f, 0.62f);
            cavity.GetComponent<Renderer>().sharedMaterial = dark;
            Object.DestroyImmediate(cavity.GetComponent<Collider>());
            cavity.isStatic = true;

            // Sculpted curved 3-blade propeller fan!
            GameObject fanHub = CreateMeshPart(
                NyangrakMeshFactory.GetAcFanBladeMesh(),
                unit.transform,
                "SpinningPropeller",
                new Vector3(-0.20f, 0f, 0.295f),
                Quaternion.identity,
                Vector3.one,
                bladeMat,
                false,
                false);
            SpinningFan sf = fanHub.AddComponent<SpinningFan>();
            sf.axis = Vector3.forward;
            sf.speed = 460f;

            // Wire guard bars across fan front
            for (int i = -2; i <= 2; i++)
            {
                CreateLocalBox(unit.transform, $"GuardBar_{i + 2}", new Vector3(-0.20f, i * 0.11f, 0.315f), new Vector3(0.58f, 0.018f, 0.015f), bracketMat, true);
            }
            // Side brand/service panel + insulated refrigerant pipe into wall
            CreateLocalBox(unit.transform, "ServicePanel", new Vector3(0.38f, 0.06f, 0.285f), new Vector3(0.32f, 0.58f, 0.02f), bracketMat, true);
            CreateLocalBox(unit.transform, "PipeOut", new Vector3(0.68f, -0.22f, -0.05f), new Vector3(0.14f, 0.09f, 0.45f), pipeMat, true);
            CreateLocalBox(unit.transform, "PipeDown", new Vector3(0.72f, -0.78f, -0.22f), new Vector3(0.08f, 1.15f, 0.08f), pipeMat, true);
        }

        private static void CreateKoreanNeonSign(
            Transform parent, string name, string koreanText,
            Vector3 pos, Quaternion rot, Vector2 size,
            Color bgColor, Color borderColor, Color textColor, Material frameMat)
        {
            GameObject sign = new GameObject(name);
            sign.transform.SetParent(parent, false);
            sign.transform.position = pos;
            sign.transform.rotation = rot;

            // Steel box casing + wall mount brackets
            CreateLocalBox(sign.transform, "Casing", new Vector3(0f, 0f, 0.10f), new Vector3(size.x + 0.16f, size.y + 0.16f, 0.22f), frameMat, true);
            CreateLocalBox(sign.transform, "MountL", new Vector3(-size.x * 0.35f, 0f, 0.28f), new Vector3(0.10f, 0.10f, 0.26f), frameMat, true);
            CreateLocalBox(sign.transform, "MountR", new Vector3(size.x * 0.35f, 0f, 0.28f), new Vector3(0.10f, 0.10f, 0.26f), frameMat, true);

            // Emissive Neon Face with Backdrop Texture
            Texture2D backdrop = NyangrakTextureFactory.GetNeonBackdropTexture(name, bgColor, borderColor);
            Material faceMat = GetMat($"NeonFace_{name}", Color.white, 0f, 0.85f, borderColor * 2.1f, backdrop);
            CreateLocalBox(sign.transform, "GlowFace", new Vector3(0f, 0f, -0.015f), new Vector3(size.x, size.y, 0.03f), faceMat, true);

            // World-Space Korean Text Canvas right on the front face!
            GameObject canvasObj = new GameObject("NeonKoreanTextCanvas", typeof(RectTransform));
            canvasObj.transform.SetParent(sign.transform, false);
            canvasObj.transform.localPosition = new Vector3(0f, 0f, -0.04f);
            canvasObj.transform.localRotation = Quaternion.identity;
            Canvas c = canvasObj.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            RectTransform crt = canvasObj.GetComponent<RectTransform>();
            crt.sizeDelta = new Vector2(size.x * 160f, size.y * 160f);
            crt.localScale = Vector3.one / 160f;

            GameObject txtObj = new GameObject("Text", typeof(RectTransform));
            txtObj.transform.SetParent(canvasObj.transform, false);
            StretchFull(txtObj.GetComponent<RectTransform>());
            Text t = txtObj.AddComponent<Text>();
            t.font = FontHelper.GetKoreanFont();
            t.text = koreanText;
            t.fontSize = 62;
            t.fontStyle = FontStyle.Bold;
            t.color = textColor;
            t.alignment = TextAnchor.MiddleCenter;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 24;
            t.resizeTextMaxSize = 72;

            Outline outline = txtObj.AddComponent<Outline>();
            outline.effectColor = borderColor;
            outline.effectDistance = new Vector2(3f, -3f);

            // Glowing point light projecting colored neon spill onto brick & wet asphalt!
            GameObject lightObj = new GameObject("NeonSpillLight");
            lightObj.transform.SetParent(sign.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 0f, -0.8f);
            Light l = lightObj.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = borderColor;
            l.intensity = 15f;
            l.range = 14f;
        }

        private static void CreateWallPipeRun(Transform parent, string name, Vector3 pos, float length, bool alongZ, Material pipeMat, Material clampMat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            GameObject pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pipe.name = "CylinderPipe";
            pipe.transform.SetParent(go.transform, false);
            pipe.transform.localRotation = alongZ ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.Euler(0f, 0f, 90f);
            pipe.transform.localScale = new Vector3(0.20f, length * 0.5f, 0.20f);
            pipe.GetComponent<Renderer>().sharedMaterial = pipeMat;
            Object.DestroyImmediate(pipe.GetComponent<Collider>());
            pipe.isStatic = true;

            int clamps = Mathf.Max(2, Mathf.FloorToInt(length / 5f));
            for (int i = 0; i <= clamps; i++)
            {
                float offset = -length * 0.45f + (length * 0.9f) * (i / (float)clamps);
                Vector3 cPos = alongZ ? new Vector3(0f, 0f, offset) : new Vector3(offset, 0f, 0f);
                CreateLocalBox(go.transform, $"Clamp_{i}", cPos, new Vector3(0.28f, 0.28f, 0.14f), clampMat, true);
            }
        }

        private static void CreateUtilityPole(Transform parent, string name, Vector3 basePos, Material concreteMat, Material steelMat)
        {
            GameObject pole = new GameObject(name);
            pole.transform.SetParent(parent, false);
            pole.transform.position = basePos;

            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaft.name = "PoleShaft";
            shaft.transform.SetParent(pole.transform, false);
            shaft.transform.localPosition = new Vector3(0f, 4.4f, 0f);
            shaft.transform.localScale = new Vector3(0.32f, 4.4f, 0.32f);
            shaft.GetComponent<Renderer>().sharedMaterial = concreteMat;
            shaft.isStatic = true;

            CreateLocalBox(pole.transform, "CrossArm1", new Vector3(0f, 7.6f, 0f), new Vector3(1.6f, 0.12f, 0.12f), steelMat, true);
            CreateLocalBox(pole.transform, "CrossArm2", new Vector3(0f, 6.9f, 0f), new Vector3(1.4f, 0.10f, 0.10f), steelMat, true);

            GameObject transformer = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            transformer.name = "TransformerDrum";
            transformer.transform.SetParent(pole.transform, false);
            transformer.transform.localPosition = new Vector3(0.36f, 6.1f, 0f);
            transformer.transform.localScale = new Vector3(0.45f, 0.48f, 0.45f);
            transformer.GetComponent<Renderer>().sharedMaterial = steelMat;
            Object.DestroyImmediate(transformer.GetComponent<Collider>());
            transformer.isStatic = true;
        }

        private static void CreateOverheadCableSpan(Transform parent, string name, Vector3 start, Vector3 end, Material cableMat)
        {
            Vector3 mid = (start + end) * 0.5f;
            Vector3 dir = end - start;
            float dist = dir.magnitude;
            Quaternion rot = Quaternion.FromToRotation(Vector3.right, dir.normalized);

            for (int i = 0; i < 2; i++)
            {
                Vector3 offset = Vector3.up * (i * 0.28f);
                CreateMeshPart(
                    NyangrakMeshFactory.GetCatenaryCableMesh(),
                    parent,
                    $"{name}_{i}",
                    mid + offset,
                    rot,
                    new Vector3(dist, Mathf.Max(2.2f, dist * 0.22f), 2.8f),
                    cableMat,
                    true,
                    false);
            }
        }

        private static void CreateBottleCrateStack(Transform parent, string name, Vector3 basePos, Material matA, Material matB, Material bottleMat)
        {
            GameObject group = new GameObject(name);
            group.transform.SetParent(parent, false);
            group.transform.position = basePos;

            CreateSingleCrate(group.transform, "Crate_Bottom", Vector3.zero, Quaternion.Euler(0f, 8f, 0f), matA, bottleMat);
            CreateSingleCrate(group.transform, "Crate_Top", new Vector3(0.04f, 0.44f, -0.02f), Quaternion.Euler(0f, -12f, 0f), matB, bottleMat);
        }

        private static void CreateSingleCrate(Transform parent, string name, Vector3 localPos, Quaternion localRot, Material crateMat, Material bottleMat)
        {
            GameObject crate = new GameObject(name);
            crate.transform.SetParent(parent, false);
            crate.transform.localPosition = localPos;
            crate.transform.localRotation = localRot;

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Body";
            box.transform.SetParent(crate.transform, false);
            box.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            box.transform.localScale = new Vector3(0.68f, 0.44f, 0.52f);
            box.GetComponent<Renderer>().sharedMaterial = crateMat;
            box.isStatic = true;

            // Rows of green soju/beer bottle necks peeking out the top!
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    b.name = $"Bottle_{x}_{z}";
                    b.transform.SetParent(crate.transform, false);
                    b.transform.localPosition = new Vector3(x * 0.16f, 0.48f, z * 0.13f);
                    b.transform.localScale = new Vector3(0.075f, 0.12f, 0.075f);
                    b.GetComponent<Renderer>().sharedMaterial = bottleMat;
                    Object.DestroyImmediate(b.GetComponent<Collider>());
                    b.isStatic = true;
                }
            }
        }

        private static void CreateTrashBagCluster(Transform parent, string name, Vector3 basePos, Material matA, Material matB)
        {
            GameObject group = new GameObject(name);
            group.transform.SetParent(parent, false);
            group.transform.position = basePos;

            Mesh bagMesh = NyangrakMeshFactory.GetTrashBagMesh();
            CreateMeshPart(bagMesh, group.transform, "Bag_0", Vector3.zero, Quaternion.Euler(0f, 25f, 0f), new Vector3(1.05f, 0.95f, 1.05f), matA, true, true);
            CreateMeshPart(bagMesh, group.transform, "Bag_1", new Vector3(0.58f, 0f, 0.28f), Quaternion.Euler(0f, 140f, 4f), new Vector3(0.88f, 0.85f, 0.88f), matB, true, false);
            CreateMeshPart(bagMesh, group.transform, "Bag_2", new Vector3(-0.35f, 0f, 0.48f), Quaternion.Euler(0f, -65f, -5f), new Vector3(0.82f, 0.78f, 0.82f), matA, true, false);
        }

        private static void CreateDetailedDumpster(Transform parent, string name, Vector3 pos, Quaternion rot, Material greenMat, Material darkSteel)
        {
            GameObject d = new GameObject(name);
            d.transform.SetParent(parent, false);
            d.transform.position = pos;
            d.transform.rotation = rot;

            GameObject bin = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bin.name = "BinBody";
            bin.transform.SetParent(d.transform, false);
            bin.transform.localPosition = new Vector3(0f, 0.76f, 0f);
            bin.transform.localScale = new Vector3(2.2f, 1.24f, 1.35f);
            bin.GetComponent<Renderer>().sharedMaterial = greenMat;
            bin.isStatic = true;

            // Sloped twin lids + top lip + caster wheels
            GameObject lidL = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lidL.name = "LidL";
            lidL.transform.SetParent(d.transform, false);
            lidL.transform.localPosition = new Vector3(-0.54f, 1.44f, 0f);
            lidL.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
            lidL.transform.localScale = new Vector3(1.06f, 0.10f, 1.44f);
            lidL.GetComponent<Renderer>().sharedMaterial = darkSteel;
            Object.DestroyImmediate(lidL.GetComponent<Collider>());
            lidL.isStatic = true;

            GameObject lidR = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lidR.name = "LidR";
            lidR.transform.SetParent(d.transform, false);
            lidR.transform.localPosition = new Vector3(0.54f, 1.44f, 0f);
            lidR.transform.localRotation = Quaternion.Euler(-4f, 0f, 0f);
            lidR.transform.localScale = new Vector3(1.06f, 0.10f, 1.44f);
            lidR.GetComponent<Renderer>().sharedMaterial = darkSteel;
            Object.DestroyImmediate(lidR.GetComponent<Collider>());
            lidR.isStatic = true;

            for (int x = -1; x <= 1; x += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    wheel.name = "Wheel";
                    wheel.transform.SetParent(d.transform, false);
                    wheel.transform.localPosition = new Vector3(x * 0.85f, 0.12f, z * 0.50f);
                    wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    wheel.transform.localScale = new Vector3(0.22f, 0.08f, 0.22f);
                    wheel.GetComponent<Renderer>().sharedMaterial = darkSteel;
                    Object.DestroyImmediate(wheel.GetComponent<Collider>());
                    wheel.isStatic = true;
                }
            }
        }

        private static void CreateStreetLamp(Transform parent, string name, Vector3 basePos, Quaternion rot, Material poleMat, Material bulbMat, Color lightColor, float intensity, float range)
        {
            GameObject lamp = new GameObject(name);
            lamp.transform.SetParent(parent, false);
            lamp.transform.position = basePos;
            lamp.transform.rotation = rot;

            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "LampPole";
            pole.transform.SetParent(lamp.transform, false);
            pole.transform.localPosition = new Vector3(0f, 3.1f, 0f);
            pole.transform.localScale = new Vector3(0.14f, 3.1f, 0.14f);
            pole.GetComponent<Renderer>().sharedMaterial = poleMat;
            Object.DestroyImmediate(pole.GetComponent<Collider>());
            pole.isStatic = true;

            CreateLocalBox(lamp.transform, "Arm", new Vector3(0f, 6.1f, 0.65f), new Vector3(0.10f, 0.10f, 1.4f), poleMat, true);
            CreateLocalBox(lamp.transform, "HeadHood", new Vector3(0f, 6.02f, 1.28f), new Vector3(0.46f, 0.12f, 0.65f), poleMat, true);
            CreateLocalBox(lamp.transform, "GlowingBulb", new Vector3(0f, 5.93f, 1.28f), new Vector3(0.36f, 0.08f, 0.50f), bulbMat, true);

            GameObject lightObj = new GameObject("LampLight");
            lightObj.transform.SetParent(lamp.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 5.65f, 1.35f);
            Light l = lightObj.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = lightColor;
            l.intensity = intensity;
            l.range = range;
        }

        private static void CreatePointLight(Transform parent, string name, Vector3 pos, Color color, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
        }

        private static void CreateBoxStack(Transform parent, string name, Vector3 basePos, Material cardboard)
        {
            GameObject group = new GameObject(name);
            group.transform.SetParent(parent, false);
            group.transform.position = basePos;

            GameObject b1 = CreateBox(group.transform, "Box1", basePos + new Vector3(0f, 0.42f, 0f), new Vector3(0.92f, 0.84f, 0.92f), cardboard, true, true);
            b1.transform.rotation = Quaternion.Euler(0f, 12f, 0f);
            GameObject b2 = CreateBox(group.transform, "Box2", basePos + new Vector3(0.86f, 0.34f, 0.25f), new Vector3(0.76f, 0.68f, 0.76f), cardboard, true, true);
            b2.transform.rotation = Quaternion.Euler(0f, -18f, 0f);
            GameObject b3 = CreateBox(group.transform, "Box3", basePos + new Vector3(0.10f, 1.14f, 0.05f), new Vector3(0.66f, 0.60f, 0.66f), cardboard, true, true);
            b3.transform.rotation = Quaternion.Euler(0f, 28f, 0f);
        }

        private static GameObject CreateLocalSolidBox(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool isStatic = true, bool collider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider)
            {
                Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            if (isStatic) go.isStatic = true;
            return go;
        }

        private static ZoneBarricade BuildBarricade(Transform parent, string name, Vector3 pos, Quaternion rot, float width = 11f)
        {
            Material hazardMat = GetMat("BarricadeHazard", Color.white, 0.05f, 0.42f, new Color(0.28f, 0.20f, 0f), NyangrakTextureFactory.GetHazardStripeAlbedo());
            Material woodMat = GetMat("BarricadeWood", Color.white, 0f, 0.22f, null, NyangrakTextureFactory.GetWoodCrateAlbedo());
            Material coneMat = GetMat("TrafficConeOrange", new Color(1f, 0.32f, 0.06f), 0.05f, 0.52f, new Color(0.35f, 0.08f, 0f));
            Material darkSteel = GetMat("DarkSteel", new Color(0.16f, 0.17f, 0.20f), 0.75f, 0.52f);

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;

            BoxCollider blocker = go.AddComponent<BoxCollider>();
            blocker.center = new Vector3(0f, 1.8f, 0f);
            blocker.size = new Vector3(width, 3.6f, 1.5f);

            List<GameObject> pieces = new List<GameObject>();
            float span = width * 0.30f;

            // Wooden Pallets & Crates in LOCAL coordinates
            int palletCount = width > 12.5f ? 4 : 3;
            for (int i = 0; i < palletCount; i++)
            {
                float t = palletCount == 1 ? 0f : (i / (float)(palletCount - 1)) * 2f - 1f;
                GameObject crate = CreateLocalSolidBox(go.transform, $"BarricadePallet_{i}",
                    new Vector3(t * span, 0.58f, 0f), new Vector3(1.65f, 1.16f, 0.95f), woodMat, false, false);
                crate.transform.localRotation = Quaternion.Euler(0f, (i % 2 == 0 ? 1f : -1f) * 6f, 0f);
                pieces.Add(crate);
            }

            // Striped Hazard Caution Boards scaled to barricade width
            float beamWidth = Mathf.Max(4f, width * 0.88f);
            GameObject beamTop = CreateLocalSolidBox(go.transform, "HazardBeamTop", new Vector3(0f, 1.55f, -0.2f), new Vector3(beamWidth, 0.36f, 0.16f), hazardMat, false, false);
            GameObject beamLow = CreateLocalSolidBox(go.transform, "HazardBeamLow", new Vector3(0f, 0.92f, -0.2f), new Vector3(beamWidth, 0.26f, 0.14f), hazardMat, false, false);
            pieces.Add(beamTop);
            pieces.Add(beamLow);

            // Sculpted Traffic Cones!
            Mesh coneMesh = NyangrakMeshFactory.GetTrafficConeMesh();
            int coneCount = width > 12.5f ? 5 : 4;
            float coneSpan = width * 0.35f;
            for (int i = 0; i < coneCount; i++)
            {
                float t = coneCount == 1 ? 0f : (i / (float)(coneCount - 1)) * 2f - 1f;
                GameObject cone = CreateMeshPart(coneMesh, go.transform, $"TrafficCone_{i}",
                    new Vector3(t * coneSpan, 0f, -0.75f), Quaternion.identity, Vector3.one * 1.05f, coneMat, false, false);
                pieces.Add(cone);
            }

            // Upright steel posts
            int postCount = width > 12.5f ? 4 : 3;
            float postSpan = width * 0.36f;
            for (int i = 0; i < postCount; i++)
            {
                float t = postCount == 1 ? 0f : (i / (float)(postCount - 1)) * 2f - 1f;
                GameObject post = CreateLocalSolidBox(go.transform, $"BarricadePost_{i}",
                    new Vector3(t * postSpan, 0.95f, -0.1f), new Vector3(0.14f, 1.9f, 0.14f), darkSteel, false, false);
                pieces.Add(post);
            }

            ZoneBarricade zb = go.AddComponent<ZoneBarricade>();
            zb.blockingCollider = blocker;
            zb.barrierObjects = pieces.ToArray();
            return zb;
        }

        private static void BuildShopStallAndNpc(
            Transform envRoot, Transform charsRoot,
            string stallName, string npcName,
            Vector3 stallPos, Quaternion stallRot, string signText)
        {
            Material stallWood = GetMat("StallWood_PBR", Color.white, 0f, 0.28f, null, NyangrakTextureFactory.GetWoodCrateAlbedo());
            Material awningMat = GetMat("StallAwning_PBR", Color.white, 0f, 0.25f, new Color(0.18f, 0.05f, 0.04f), NyangrakTextureFactory.GetAwningStripeAlbedo(), null, new Vector2(2f, 1f));
            Material pollockMat = GetMat("PollockFish_PBR", Color.white, 0.05f, 0.35f, new Color(0.12f, 0.08f, 0.02f), NyangrakTextureFactory.GetCatFurTexture(NyangrakRigNames.FurStylePollockScales));
            Material tunaMat = GetMat("TunaCan_PBR", Color.white, 0.55f, 0.68f, null, NyangrakTextureFactory.GetTunaCanLabelTexture());
            Material darkSteel = GetMat("DarkSteel", new Color(0.16f, 0.17f, 0.20f), 0.75f, 0.52f);
            Material bulbMat = GetMat("StallBulbGlow", new Color(1f, 0.88f, 0.55f), 0f, 0.9f, new Color(2.8f, 2.0f, 0.9f));

            GameObject stall = new GameObject(stallName);
            stall.transform.SetParent(envRoot, false);
            stall.transform.position = stallPos;
            stall.transform.rotation = stallRot;

            // Build all stall pieces in LOCAL coordinates so rotation works cleanly!
            CreateLocalSolidBox(stall.transform, "Counter", new Vector3(0f, 0.55f, -0.6f), new Vector3(4.8f, 1.1f, 1.15f), stallWood, true, true);
            CreateLocalSolidBox(stall.transform, "CounterTop", new Vector3(0f, 1.14f, -0.6f), new Vector3(5.0f, 0.08f, 1.28f), stallWood, true, false);
            CreateLocalSolidBox(stall.transform, "PillarL", new Vector3(-2.2f, 1.65f, -0.6f), new Vector3(0.20f, 3.3f, 0.20f), darkSteel, true, false);
            CreateLocalSolidBox(stall.transform, "PillarR", new Vector3(2.2f, 1.65f, -0.6f), new Vector3(0.20f, 3.3f, 0.20f), darkSteel, true, false);
            CreateLocalSolidBox(stall.transform, "PollockRackBar", new Vector3(-1.35f, 2.55f, -1.0f), new Vector3(1.8f, 0.06f, 0.06f), darkSteel, true, false);

            GameObject roof = CreateLocalSolidBox(stall.transform, "Awning", new Vector3(0f, 3.25f, -0.95f), new Vector3(5.4f, 0.18f, 2.4f), awningMat, true, false);
            roof.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);

            // Hanging Pocha Edison bulbs!
            for (int i = -2; i <= 2; i++)
            {
                GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulb.name = $"StallBulb_{i + 2}";
                bulb.transform.SetParent(stall.transform, false);
                bulb.transform.localPosition = new Vector3(i * 1.0f, 2.82f, -1.85f);
                bulb.transform.localScale = Vector3.one * 0.16f;
                bulb.GetComponent<Renderer>().sharedMaterial = bulbMat;
                Object.DestroyImmediate(bulb.GetComponent<Collider>());
            }

            // Glowing Korean Shop Sign right above the awning!
            CreateKoreanNeonSign(envRoot, $"Neon_{stallName}", signText,
                stallPos + stallRot * new Vector3(0f, 4.15f, -1.45f), stallRot, new Vector2(4.4f, 1.15f),
                new Color(0.18f, 0.10f, 0.02f), new Color(1f, 0.72f, 0.15f), new Color(1f, 0.96f, 0.75f), darkSteel);

            // Hanging Sculpted Dried Pollocks (북어포!)
            Mesh pollockMesh = NyangrakMeshFactory.GetPollockFishMesh();
            for (int i = 0; i < 3; i++)
            {
                CreateMeshPart(
                    pollockMesh,
                    stall.transform,
                    $"HangingPollock_{i}",
                    new Vector3(-1.9f + i * 0.55f, 2.52f, -1.0f),
                    Quaternion.Euler(180f, i * 22f, 0f),
                    Vector3.one * 0.65f,
                    pollockMat,
                    true,
                    false);
            }

            // Pyramid Stack of Labeled Tuna Cans
            for (int row = 0; row < 2; row++)
            {
                int count = 3 - row;
                for (int i = 0; i < count; i++)
                {
                    GameObject can = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    can.name = $"DisplayTuna_{row}_{i}";
                    can.transform.SetParent(stall.transform, false);
                    can.transform.localPosition = new Vector3(0.75f + (i + row * 0.5f) * 0.40f, 1.29f + row * 0.22f, -0.6f);
                    can.transform.localScale = new Vector3(0.34f, 0.11f, 0.34f);
                    can.GetComponent<Renderer>().sharedMaterial = tunaMat;
                    Object.DestroyImmediate(can.GetComponent<Collider>());
                }
            }

            // Merchant Cat '양말이' positioned cleanly in front of counter
            Vector3 npcPos = stallPos + stallRot * new Vector3(0f, 0.02f, -2.3f);
            GameObject npc = BuildCatModel(
                charsRoot,
                npcName,
                npcPos,
                new Vector3(1.04f, 1.04f, 1.04f),
                NyangrakRigNames.FurStyleGreyTabby,
                Color.white,
                new Color(0.95f, 0.95f, 0.97f),
                new Color(0.95f, 0.82f, 0.2f),
                CatAccessoryStyle.MerchantYangmal,
                hasPollockSlot: false,
                isBoss: false);
            npc.transform.rotation = stallRot * Quaternion.Euler(0f, 180f, 0f);

            ShopNPC shopNpc = npc.AddComponent<ShopNPC>();
            shopNpc.interactRange = 4.4f;

            // 상점 NPC는 상호작용 가능 오브젝트이므로 Interactable 레이어에 배치한다.
            NyangrakLayers.SetLayerRecursively(npc, NyangrakLayers.InteractableLayer);
        }

        private static void BuildCampaignEncounters(
            Transform encountersRoot, Transform charsRoot,
            CampaignBalanceAsset balance,
            ZoneBarricade barricade1, ZoneBarricade barricade3, ZoneBarricade barricade4)
        {
            // 모든 구간 메타/웨이브/적 스펙은 CampaignBalance.asset (단일 진실원)에서 읽는다.
            BuildZoneEncounter(encountersRoot, charsRoot, balance, balance.zone1, barricade1,
                addTrigger: false, Vector3.zero, Vector3.zero);
            BuildZoneEncounter(encountersRoot, charsRoot, balance, balance.zone3, barricade3,
                addTrigger: true, new Vector3(23.5f, 2f, 33f), new Vector3(3f, 5f, 15f));
            BuildZoneEncounter(encountersRoot, charsRoot, balance, balance.zone4, barricade4,
                addTrigger: true, new Vector3(43f, 2f, 21.5f), new Vector3(15f, 5f, 3f));
        }

        private static void BuildZoneEncounter(
            Transform encountersRoot, Transform charsRoot,
            CampaignBalanceAsset balance, ZoneEncounterSpec spec, ZoneBarricade barricade,
            bool addTrigger, Vector3 triggerPos, Vector3 triggerSize)
        {
            if (spec == null)
            {
                Debug.LogError("[NyangrakSceneBuilder] ZoneEncounterSpec이 비어 있어 구간 전투를 구성하지 못했습니다.");
                return;
            }

            GameObject zoneObj = new GameObject($"ZoneEncounter_{spec.zoneNumber}");
            zoneObj.transform.SetParent(encountersRoot, false);
            if (addTrigger)
            {
                zoneObj.transform.position = triggerPos;
                BoxCollider triggerCol = zoneObj.AddComponent<BoxCollider>();
                triggerCol.isTrigger = true;
                triggerCol.size = triggerSize;
            }

            ZoneEncounter encounter = zoneObj.AddComponent<ZoneEncounter>();
            encounter.zoneNumber = spec.zoneNumber;
            encounter.zoneTitle = spec.zoneTitle;
            encounter.objectivePrefix = spec.objectivePrefix;
            encounter.startOnGameStart = spec.startOnGameStart;
            encounter.barricadeToOpen = barricade;
            encounter.clearBannerMessage = spec.clearBannerMessage;
            encounter.nextZoneNumber = spec.nextZoneNumber;
            encounter.nextObjectiveTitle = spec.nextObjectiveTitle;
            encounter.nextObjectiveDetail = spec.nextObjectiveDetail;
            encounter.clearHealAmount = spec.clearHealAmount;
            encounter.lockEntranceOnStart = spec.lockEntranceOnStart;
            encounter.nextWaveDelay = spec.nextWaveDelay;

            int waveCount = spec.waves != null ? spec.waves.Length : 0;
            ZoneEncounter.WaveData[] waveData = new ZoneEncounter.WaveData[waveCount];
            for (int wi = 0; wi < waveCount; wi++)
            {
                ZoneWaveSpec waveSpec = spec.waves[wi];
                if (waveSpec == null) continue;

                // 첫 번째 웨이브는 게임 시작 즉시 열리는 구간(Zone 1)에서만 씬에 활성 상태로 둔다.
                bool keepActive = spec.startOnGameStart && wi == 0;
                ZoneEncounter.WaveData wave = new ZoneEncounter.WaveData
                {
                    waveBanner = waveSpec.waveBanner,
                    enemies = BuildWaveEnemies(charsRoot, waveSpec, keepActive)
                };

                // 4구간 두 번째 웨이브: 데이터 에셋의 miniBossKami(행동대장 까미)를 웨이브에 연결한다.
                if (spec.zoneNumber == 4 && wi == 1)
                {
                    wave.miniBoss = BuildMiniBossFromSpec(charsRoot, balance != null ? balance.miniBossKami : null);
                }

                waveData[wi] = wave;
            }

            encounter.waves = waveData;
        }

        private static EnemyAI[] BuildWaveEnemies(Transform charsRoot, ZoneWaveSpec waveSpec, bool keepActive)
        {
            int enemyCount = waveSpec.enemies != null ? waveSpec.enemies.Length : 0;
            EnemyAI[] enemies = new EnemyAI[enemyCount];
            for (int i = 0; i < enemyCount; i++)
            {
                EnemyUnitSpec unitSpec = waveSpec.enemies[i];
                if (unitSpec == null) continue;

                // 털색·배·눈·액세서리 프리셋은 furStyle + isElite에서 파생한다.
                ResolveCatVisuals(unitSpec.furStyle, unitSpec.isElite, false,
                    out Color furTint, out Color bellyColor, out Color eyeColor, out CatAccessoryStyle accessory);

                GameObject enemyObj = BuildEnemyCat(
                    charsRoot,
                    unitSpec.unitName,
                    unitSpec.spawnPosition,
                    unitSpec.furStyle,
                    furTint,
                    bellyColor,
                    eyeColor,
                    accessory,
                    scale: unitSpec.scale,
                    maxHp: unitSpec.maxHp,
                    damage: unitSpec.damage,
                    speed: unitSpec.speed,
                    caps: unitSpec.bottleCapDrop,
                    isElite: unitSpec.isElite,
                    title: unitSpec.enemyTitle,
                    isZone1Enemy: false,
                    yaw: unitSpec.yaw);

                if (!keepActive) enemyObj.SetActive(false);
                enemies[i] = enemyObj.GetComponent<EnemyAI>();
            }
            return enemies;
        }

        private static BossAI BuildMiniBossFromSpec(Transform charsRoot, BossUnitSpec spec)
        {
            if (spec == null)
            {
                Debug.LogError("[NyangrakSceneBuilder] miniBossKami 스펙이 비어 있어 중간 보스를 구성하지 못했습니다.");
                return null;
            }

            ResolveCatVisuals(spec.furStyle, false, true,
                out _, out Color bellyColor, out Color eyeColor, out CatAccessoryStyle accessory);
            BossAI miniBoss = BuildBossCat(
                charsRoot,
                spec.objectName,
                spec.spawnPosition,
                Quaternion.identity,
                spec.scale,
                spec.furStyle,
                bellyColor,
                eyeColor,
                accessory,
                bossName: spec.bossName,
                isFinalBoss: spec.isFinalBoss,
                maxHP: spec.maxHp,
                moveSpeed: spec.moveSpeed,
                chargeSpeed: spec.chargeSpeed,
                punchDamage: spec.punchDamage,
                punchDamagePhase2: spec.punchDamagePhase2,
                bottleCapDrop: spec.bottleCapDrop,
                introBanner: spec.introBanner,
                phase2Banner: spec.phase2Banner);
            miniBoss.portraitResourceName = spec.portraitResourceName;
            miniBoss.gameObject.SetActive(false);
            return miniBoss;
        }

        /// <summary>
        /// furStyle (+ isElite/isBoss)에서 털 틴트·배·눈·액세서리 프리셋을 파생하는 단일 헬퍼.
        /// 씬 빌더 전체에서 색상 하드코딩을 이곳으로 모은다.
        /// </summary>
        private static void ResolveCatVisuals(
            string furStyle, bool isElite, bool isBoss,
            out Color furTint, out Color bellyColor, out Color eyeColor, out CatAccessoryStyle accessory)
        {
            switch (furStyle)
            {
                case NyangrakRigNames.FurStyleCalico:
                    furTint = new Color(1f, 0.96f, 0.9f);
                    bellyColor = new Color(1f, 0.88f, 0.72f);
                    eyeColor = new Color(0.95f, 0.55f, 0.1f);
                    accessory = CatAccessoryStyle.PunkCollar;
                    break;

                case NyangrakRigNames.FurStyleBlackScar:
                    furTint = new Color(0.85f, 0.86f, 0.92f);
                    bellyColor = new Color(0.32f, 0.32f, 0.36f);
                    eyeColor = isBoss ? new Color(1f, 0.22f, 0.16f) : new Color(1f, 0.25f, 0.15f);
                    accessory = CatAccessoryStyle.ScarredThug;
                    break;

                case NyangrakRigNames.FurStyleTuxedo:
                    furTint = Color.white;
                    bellyColor = new Color(0.98f, 0.98f, 1f);
                    eyeColor = new Color(0.3f, 0.85f, 1f);
                    accessory = CatAccessoryStyle.TuxedoBowTie;
                    break;

                case NyangrakRigNames.FurStyleBossTiger:
                    furTint = Color.white;
                    bellyColor = new Color(0.98f, 0.89f, 0.70f);
                    eyeColor = new Color(1f, 0.72f, 0.12f);
                    accessory = CatAccessoryStyle.BossDtungho;
                    break;

                default: // grey_tabby 등 기타 스타일 (상인/서브 캐릭터용 기본 프리셋)
                    furTint = Color.white;
                    bellyColor = new Color(0.95f, 0.95f, 0.97f);
                    eyeColor = new Color(0.95f, 0.82f, 0.2f);
                    accessory = CatAccessoryStyle.MerchantYangmal;
                    break;
            }

            // 정예(엘리트)는 금색 눈으로 승격해 위협감을 준다.
            if (isElite)
            {
                eyeColor = new Color(1f, 0.78f, 0.15f);
            }
        }

        private static GameObject BuildPlayerNabi(Transform parent, Vector3 pos)
        {
            GameObject player = BuildCatModel(
                parent,
                "Player_Nabi",
                pos,
                new Vector3(1.08f, 1.08f, 1.08f),
                NyangrakRigNames.FurStyleTabbyOrange,
                Color.white,
                new Color(0.99f, 0.93f, 0.82f),
                new Color(0.88f, 0.65f, 0.18f),
                CatAccessoryStyle.HeroScarf,
                hasPollockSlot: true,
                isBoss: false);
            player.tag = "Player";

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 0.80f, 0f);
            cc.radius = 0.40f;
            cc.height = 1.60f;
            cc.slopeLimit = 45f;
            cc.stepOffset = 0.35f;

            player.AddComponent<PlayerController>();
            player.AddComponent<PlayerCombat>();

            // 플레이어 전체를 표준 Player 레이어에 배치한다. (카메라/전투 판정 마스크 단일화)
            NyangrakLayers.SetLayerRecursively(player, NyangrakLayers.PlayerLayer);
            return player;
        }

        private static GameObject BuildEnemyCat(
            Transform parent, string name, Vector3 pos,
            string furStyle, Color furTint, Color bellyColor, Color eyeColor, CatAccessoryStyle accessory,
            float scale = 1.02f, float maxHp = 85f, float damage = 10f, float speed = 3.8f, int caps = 7,
            bool isElite = false, string title = "", bool isZone1Enemy = false, float yaw = 180f)
        {
            GameObject enemy = BuildCatModel(
                parent,
                name,
                pos,
                new Vector3(scale, scale, scale),
                furStyle,
                furTint,
                bellyColor,
                eyeColor,
                accessory,
                hasPollockSlot: false,
                isBoss: false);
            enemy.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            CapsuleCollider col = enemy.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.76f * scale, 0f);
            col.radius = 0.43f * scale;
            col.height = 1.52f * scale;

            NavMeshAgent agent = enemy.AddComponent<NavMeshAgent>();
            agent.speed = speed;
            agent.angularSpeed = 360f;
            agent.acceleration = 12f;
            agent.stoppingDistance = isElite ? 1.8f : 1.5f;
            agent.radius = 0.41f * scale;
            agent.height = 1.56f * scale;

            GameObject hpBarObj = new GameObject("WorldHealthBar");
            hpBarObj.transform.SetParent(enemy.transform, false);
            hpBarObj.transform.localPosition = new Vector3(0f, isElite ? 2.35f : 1.85f * scale, 0f);
            hpBarObj.AddComponent<WorldHealthBar>();

            EnemyAI ai = enemy.AddComponent<EnemyAI>();
            ai.maxHP = maxHp;
            ai.detectRange = isElite ? 16f : 12f;
            ai.attackRange = isElite ? 2.15f : 1.8f;
            ai.attackInterval = isElite ? 1.3f : 1.5f;
            ai.attackDamage = damage;
            ai.moveSpeed = speed;
            ai.bottleCapDrop = caps;
            ai.isZone1Enemy = isZone1Enemy;
            ai.isElite = isElite;
            ai.enemyTitle = title;

            // 적(일반/엘리트)은 표준 Enemy 레이어에 배치한다.
            NyangrakLayers.SetLayerRecursively(enemy, NyangrakLayers.EnemyLayer);

            return enemy;
        }

        private static BossAI BuildBossCat(
            Transform parent,
            string objName,
            Vector3 pos,
            Quaternion rot,
            Vector3 bodyScale,
            string furStyle,
            Color bellyColor,
            Color eyeColor,
            CatAccessoryStyle accessory,
            string bossName,
            bool isFinalBoss,
            float maxHP,
            float moveSpeed,
            float chargeSpeed,
            float punchDamage,
            float punchDamagePhase2,
            int bottleCapDrop,
            string introBanner,
            string phase2Banner)
        {
            GameObject bossObj = BuildCatModel(
                parent,
                objName,
                pos,
                bodyScale,
                furStyle,
                Color.white,
                bellyColor,
                eyeColor,
                accessory,
                hasPollockSlot: false,
                isBoss: true);
            bossObj.transform.rotation = rot;

            CapsuleCollider col = bossObj.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.76f * bodyScale.y, 0f);
            col.radius = 0.46f * bodyScale.x;
            col.height = 1.52f * bodyScale.y;

            NavMeshAgent agent = bossObj.AddComponent<NavMeshAgent>();
            agent.speed = moveSpeed;
            agent.angularSpeed = 320f;
            agent.acceleration = 14f;
            agent.stoppingDistance = isFinalBoss ? 2.4f : 2.0f;
            agent.radius = isFinalBoss ? 0.88f : 0.65f;
            agent.height = isFinalBoss ? 2.8f : 2.3f;

            BossAI bossAi = bossObj.AddComponent<BossAI>();
            bossAi.bossName = bossName;
            bossAi.isFinalBoss = isFinalBoss;
            bossAi.maxHP = maxHP;
            bossAi.moveSpeed = moveSpeed;
            bossAi.chargeSpeed = chargeSpeed;
            bossAi.punchDamage = punchDamage;
            bossAi.punchDamagePhase2 = punchDamagePhase2;
            bossAi.bottleCapDrop = bottleCapDrop;
            bossAi.introBanner = introBanner;
            bossAi.phase2Banner = phase2Banner;

            // 보스(중간 보스/최종 보스)도 표준 Enemy 레이어에 배치한다.
            NyangrakLayers.SetLayerRecursively(bossObj, NyangrakLayers.EnemyLayer);

            return bossAi;
        }

        private static void BuildBossArenaTrigger(Transform parent, BossAI boss)
        {
            GameObject blockerObj = new GameObject("BossArena_EntranceBlocker");
            blockerObj.transform.SetParent(parent, false);
            blockerObj.transform.position = new Vector3(60.8f, 3.5f, 3f);
            BoxCollider blocker = blockerObj.AddComponent<BoxCollider>();
            blocker.isTrigger = false;
            blocker.size = new Vector3(1.2f, 7f, 14f);
            blocker.enabled = false;

            GameObject triggerObj = new GameObject("BossArenaTrigger");
            triggerObj.transform.SetParent(parent, false);
            triggerObj.transform.position = new Vector3(63.5f, 2f, 3f);
            BoxCollider bc = triggerObj.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(3f, 5f, 14f);

            BossArenaTrigger trigger = triggerObj.AddComponent<BossArenaTrigger>();
            trigger.targetBoss = boss;
            trigger.isMiniBossTrigger = false;
            trigger.closeEntranceBehind = true;
            trigger.entranceBlocker = blocker;
        }

        private static GameObject BuildAllyCatTemplate(Transform parent)
        {
            GameObject ally = BuildCatModel(
                parent,
                "AllyBoxCatTemplate",
                new Vector3(0f, -20f, 0f),
                new Vector3(0.78f, 0.78f, 0.78f),
                NyangrakRigNames.FurStyleGreyTabby,
                Color.white,
                Color.white,
                new Color(1f, 0.88f, 0.2f),
                CatAccessoryStyle.BoxHelmetAlly,
                hasPollockSlot: false,
                isBoss: false);

            NavMeshAgent agent = ally.AddComponent<NavMeshAgent>();
            agent.speed = 8.5f;
            agent.angularSpeed = 480f;
            agent.acceleration = 22f;
            agent.stoppingDistance = 1.4f;
            agent.radius = 0.35f;
            agent.height = 1.1f;

            ally.AddComponent<AllyCatAI>();

            // 아군 템플릿(소환 프리팹)도 Interactable 레이어에 배치한다.
            NyangrakLayers.SetLayerRecursively(ally, NyangrakLayers.InteractableLayer);
            return ally;
        }

        private static GameObject BuildBottleCapTemplate(Transform parent, int capValue)
        {
            Material goldMat = GetMat("BottleCapGold_PBR", new Color(1f, 0.84f, 0.16f), 0.88f, 0.78f, new Color(0.55f, 0.38f, 0.02f));
            GameObject cap = CreateMeshPart(
                NyangrakMeshFactory.GetBottleCapMesh(),
                parent,
                "BottleCapTemplate",
                new Vector3(0f, -20f, 0f),
                Quaternion.identity,
                Vector3.one * 1.45f,
                goldMat,
                false,
                false);
            SphereCollider sc = cap.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.35f;
            BottleCapPickup pickup = cap.AddComponent<BottleCapPickup>();
            // 기본 획득 가치는 CampaignBalanceAsset.defaultCapTemplateValue에서 전달받는다.
            pickup.capAmount = capValue;

            // 병뚜껑 픽업(및 이 템플릿으로 찍어내는 보너스 픽업)도 Interactable 레이어에 배치한다.
            NyangrakLayers.SetLayerRecursively(cap, NyangrakLayers.InteractableLayer);
            return cap;
        }

        private static Mesh EnsureKittyFurMesh()
        {
            Mesh src = AssetDatabase.LoadAssetAtPath<Mesh>(KittyFbxPath);
            if (src == null)
            {
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(KittyFbxPath))
                {
                    if (o is Mesh m) { src = m; break; }
                }
            }
            if (src == null)
            {
                Debug.LogError("[NyangrakSceneBuilder] Kitty_001.fbx mesh not found at " + KittyFbxPath);
                return null;
            }

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(KittyFurMeshPath);
            Mesh copy = Object.Instantiate(src);
            copy.name = "Kitty_Fur";
            copy.SetUVs(1, new List<Vector3>(src.vertices));
            copy.SetUVs(2, new List<Vector3>(src.normals));

            if (existing != null)
            {
                EditorUtility.CopySerialized(copy, existing);
                Object.DestroyImmediate(copy);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(copy, KittyFurMeshPath);
            return copy;
        }

        private static Material CreateCatFurMaterial(string name, string furStyle, Color irisColor)
        {
            string path = $"{MatFolder}/CatFur_{name}.mat";
            Shader shader = Shader.Find(NyangrakShaders.CatFurShaderName);
            if (shader == null)
            {
                Debug.LogError("[NyangrakSceneBuilder] Shader not found: " + NyangrakShaders.CatFurShaderName);
                return GetMat($"Fallback_{name}", Color.gray);
            }

            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = shader;
            }

            Color colA = new Color(0.55f, 0.48f, 0.40f);
            Color colB = new Color(0.18f, 0.14f, 0.12f);
            Color colP = Color.white;
            Color colW = new Color(0.97f, 0.95f, 0.91f);
            float stripe = 0.7f, freq = 105f, warp = 3.5f, patch = 0f;
            float chest = 0.5f, belly = 0f, paws = 0f, muzzle = 0.4f, blaze = 0f, tailTip = 0f, seed = 1f, eyeScale = 1.08f;

            switch (furStyle)
            {
                case NyangrakRigNames.FurStyleTabbyOrange: // 나비: 치즈 태비 (Mozzi 스타일! 주황+흰양말+흰가슴+흰꼬리끝)
                    colA = new Color(0.95f, 0.62f, 0.26f);
                    colB = new Color(0.76f, 0.38f, 0.12f);
                    stripe = 0.75f; freq = 102f; warp = 3.5f;
                    chest = 0.9f; belly = 0.65f; paws = 1f; muzzle = 0.5f; tailTip = 1f; seed = 2f; eyeScale = 1.15f;
                    break;
                case NyangrakRigNames.FurStyleCalico: // 삼색불량냥 (Simba 스타일: 크림+주황얼룩+진갈줄무늬)
                    colA = new Color(0.76f, 0.68f, 0.58f);
                    colB = new Color(0.24f, 0.18f, 0.14f);
                    colP = new Color(0.92f, 0.50f, 0.16f);
                    stripe = 0.58f; freq = 105f; warp = 4.2f; patch = 0.92f;
                    chest = 0.7f; belly = 0.8f; paws = 0.9f; muzzle = 0.55f; seed = 4f; eyeScale = 1.05f;
                    break;
                case NyangrakRigNames.FurStyleBlackScar: // 까만골목냥: 시크한 다크 차콜 올블랙
                    colA = new Color(0.09f, 0.09f, 0.11f);
                    colB = new Color(0.03f, 0.03f, 0.04f);
                    stripe = 0.25f; freq = 115f; warp = 2.8f;
                    chest = 0.25f; paws = 0f; muzzle = 0f; seed = 7f; eyeScale = 1.12f;
                    break;
                case NyangrakRigNames.FurStyleTuxedo: // 턱시도깡패냥 (Ggami 스타일!)
                    colA = new Color(0.05f, 0.05f, 0.06f);
                    colB = new Color(0.05f, 0.05f, 0.06f);
                    stripe = 0f;
                    chest = 1f; belly = 1f; paws = 1f; muzzle = 1f; blaze = 1f; seed = 3f; eyeScale = 1.25f;
                    break;
                case NyangrakRigNames.FurStyleGreyTabby: // 양말이 (회색 고등어 태비 + 완벽한 흰 양말!)
                    colA = new Color(0.50f, 0.46f, 0.42f);
                    colB = new Color(0.14f, 0.12f, 0.11f);
                    stripe = 0.92f; freq = 118f; warp = 3.0f;
                    chest = 0.75f; belly = 0.5f; paws = 1f; muzzle = 0.6f; tailTip = 0.8f; seed = 5f; eyeScale = 1.08f;
                    break;
                case NyangrakRigNames.FurStyleBossTiger: // 최종 보스 뚱호: 강렬한 호랑이 치즈 줄무늬!
                    colA = new Color(0.95f, 0.48f, 0.14f);
                    colB = new Color(0.11f, 0.06f, 0.04f);
                    stripe = 1.0f; freq = 128f; warp = 3.8f;
                    chest = 0.75f; belly = 0.85f; paws = 0.35f; muzzle = 0.65f; seed = 9f; eyeScale = 1.15f;
                    break;
            }

            m.SetColor("_BaseColor", Color.white);
            m.SetColor("_ColorA", colA);
            m.SetColor("_ColorB", colB);
            m.SetColor("_ColorP", colP);
            m.SetColor("_ColorW", colW);
            m.SetColor("_ColorPink", new Color(0.88f, 0.55f, 0.56f));
            m.SetFloat("_StripeStrength", stripe);
            m.SetFloat("_StripeFreq", freq);
            m.SetFloat("_StripeWarp", warp);
            m.SetFloat("_PatchAmount", patch);
            m.SetFloat("_WhiteChest", chest);
            m.SetFloat("_WhiteBelly", belly);
            m.SetFloat("_WhitePaws", paws);
            m.SetFloat("_WhiteMuzzle", muzzle);
            m.SetFloat("_WhiteBlaze", blaze);
            m.SetFloat("_WhiteTailTip", tailTip);
            m.SetFloat("_Wrap", 0.38f);
            m.SetFloat("_RimStrength", 0.40f);
            m.SetFloat("_Sheen", 0.10f);
            m.SetFloat("_Seed", seed);
            m.SetColor("_ColorEye", irisColor);
            m.SetFloat("_EyeScale", eyeScale);
            m.SetFloat("_EyeOpen", 1f);
            m.SetFloat("_Pupil", 0.36f);

            EditorUtility.SetDirty(m);
            return m;
        }

        private static Transform FindDeep(Transform t, string boneName)
        {
            if (t == null) return null;
            if (t.name == boneName) return t;
            foreach (Transform c in t)
            {
                Transform r = FindDeep(c, boneName);
                if (r != null) return r;
            }
            return null;
        }

        private static void SetWorldScale(Transform t, Vector3 worldScale)
        {
            Vector3 p = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(
                worldScale.x / Mathf.Max(0.0001f, p.x),
                worldScale.y / Mathf.Max(0.0001f, p.y),
                worldScale.z / Mathf.Max(0.0001f, p.z));
        }

        private static GameObject BuildCatModel(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 bodyScale,
            string furStyle,
            Color furTint,
            Color bellyColor,
            Color irisColor,
            CatAccessoryStyle accessory,
            bool hasPollockSlot,
            bool isBoss)
        {
            GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KittyFbxPath);
            Mesh collarMesh = AssetDatabase.LoadAssetAtPath<Mesh>(CatCollarMeshPath);

            Material furMat = CreateCatFurMaterial(name, furStyle, irisColor);            Material whiskerMat = GetMat("CatWhisker_White", new Color(0.96f, 0.96f, 0.96f), 0f, 0.3f, new Color(0.2f, 0.2f, 0.2f));
            Material darkMat = GetMat("CatDark_PBR", new Color(0.06f, 0.06f, 0.08f), 0.15f, 0.75f);
            Material eyeWhiteMat = GetMat("CatEyeWhite", Color.white, 0f, 0.85f);
            Material scarfMat = GetMat("NabiHeroScarf", new Color(0.88f, 0.14f, 0.12f), 0f, 0.32f, new Color(0.15f, 0.01f, 0.01f));
            Material goldMat = GetMat("BossGoldChain", new Color(1f, 0.84f, 0.16f), 0.90f, 0.82f, new Color(0.32f, 0.22f, 0f));
            Material leatherMat = GetMat("BossLeatherVest", new Color(0.12f, 0.11f, 0.15f), 0.25f, 0.55f);
            Material bandanaMat = GetMat("ShopBandana", new Color(0.82f, 0.16f, 0.22f), 0f, 0.3f);
            Material boxHelmetMat = GetMat("BoxHelmet_PBR", Color.white, 0f, 0.20f, null, NyangrakTextureFactory.GetBoxHelmetTexture());
            Material sunglassesLensMat = GetMat("BossShadesLens", new Color(0.04f, 0.04f, 0.08f), 0.8f, 0.96f, new Color(0.05f, 0.06f, 0.12f));

            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            // BodyRoot holds the native 3-head-tall anthropomorphic bipedal cat rig!
            GameObject bodyRoot = new GameObject("BodyRoot");
            bodyRoot.transform.SetParent(root.transform, false);
            bodyRoot.transform.localPosition = Vector3.zero;
            bodyRoot.transform.localRotation = Quaternion.identity;
            bodyRoot.transform.localScale = bodyScale;

            // 1. Hips Pivot at y = 0.52m (top of straight bipedal legs)
            GameObject hipsObj = new GameObject("HipsPivot");
            hipsObj.transform.SetParent(bodyRoot.transform, false);
            hipsObj.transform.localPosition = new Vector3(0f, 0.52f, 0f);

            // 2. Sculpted Pear-Shaped Bipedal Torso (y: 0.00 -> 0.52)
            GameObject torsoObj = CreateMeshPart(_bipedalTorsoMesh, hipsObj.transform, "Torso", Vector3.zero, Quaternion.identity, Vector3.one, furMat, false, false);

            // 3. Head Pivot perched cleanly atop the vertical neck (local y = 0.48)
            GameObject headPivot = new GameObject("HeadPivot");
            headPivot.transform.SetParent(torsoObj.transform, false);
            headPivot.transform.localPosition = new Vector3(0f, 0.48f, 0.01f);

            // High-quality skinned Kitty_001 Head (eyes, ears, jaw, muzzle, CatFur shader!)
            const float headScale = NyangrakShaders.BodyToKittyHeadScale;

            Animator unityAnim = null;
            Transform skull = null;
            Transform jaw = null;
            Transform earL = null;
            Transform earR = null;
            float s = headScale * bodyScale.x;
            Quaternion BaseRot = Quaternion.identity;
            Transform bindBase = null;

            if (fbxPrefab == null)
            {
                Debug.LogWarning("[NyangrakSceneBuilder] Kitty FBX missing at " + KittyFbxPath +
                                 " — built '" + name + "' without the skinned head mesh.");
            }
            else
            {
                GameObject kittyHeadInst = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
                kittyHeadInst.name = NyangrakRigNames.HeadMeshRoot;
                kittyHeadInst.transform.SetParent(headPivot.transform, false);
                kittyHeadInst.transform.localPosition = new Vector3(0f, -0.192f * headScale, -0.138f * headScale);
                kittyHeadInst.transform.localRotation = Quaternion.identity;
                kittyHeadInst.transform.localScale = Vector3.one * headScale;

                unityAnim = kittyHeadInst.GetComponent<Animator>();
                if (unityAnim != null)
                {
                    unityAnim.applyRootMotion = false;
                    unityAnim.enabled = false;
                }

                SkinnedMeshRenderer smr = kittyHeadInst.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr != null)
                {
                    if (_kittyHeadMesh != null) smr.sharedMesh = _kittyHeadMesh;
                    smr.sharedMaterial = furMat;
                    smr.shadowCastingMode = ShadowCastingMode.On;
                    smr.updateWhenOffscreen = true;
                }

                // Back-head suture cap: seals the open rear seam left by the head-only extraction.
                CreateMeshPart(_bipedalBackHeadCapMesh, headPivot.transform, "BackHeadCap", new Vector3(0f, 0.165f, -0.028f), Quaternion.identity, Vector3.one, furMat, false, false);

                skull = FindDeep(kittyHeadInst.transform, NyangrakRigNames.BoneSkull);
                jaw = FindDeep(kittyHeadInst.transform, NyangrakRigNames.BoneJaw);
                earL = FindDeep(kittyHeadInst.transform, NyangrakRigNames.BoneEarLeft);
                earR = FindDeep(kittyHeadInst.transform, NyangrakRigNames.BoneEarRight);

                s = smr != null ? smr.transform.lossyScale.x : headScale * bodyScale.x;
                BaseRot = smr != null ? smr.transform.rotation : kittyHeadInst.transform.rotation;
                bindBase = smr != null ? smr.transform : kittyHeadInst.transform;
            }

            if (bindBase == null) bindBase = headPivot.transform;
            Transform faceBindBase = bindBase;
            Vector3 BindToWorld(Vector3 bind) => faceBindBase.TransformPoint(bind);
            Vector3 BindDir(Vector3 d) => faceBindBase.TransformDirection(d);

            // 4. Bipedal Arms (hanging cleanly from sides of shoulders!)
            GameObject armLUpper = CreateMeshPart(_bipedalUpperArmMesh, torsoObj.transform, "ArmL_Upper", new Vector3(-0.175f, 0.40f, 0.00f), Quaternion.Euler(-6f, 0f, -14f), Vector3.one, furMat, false, false);
            GameObject armLForearm = CreateMeshPart(_bipedalForearmPawMesh, armLUpper.transform, "ArmL_Forearm", new Vector3(0f, -0.20f, 0f), Quaternion.Euler(-18f, 0f, 0f), Vector3.one, furMat, false, false);

            GameObject armRUpper = CreateMeshPart(_bipedalUpperArmMesh, torsoObj.transform, "ArmR_Upper", new Vector3(0.175f, 0.40f, 0.00f), Quaternion.Euler(-6f, 0f, 14f), Vector3.one, furMat, false, false);
            GameObject armRForearm = CreateMeshPart(_bipedalForearmPawMesh, armRUpper.transform, "ArmR_Forearm", new Vector3(0f, -0.20f, 0f), Quaternion.Euler(-18f, 0f, 0f), Vector3.one, furMat, false, false);

            // 5. Bipedal Legs (planted cleanly beneath hips to y = 0.00!)
            GameObject legLThigh = CreateMeshPart(_bipedalThighMesh, hipsObj.transform, "LegL_Thigh", new Vector3(-0.092f, 0.01f, 0.00f), Quaternion.Euler(0f, 0f, -3f), Vector3.one, furMat, false, false);
            GameObject legLShin = CreateMeshPart(_bipedalShinFootMesh, legLThigh.transform, "LegL_ShinFoot", new Vector3(0f, -0.26f, 0f), Quaternion.identity, Vector3.one, furMat, false, false);

            GameObject legRThigh = CreateMeshPart(_bipedalThighMesh, hipsObj.transform, "LegR_Thigh", new Vector3(0.092f, 0.01f, 0.00f), Quaternion.Euler(0f, 0f, 3f), Vector3.one, furMat, false, false);
            GameObject legRShin = CreateMeshPart(_bipedalShinFootMesh, legRThigh.transform, "LegR_ShinFoot", new Vector3(0f, -0.26f, 0f), Quaternion.identity, Vector3.one, furMat, false, false);

            // 6. 5-Segment Fluffy Bipedal Tail sweeping gracefully behind hips!
            Transform[] tailSegs = new Transform[5];
            Transform tailParent = hipsObj.transform;
            for (int ti = 0; ti < 5; ti++)
            {
                Vector3 segPos = ti == 0 ? new Vector3(0f, 0.07f, -0.14f) : new Vector3(0f, 0f, -0.13f);
                float segPitch = ti == 0 ? 18f : (ti == 1 ? 16f : (ti == 2 ? 12f : 4f));
                GameObject segObj = CreateMeshPart(_bipedalTailMeshes[ti], tailParent, $"Tail_{ti}", segPos, Quaternion.Euler(segPitch, 0f, 0f), Vector3.one, furMat, false, false);
                tailSegs[ti] = segObj.transform;
                tailParent = segObj.transform;
            }

            // 7. Delicate 3D Whiskers + MouthPoint anchored to Kitty skull
            Transform faceParent = skull != null ? skull : headPivot.transform;
            GameObject faceDetails = new GameObject("FaceDetails");
            faceDetails.transform.SetParent(faceParent, false);
            faceDetails.transform.position = BindToWorld(new Vector3(0f, 0.24f, 0.17f));
            faceDetails.transform.rotation = BaseRot;

            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 dir = new Vector3(side * 1f, k * 0.22f, -0.25f + k * 0.08f).normalized;
                    Vector3 start = new Vector3(0.022f * side, 0.222f, 0.200f);
                    GameObject wk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    wk.name = $"Whisker_{side}_{k}";
                    Object.DestroyImmediate(wk.GetComponent<Collider>());
                    wk.GetComponent<Renderer>().sharedMaterial = whiskerMat;
                    wk.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    wk.transform.SetParent(faceDetails.transform, true);
                    Vector3 worldDir = BindDir(dir);
                    wk.transform.position = BindToWorld(start) + worldDir * (0.075f * s * 0.5f);
                    wk.transform.rotation = Quaternion.FromToRotation(Vector3.up, worldDir);
                    SetWorldScale(wk.transform, new Vector3(0.0014f * s, 0.075f * s * 0.5f, 0.0014f * s));
                }
            }

            // Laser Hiss MouthPoint right in front of muzzle
            GameObject mouthPoint = new GameObject("MouthPoint");
            mouthPoint.transform.SetParent(faceDetails.transform, true);
            mouthPoint.transform.position = BindToWorld(new Vector3(0f, 0.218f, 0.225f));
            mouthPoint.transform.rotation = BaseRot;

            // Optional Dried Pollock Bat Weapon gripped cleanly in the right bipedal paw!
            GameObject pollockWeapon = null;
            if (hasPollockSlot)
            {
                Material pollockMat = GetMat("PollockFish_PBR", Color.white, 0.05f, 0.35f, new Color(0.14f, 0.09f, 0.02f), NyangrakTextureFactory.GetCatFurTexture(NyangrakRigNames.FurStylePollockScales));
                pollockWeapon = new GameObject("PollockBatVisual");
                pollockWeapon.transform.SetParent(armRForearm.transform, false);
                pollockWeapon.transform.localPosition = new Vector3(0.01f, -0.19f, 0.05f);
                pollockWeapon.transform.localRotation = Quaternion.Euler(68f, 0f, -10f);
                pollockWeapon.transform.localScale = Vector3.one * 0.90f;
                CreateMeshPart(NyangrakMeshFactory.GetPollockFishMesh(), pollockWeapon.transform, "SculptedPollock", Vector3.zero, Quaternion.identity, Vector3.one, pollockMat);
            }

            // 8. Character-Specific Costumes neatly wrapping the upright neck & face!
            GameObject furyAura = null;
            GameObject whiteFlag = null;
            Transform neckAttach = torsoObj.transform;

            void BuildNeckRing(Material ringMat, Material bellMat, float ringThickness, float bellSize, bool heroScarfTails = false)
            {
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "NeckCollar";
                Object.DestroyImmediate(ring.GetComponent<Collider>());
                ring.GetComponent<Renderer>().sharedMaterial = ringMat;
                ring.transform.SetParent(neckAttach, false);
                ring.transform.localPosition = new Vector3(0f, 0.475f, 0.008f);
                ring.transform.localScale = new Vector3(0.245f, ringThickness, 0.235f);

                if (bellMat != null && bellSize > 0.001f)
                {
                    CreatePrimitivePart(PrimitiveType.Sphere, neckAttach, "NeckBell", new Vector3(0f, 0.445f, 0.132f), Vector3.one * bellSize, bellMat);
                }

                if (heroScarfTails)
                {
                    GameObject tail1 = CreatePrimitivePart(PrimitiveType.Cube, neckAttach, "ScarfTailL", new Vector3(-0.04f, 0.36f, -0.145f), new Vector3(0.075f, 0.22f, 0.024f), ringMat);
                    tail1.transform.localRotation = Quaternion.Euler(22f, 0f, -12f);
                    GameObject tail2 = CreatePrimitivePart(PrimitiveType.Cube, neckAttach, "ScarfTailR", new Vector3(0.045f, 0.34f, -0.155f), new Vector3(0.068f, 0.25f, 0.022f), ringMat);
                    tail2.transform.localRotation = Quaternion.Euler(28f, 0f, 14f);
                }
            }

            switch (accessory)
            {
                case CatAccessoryStyle.HeroScarf:
                    BuildNeckRing(scarfMat, goldMat, 0.045f, 0.068f, heroScarfTails: true);
                    break;

                case CatAccessoryStyle.PunkCollar:
                    BuildNeckRing(bandanaMat, goldMat, 0.036f, 0.058f);
                    break;

                case CatAccessoryStyle.ScarredThug:
                    BuildNeckRing(leatherMat, goldMat, 0.038f, 0.060f);
                    break;

                case CatAccessoryStyle.TuxedoBowTie:
                {
                    BuildNeckRing(bandanaMat, null, 0.024f, 0f);
                    CreatePrimitivePart(PrimitiveType.Cube, neckAttach, "BowTie", new Vector3(0f, 0.465f, 0.128f), new Vector3(0.16f, 0.062f, 0.040f), bandanaMat);
                    break;
                }

                case CatAccessoryStyle.MerchantYangmal:
                {
                    CreateWorldPrim(PrimitiveType.Cylinder, "Bandana", faceDetails.transform, bandanaMat, BindToWorld(new Vector3(0f, 0.268f, 0.162f)), BaseRot * Quaternion.Euler(14f, 0f, 0f), new Vector3(0.088f * s, 0.014f * s, 0.082f * s));
                    CreateWorldPrim(PrimitiveType.Cylinder, "GlassesL", faceDetails.transform, goldMat, BindToWorld(new Vector3(-0.022f, 0.2425f, 0.205f)), BaseRot * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.022f * s, 0.003f * s, 0.022f * s));
                    CreateWorldPrim(PrimitiveType.Cylinder, "GlassesR", faceDetails.transform, goldMat, BindToWorld(new Vector3(0.022f, 0.2425f, 0.205f)), BaseRot * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.022f * s, 0.003f * s, 0.022f * s));
                    CreateWorldPrim(PrimitiveType.Cube, "GlassesBridge", faceDetails.transform, goldMat, BindToWorld(new Vector3(0f, 0.244f, 0.207f)), BaseRot, new Vector3(0.024f * s, 0.004f * s, 0.004f * s));
                    BuildNeckRing(leatherMat, goldMat, 0.036f, 0.062f);
                    break;
                }

                case CatAccessoryStyle.BossDtungho:
                {
                    // Aviator Shades + Chunky Gold Boss Chain & Giant Medallion!
                    CreateWorldPrim(PrimitiveType.Cube, "ShadesL", faceDetails.transform, sunglassesLensMat, BindToWorld(new Vector3(-0.023f, 0.2425f, 0.206f)), BaseRot * Quaternion.Euler(0f, -10f, -6f), new Vector3(0.032f * s, 0.020f * s, 0.008f * s));
                    CreateWorldPrim(PrimitiveType.Cube, "ShadesR", faceDetails.transform, sunglassesLensMat, BindToWorld(new Vector3(0.023f, 0.2425f, 0.206f)), BaseRot * Quaternion.Euler(0f, 10f, 6f), new Vector3(0.032f * s, 0.020f * s, 0.008f * s));
                    CreateWorldPrim(PrimitiveType.Cube, "ShadesBridge", faceDetails.transform, goldMat, BindToWorld(new Vector3(0f, 0.248f, 0.209f)), BaseRot, new Vector3(0.070f * s, 0.0045f * s, 0.005f * s));

                    BuildNeckRing(goldMat, goldMat, 0.044f, 0.105f);

                    Material auraMat = GetMat("BossFuryAura", new Color(1f, 0.16f, 0.08f, 0.6f), 0f, 0.9f, new Color(3.0f, 0.35f, 0.1f));
                    furyAura = CreatePrimitivePart(PrimitiveType.Cylinder, root.transform, "FuryAura", new Vector3(0f, 0.06f, 0f), new Vector3(3.1f, 0.05f, 3.1f), auraMat);

                    whiteFlag = new GameObject("WhiteFlag");
                    whiteFlag.transform.SetParent(root.transform, false);
                    whiteFlag.transform.localPosition = new Vector3(0.75f, 0.65f, 0.25f);
                    CreatePrimitivePart(PrimitiveType.Cylinder, whiteFlag.transform, "Pole", new Vector3(0f, 0.85f, 0f), new Vector3(0.07f, 0.90f, 0.07f), boxHelmetMat);
                    CreateMeshPart(NyangrakMeshFactory.GetWavyFlagMesh(), whiteFlag.transform, "WavyFlagCloth", new Vector3(0.03f, 1.48f, 0f), Quaternion.identity, Vector3.one * 1.35f, eyeWhiteMat);
                    break;
                }

                case CatAccessoryStyle.BoxHelmetAlly:
                {
                    CreateWorldPrim(PrimitiveType.Cube, "BoxHelmet", faceDetails.transform, boxHelmetMat, BindToWorld(new Vector3(0f, 0.246f, 0.165f)), BaseRot, new Vector3(0.115f * s, 0.105f * s, 0.125f * s));
                    CreateWorldPrim(PrimitiveType.Cube, "EyeSlit", faceDetails.transform, darkMat, BindToWorld(new Vector3(0f, 0.242f, 0.229f)), BaseRot, new Vector3(0.078f * s, 0.022f * s, 0.006f * s));
                    Material glowEye = GetMat("AllyGlowEye", new Color(1f, 0.9f, 0.25f), 0f, 0.9f, new Color(2.4f, 1.9f, 0.2f));
                    CreateWorldPrim(PrimitiveType.Sphere, "GlowEyeL", faceDetails.transform, glowEye, BindToWorld(new Vector3(-0.020f, 0.242f, 0.232f)), BaseRot, Vector3.one * (0.012f * s));
                    CreateWorldPrim(PrimitiveType.Sphere, "GlowEyeR", faceDetails.transform, glowEye, BindToWorld(new Vector3(0.020f, 0.242f, 0.232f)), BaseRot, Vector3.one * (0.012f * s));
                    BuildNeckRing(scarfMat, null, 0.028f, 0f);
                    break;
                }
            }

            // Give any boss (including Mid-Boss Kami) a Phase-2 FuryAura if not already created
            if (isBoss && furyAura == null)
            {
                Material auraMat = GetMat("BossFuryAura", new Color(1f, 0.16f, 0.08f, 0.6f), 0f, 0.9f, new Color(3.0f, 0.35f, 0.1f));
                furyAura = CreatePrimitivePart(PrimitiveType.Cylinder, root.transform, "FuryAura", new Vector3(0f, 0.06f, 0f), new Vector3(2.5f, 0.05f, 2.5f), auraMat);
            }

            // Stun Stars ring above bipedal cat head
            GameObject stunStars = new GameObject("StunStars");
            stunStars.transform.SetParent(root.transform, false);
            stunStars.transform.localPosition = new Vector3(0f, isBoss ? 2.55f : 1.78f, 0.08f);
            Material starMat = GetMat("StunStarYellow", new Color(1f, 0.92f, 0.15f), 0f, 0.9f, new Color(2.2f, 1.9f, 0.15f));
            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f * Mathf.Deg2Rad;
                CreatePrimitivePart(PrimitiveType.Sphere, stunStars.transform, $"Star_{i}", new Vector3(Mathf.Cos(angle) * (isBoss ? 0.55f : 0.35f), 0f, Mathf.Sin(angle) * (isBoss ? 0.55f : 0.35f)), Vector3.one * (isBoss ? 0.16f : 0.11f), starMat);
            }

            if (pollockWeapon != null) pollockWeapon.SetActive(false);
            if (whiteFlag != null) whiteFlag.SetActive(false);
            if (stunStars != null) stunStars.SetActive(false);
            if (furyAura != null) furyAura.SetActive(false);

            CatProceduralAnimator anim = root.AddComponent<CatProceduralAnimator>();
            anim.bodyRoot = bodyRoot.transform;
            anim.hips = hipsObj.transform;
            anim.torso = torsoObj.transform;
            anim.head = headPivot.transform;
            anim.jaw = jaw;
            anim.earLeft = earL;
            anim.earRight = earR;
            anim.leftArm = armLUpper.transform;
            anim.leftForearm = armLForearm.transform;
            anim.rightArm = armRUpper.transform;
            anim.rightForearm = armRForearm.transform;
            anim.leftLeg = legLThigh.transform;
            anim.leftShin = legLShin.transform;
            anim.rightLeg = legRThigh.transform;
            anim.rightShin = legRShin.transform;
            anim.tail = tailSegs[0];
            anim.tailSegments = tailSegs;
            anim.mouthPoint = mouthPoint.transform;
            anim.pollockWeaponVisual = pollockWeapon;
            anim.whiteFlagVisual = whiteFlag;
            anim.stunStarsVisual = stunStars;
            anim.furyAuraVisual = furyAura;
            anim.unityAnimator = unityAnim;
            anim.isSkinnedKittyRig = true;

            // Add StrayGodHand-style fluffy instanced shell fur across head + sculpted bipedal body!
            root.AddComponent<CatFurShells>();

            return root;
        }

        private static GameObject CreateWorldPrim(PrimitiveType type, string name, Transform parent, Material mat, Vector3 worldPos, Quaternion worldRot, Vector3 worldScale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.transform.SetParent(parent, true);
            go.transform.position = worldPos;
            go.transform.rotation = worldRot;
            SetWorldScale(go.transform, worldScale);
            return go;
        }

        private static void AttachCollarAndBell(Transform neckParent, Mesh collarMesh, Material collarMat, Material bellMat, Vector3 worldCenter, Quaternion worldRot, float scale, Vector3 bellPos, float bellRadius = 0.017f)
        {
            if (collarMesh != null)
            {
                GameObject collar = new GameObject("Collar");
                collar.AddComponent<MeshFilter>().sharedMesh = collarMesh;
                MeshRenderer mr = collar.AddComponent<MeshRenderer>();
                mr.sharedMaterial = collarMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                collar.transform.SetParent(neckParent, true);
                collar.transform.position = worldCenter;
                collar.transform.rotation = worldRot;
                SetWorldScale(collar.transform, Vector3.one * scale);
            }
            CreateWorldPrim(PrimitiveType.Sphere, "Bell", neckParent, bellMat, bellPos, Quaternion.identity, Vector3.one * (bellRadius * scale));
        }

        private static void BuildCatEye(Transform head, string name, Vector3 pos, Material whiteMat, Material irisMat, Material darkMat)
        {
            GameObject eye = new GameObject(name);
            eye.transform.SetParent(head, false);
            eye.transform.localPosition = pos;
            CreatePrimitivePart(PrimitiveType.Sphere, eye.transform, "Sclera", Vector3.zero, new Vector3(0.15f, 0.15f, 0.09f), whiteMat);
            CreatePrimitivePart(PrimitiveType.Sphere, eye.transform, "Iris", new Vector3(0f, 0f, 0.032f), new Vector3(0.105f, 0.12f, 0.055f), irisMat);
            CreatePrimitivePart(PrimitiveType.Sphere, eye.transform, "Pupil", new Vector3(0f, 0f, 0.052f), new Vector3(0.042f, 0.10f, 0.04f), darkMat);
            CreatePrimitivePart(PrimitiveType.Sphere, eye.transform, "Catchlight", new Vector3(0.028f, 0.032f, 0.068f), Vector3.one * 0.028f, whiteMat);
        }

        private static GameObject CreatePrimitivePart(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        // ==================== UI BUILDER ====================
        private static void BuildUICanvas(float finalBossMaxHP)
        {
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<InputSystemUIInputModule>();

            GameObject canvasObj = new GameObject("--- UI CANVAS ---");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();

            Font krFont = FontHelper.GetKoreanFont();

            HUDController hud = canvasObj.AddComponent<HUDController>();
            SimpleShopUI shopUI = canvasObj.AddComponent<SimpleShopUI>();
            TitleAndEndingUI titleEndingUI = canvasObj.AddComponent<TitleAndEndingUI>();

            // 1. IN-GAME HUD ROOT
            GameObject hudRoot = CreateUIObject("HUD_Root", canvasObj.transform);
            StretchFull(hudRoot.GetComponent<RectTransform>());
            hud.hudRoot = hudRoot;

            GameObject statusBox = CreatePanel(hudRoot.transform, "StatusPanel", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -24f), new Vector2(420f, 168f), new Color(0.08f, 0.08f, 0.12f, 0.78f));
            CreateLabel(statusBox.transform, "CharTitle", "나비 (골목 도전자)", krFont, 22, FontStyle.Bold, new Color(1f, 0.85f, 0.4f), TextAnchor.MiddleLeft, new Vector2(18f, -14f), new Vector2(360f, 30f));

            hud.hpFill = CreateBar(statusBox.transform, "HPBar", new Vector2(18f, -52f), new Vector2(380f, 28f), new Color(0.92f, 0.24f, 0.24f), out hud.hpText, krFont, "HP 100 / 100");
            hud.staminaFill = CreateBar(statusBox.transform, "StaminaBar", new Vector2(18f, -88f), new Vector2(380f, 22f), new Color(0.24f, 0.78f, 0.96f), out hud.staminaText, krFont, "SP 100 / 100");
            hud.bottleCapText = CreateLabel(statusBox.transform, "BottleCapText", "병뚜껑: 0개", krFont, 22, FontStyle.Bold, new Color(1f, 0.88f, 0.25f), TextAnchor.MiddleLeft, new Vector2(18f, -124f), new Vector2(380f, 32f));

            GameObject skillBar = CreatePanel(hudRoot.transform, "SkillBar", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28f, 24f), new Vector2(610f, 128f), new Color(0.08f, 0.08f, 0.12f, 0.78f));

            CreateSkillSlot(skillBar.transform, "Skill_Q", KeyLabel("SkillFlurry", NyangrakGameplayRules.KeyLabelFlurry), "냥냥난무", new Color(0.95f, 0.55f, 0.15f), new Vector2(18f, 16f), krFont, out hud.qCooldownOverlay, out hud.qCooldownText);
            CreateSkillSlot(skillBar.transform, "Skill_E", KeyLabel("SkillLaser", NyangrakGameplayRules.KeyLabelLaser), "레이저", new Color(0.92f, 0.2f, 0.25f), new Vector2(130f, 16f), krFont, out hud.eCooldownOverlay, out hud.eCooldownText);
            CreateSkillSlot(skillBar.transform, "Skill_R", KeyLabel("SkillSlam", NyangrakGameplayRules.KeyLabelSlam), "배치기", new Color(0.2f, 0.65f, 0.95f), new Vector2(242f, 16f), krFont, out hud.rCooldownOverlay, out hud.rCooldownText);

            GameObject fSlot = CreatePanel(skillBar.transform, "Skill_F", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(354f, 16f), new Vector2(124f, 96f), new Color(0.18f, 0.12f, 0.24f, 0.95f));
            GameObject fGlowObj = CreateUIObject("FReadyGlow", fSlot.transform);
            StretchFull(fGlowObj.GetComponent<RectTransform>());
            hud.fReadyGlow = fGlowObj.AddComponent<Image>();
            hud.fReadyGlow.sprite = _whiteSprite;
            hud.fReadyGlow.color = new Color(1f, 0.85f, 0.15f, 0.35f);
            hud.fReadyGlow.enabled = false;

            GameObject fFillObj = CreateUIObject("FGaugeFill", fSlot.transform);
            StretchFull(fFillObj.GetComponent<RectTransform>());
            hud.fGaugeFill = fFillObj.AddComponent<Image>();
            hud.fGaugeFill.sprite = _whiteSprite;
            hud.fGaugeFill.type = Image.Type.Filled;
            hud.fGaugeFill.fillMethod = Image.FillMethod.Vertical;
            hud.fGaugeFill.fillOrigin = (int)Image.OriginVertical.Bottom;
            hud.fGaugeFill.fillAmount = 0f;
            hud.fGaugeFill.color = new Color(1f, 0.55f, 0.1f, 0.85f);

            hud.fGaugeText = CreateCenteredText(fSlot.transform, "FGaugeText", $"[{KeyLabel("SkillUltimate", NyangrakGameplayRules.KeyLabelUltimate)}] 냥떼습격\n0%", krFont, 18, FontStyle.Bold, Color.white);

            GameObject tunaSlot = CreatePanel(skillBar.transform, "Item_Tuna", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(490f, 16f), new Vector2(104f, 96f), new Color(0.12f, 0.32f, 0.45f, 0.92f));
            hud.tunaCanText = CreateCenteredText(tunaSlot.transform, "TunaText", $"[{KeyLabel("UseTuna", NyangrakGameplayRules.KeyLabelTuna)}] 참치캔\nx1", krFont, 18, FontStyle.Bold, new Color(0.75f, 1f, 0.85f));

            GameObject bossRoot = CreatePanel(hudRoot.transform, "BossHPBar", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(760f, 92f), new Color(0.14f, 0.05f, 0.08f, 0.88f));
            hud.bossBarRoot = bossRoot;
            hud.bossNameText = CreateLabel(bossRoot.transform, "BossName", "최종 보스 '뚱호'", krFont, 24, FontStyle.Bold, new Color(1f, 0.78f, 0.32f), TextAnchor.MiddleLeft, new Vector2(20f, -8f), new Vector2(360f, 34f));
            hud.bossPhaseText = CreateLabel(bossRoot.transform, "BossPhase", "", krFont, 20, FontStyle.Bold, new Color(1f, 0.25f, 0.2f), TextAnchor.MiddleRight, new Vector2(380f, -8f), new Vector2(360f, 34f));
            int bossMaxHpText = Mathf.Max(1, Mathf.RoundToInt(finalBossMaxHP));
            hud.bossHpFill = CreateBar(bossRoot.transform, "BossFill", new Vector2(20f, -48f), new Vector2(720f, 30f), new Color(0.92f, 0.16f, 0.16f), out hud.bossHpText, krFont, $"{bossMaxHpText} / {bossMaxHpText}");
            bossRoot.SetActive(false);

            GameObject bannerRoot = CreatePanel(hudRoot.transform, "BannerPanel", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -132f), new Vector2(920f, 58f), new Color(0.06f, 0.06f, 0.10f, 0.84f));
            hud.bannerRoot = bannerRoot;
            hud.bannerText = CreateCenteredText(bannerRoot.transform, "BannerText", "", krFont, 24, FontStyle.Bold, new Color(1f, 0.92f, 0.45f));
            bannerRoot.SetActive(false);

            GameObject interactRoot = CreatePanel(hudRoot.transform, "InteractPrompt", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 165f), new Vector2(460f, 54f), new Color(0.08f, 0.12f, 0.18f, 0.88f));
            hud.interactPromptRoot = interactRoot;
            hud.interactPromptText = CreateCenteredText(interactRoot.transform, "InteractText", $"[{KeyLabel("Interact", NyangrakGameplayRules.KeyLabelShop)}] 양말이 간이 암시장 열기", krFont, 22, FontStyle.Bold, new Color(0.45f, 1f, 0.85f));
            interactRoot.SetActive(false);

            // 레거시 평면 패널들은 이름 문자열 탐색 대신 직접 참조로 숨긴다.
            hud.SetLegacyPanelRoots(new[] { statusBox, skillBar, bossRoot, bannerRoot, interactRoot });

            // 2. SIMPLE SHOP POPUP UI
            GameObject shopPanel = CreatePanel(canvasObj.transform, "ShopPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 540f), new Color(0.10f, 0.09f, 0.14f, 0.95f));
            shopUI.shopPanel = shopPanel;

            // 상점 UI에 ShopCatalog.asset을 직렬화 참조로 주입한다. (런타임 자동 로드의 보조 안전장치)
            ShopCatalogAsset shopCatalog = AssetDatabase.LoadAssetAtPath<ShopCatalogAsset>(ShopCatalogAssetPath);
            if (shopCatalog != null)
            {
                SerializedObject shopSerialized = new SerializedObject(shopUI);
                SerializedProperty catalogProp = shopSerialized.FindProperty("catalogAsset");
                if (catalogProp != null)
                {
                    catalogProp.objectReferenceValue = shopCatalog;
                    shopSerialized.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            else
            {
                Debug.LogWarning("[NyangrakSceneBuilder] ShopCatalog.asset을 찾지 못했습니다. 상점 UI는 런타임 기본값으로 동작합니다.");
            }

            CreateLabel(shopPanel.transform, "ShopTitle", "양말이의 간이 암시장", krFont, 34, FontStyle.Bold, new Color(1f, 0.78f, 0.25f), TextAnchor.MiddleCenter, new Vector2(20f, -24f), new Vector2(640f, 48f));
            shopUI.bottleCapBalanceText = CreateLabel(shopPanel.transform, "ShopCaps", "보유 병뚜껑: 0개", krFont, 24, FontStyle.Bold, new Color(1f, 0.9f, 0.4f), TextAnchor.MiddleCenter, new Vector2(20f, -80f), new Vector2(640f, 36f));

            shopUI.pollockButton = CreateButton(shopPanel.transform, "Btn_Pollock", new Vector2(0f, 92f), new Vector2(580f, 88f), new Color(0.75f, 0.45f, 0.15f), krFont,
                $"북어포 몽둥이 장착 (병뚜껑 {NyangrakGameplayRules.DefaultPollockPrice}개)\n평타 데미지 +{NyangrakGameplayRules.DefaultPollockDamageBonusPercent}% & 사거리 증가", 21, out shopUI.pollockButtonText);
            shopUI.allyButton = CreateButton(shopPanel.transform, "Btn_Ally", new Vector2(0f, -12f), new Vector2(580f, 88f), new Color(0.25f, 0.52f, 0.78f), krFont,
                $"부하 고양이 영입 (병뚜껑 {NyangrakGameplayRules.DefaultAllyPrice}개)\n냥떼 습격 소환 수 +1 (현재 2/{GameManager.MaxAllyCount})", 21, out shopUI.allyButtonText);
            shopUI.tunaButton = CreateButton(shopPanel.transform, "Btn_Tuna", new Vector2(0f, -116f), new Vector2(580f, 88f), new Color(0.20f, 0.65f, 0.42f), krFont,
                $"참치캔 구매 (병뚜껑 {NyangrakGameplayRules.DefaultTunaPrice}개)\n[{KeyLabel("UseTuna", NyangrakGameplayRules.KeyLabelTuna)}]키 사용 시 체력 {NyangrakGameplayRules.DefaultTunaHealPercent}% 즉시 회복", 21, out shopUI.tunaButtonText);
            shopUI.closeButton = CreateButton(shopPanel.transform, "Btn_CloseShop", new Vector2(0f, -212f), new Vector2(260f, 54f), new Color(0.42f, 0.22f, 0.26f), krFont,
                $"닫기 [{KeyLabel("Interact", NyangrakGameplayRules.KeyLabelShop)} / ESC]", 20, out _);
            shopPanel.SetActive(false);

            // 3. TITLE SCREEN PANEL
            GameObject titlePanel = CreatePanel(canvasObj.transform, "TitlePanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f), new Color(0.06f, 0.04f, 0.09f, 0.62f));
            StretchFull(titlePanel.GetComponent<RectTransform>());
            titleEndingUI.titlePanel = titlePanel;

            GameObject titleCard = CreatePanel(titlePanel.transform, "TitleCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860f, 640f), new Color(0.11f, 0.08f, 0.14f, 0.90f));
            CreateLabel(titleCard.transform, "GameTitle", "냥락 (Nyangrak)", krFont, 64, FontStyle.Bold, new Color(1f, 0.72f, 0.2f), TextAnchor.MiddleCenter, new Vector2(30f, -45f), new Vector2(800f, 82f));
            CreateLabel(titleCard.transform, "SubTitle", "실외기 뒷골목 — 골목대장 쟁탈전", krFont, 28, FontStyle.Bold, new Color(1f, 0.92f, 0.8f), TextAnchor.MiddleCenter, new Vector2(30f, -130f), new Vector2(800f, 44f));

            string jumpLabel = KeyLabel("Jump", NyangrakGameplayRules.KeyLabelJump);
            string dodgeLabel = KeyLabel("Dodge", NyangrakGameplayRules.KeyLabelDodge);
            string flurryLabel = KeyLabel("SkillFlurry", NyangrakGameplayRules.KeyLabelFlurry);
            string laserLabel = KeyLabel("SkillLaser", NyangrakGameplayRules.KeyLabelLaser);
            string slamLabel = KeyLabel("SkillSlam", NyangrakGameplayRules.KeyLabelSlam);
            string ultimateLabel = KeyLabel("SkillUltimate", NyangrakGameplayRules.KeyLabelUltimate);
            string shopLabel = KeyLabel("Interact", NyangrakGameplayRules.KeyLabelShop);
            string tunaLabel = KeyLabel("UseTuna", NyangrakGameplayRules.KeyLabelTuna);

            string controlsGuide =
                "조작 안내\n" +
                "WASD : 이동  |  마우스 : 시점 회전  |  " + jumpLabel + " : 점프  |  " + dodgeLabel + " : 회피\n" +
                "좌클릭 : 냥냥펀치 (4연타 쿵푸)  |  " + shopLabel + " : 양말이 암시장  |  " + tunaLabel + " : 참치캔 회복\n" +
                flurryLabel + " : 냥냥난무 (5연타)  |  " + laserLabel + " : 레이저 하악질  |  " + slamLabel + " : 배치기 (넉백+기절)\n" +
                ultimateLabel + " : 필살기 '냥떼 습격' (타격으로 " + NyangrakGameplayRules.MaxFGauge + "% 충전 시 부하 고양이 돌격!)";
            CreateLabel(titleCard.transform, "ControlsInfo", controlsGuide, krFont, 21, FontStyle.Normal, new Color(0.86f, 0.90f, 0.96f), TextAnchor.MiddleCenter, new Vector2(40f, -210f), new Vector2(780f, 200f));

            titleEndingUI.startButton = CreateButton(titleCard.transform, "Btn_StartGame", new Vector2(0f, -195f), new Vector2(360f, 84f), new Color(0.95f, 0.48f, 0.12f), krFont, "게임 시작!", 32, out _);

            // 4. VICTORY SCREEN PANEL
            GameObject victoryPanel = CreatePanel(canvasObj.transform, "VictoryPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f), new Color(0.08f, 0.05f, 0.03f, 0.78f));
            StretchFull(victoryPanel.GetComponent<RectTransform>());
            titleEndingUI.victoryPanel = victoryPanel;

            GameObject victoryCard = CreatePanel(victoryPanel.transform, "VictoryCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780f, 480f), new Color(0.14f, 0.10f, 0.06f, 0.95f));
            CreateLabel(victoryCard.transform, "VictoryTitle", "새로운 골목대장 등극!", krFont, 50, FontStyle.Bold, new Color(1f, 0.84f, 0.2f), TextAnchor.MiddleCenter, new Vector2(20f, -55f), new Vector2(740f, 72f));
            CreateLabel(victoryCard.transform, "VictorySub", "뚱호가 백기를 들고 항복했습니다! 실외기 뒷골목은 이제 나비의 것!", krFont, 22, FontStyle.Normal, Color.white, TextAnchor.MiddleCenter, new Vector2(20f, -140f), new Vector2(740f, 48f));
            titleEndingUI.victoryStatsText = CreateLabel(victoryCard.transform, "VictoryStats", "", krFont, 22, FontStyle.Bold, new Color(0.8f, 0.96f, 0.85f), TextAnchor.MiddleCenter, new Vector2(20f, -210f), new Vector2(740f, 95f));
            titleEndingUI.victoryRestartButton = CreateButton(victoryCard.transform, "Btn_VictoryRestart", new Vector2(0f, -155f), new Vector2(300f, 74f), new Color(0.95f, 0.52f, 0.14f), krFont, "다시 플레이", 28, out _);
            victoryPanel.SetActive(false);

            // 5. GAME OVER SCREEN PANEL
            GameObject gameOverPanel = CreatePanel(canvasObj.transform, "GameOverPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f), new Color(0.10f, 0.02f, 0.03f, 0.82f));
            StretchFull(gameOverPanel.GetComponent<RectTransform>());
            titleEndingUI.gameOverPanel = gameOverPanel;

            GameObject goCard = CreatePanel(gameOverPanel.transform, "GameOverCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(720f, 420f), new Color(0.15f, 0.06f, 0.08f, 0.95f));
            CreateLabel(goCard.transform, "GameOverTitle", "골목에서 쫓겨났다...", krFont, 48, FontStyle.Bold, new Color(1f, 0.32f, 0.28f), TextAnchor.MiddleCenter, new Vector2(20f, -65f), new Vector2(680f, 68f));
            CreateLabel(goCard.transform, "GameOverSub", "양말이 암시장에서 북어포와 참치캔을 챙겨 다시 도전해보자!", krFont, 22, FontStyle.Normal, new Color(0.92f, 0.85f, 0.85f), TextAnchor.MiddleCenter, new Vector2(20f, -155f), new Vector2(680f, 52f));
            titleEndingUI.gameOverRestartButton = CreateButton(goCard.transform, "Btn_GameOverRestart", new Vector2(0f, -125f), new Vector2(300f, 74f), new Color(0.85f, 0.22f, 0.24f), krFont, "다시 도전", 28, out _);
            gameOverPanel.SetActive(false);
        }

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size, Color bgColor)
        {
            GameObject go = CreateUIObject(name, parent);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            Image img = go.AddComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = bgColor;
            return go;
        }

        private static Text CreateLabel(Transform parent, string name, string text, Font font, int fontSize, FontStyle style, Color color, TextAnchor align, Vector2 topLeftPos, Vector2 size)
        {
            GameObject go = CreateUIObject(name, parent);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = topLeftPos;
            rt.sizeDelta = size;
            Text t = go.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            // Labels are display-only; never let a wide stats block swallow button clicks.
            t.raycastTarget = false;
            return t;
        }

        private static Text CreateCenteredText(Transform parent, string name, string text, Font font, int fontSize, FontStyle style, Color color)
        {
            GameObject go = CreateUIObject(name, parent);
            StretchFull(go.GetComponent<RectTransform>());
            Text t = go.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static Image CreateBar(Transform parent, string name, Vector2 topLeftPos, Vector2 size, Color fillColor, out Text valueText, Font font, string initialText)
        {
            GameObject bg = CreatePanel(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), topLeftPos, size, new Color(0.18f, 0.18f, 0.22f, 0.95f));
            GameObject fillObj = CreateUIObject("Fill", bg.transform);
            StretchFull(fillObj.GetComponent<RectTransform>());
            Image fill = fillObj.AddComponent<Image>();
            fill.sprite = _whiteSprite;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 1f;
            fill.color = fillColor;

            valueText = CreateCenteredText(bg.transform, "ValueText", initialText, font, 16, FontStyle.Bold, Color.white);
            return fill;
        }

        private static void CreateSkillSlot(Transform parent, string name, string keyLabel, string skillName, Color accent, Vector2 bottomLeftPos, Font font, out Image cdOverlay, out Text cdText)
        {
            GameObject slot = CreatePanel(parent, name, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), bottomLeftPos, new Vector2(98f, 96f), accent * 0.65f + new Color(0f, 0f, 0f, 0.92f));
            CreateCenteredText(slot.transform, "Label", $"[{keyLabel}]\n{skillName}", font, 18, FontStyle.Bold, Color.white);

            GameObject overlayObj = CreateUIObject("CooldownOverlay", slot.transform);
            StretchFull(overlayObj.GetComponent<RectTransform>());
            cdOverlay = overlayObj.AddComponent<Image>();
            cdOverlay.sprite = _whiteSprite;
            cdOverlay.type = Image.Type.Filled;
            cdOverlay.fillMethod = Image.FillMethod.Vertical;
            cdOverlay.fillOrigin = (int)Image.OriginVertical.Bottom;
            cdOverlay.fillAmount = 0f;
            cdOverlay.color = new Color(0f, 0f, 0f, 0.72f);

            cdText = CreateCenteredText(slot.transform, "CooldownText", "", font, 24, FontStyle.Bold, new Color(1f, 0.95f, 0.4f));
        }

        private static Button CreateButton(Transform parent, string name, Vector2 centerPos, Vector2 size, Color color, Font font, string label, int fontSize, out Text labelText)
        {
            GameObject go = CreatePanel(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), centerPos, size, color);
            Button btn = go.AddComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.75f);
            btn.colors = cb;

            labelText = CreateCenteredText(go.transform, "Text", label, font, fontSize, FontStyle.Bold, Color.white);
            return btn;
        }

        private static void RegisterSceneInBuildSettings(string scenePath)
        {
            // 기존에 등록된 다른 씬을 보존하면서, 대상 씬을 index 0(활성)으로 보장한다.
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(scene => scene.path == scenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        [MenuItem("Nyangrak/Capture Showcase Views")]
        public static void CaptureShowcaseViews()
        {
            Directory.CreateDirectory("Screenshots");
            GameObject camObj = new GameObject("TempShowcaseCam");
            Camera cam = camObj.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 55f;
            UniversalAdditionalCameraData data = camObj.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            try
            {
                cam.farClipPlane = 240f;
                RenderShot(cam, new Vector3(0f, 2.6f, -2.8f), new Vector3(0f, 1.5f, 12f), "Screenshots/06_zone1_final.png");
                RenderShot(cam, new Vector3(23.5f, 3.8f, 29.0f), new Vector3(36.0f, 2.4f, 38.5f), "Screenshots/07_zone3_parkour.png");
                RenderShot(cam, new Vector3(43.0f, 3.2f, 21.0f), new Vector3(43.0f, 2.0f, 3.0f), "Screenshots/08_zone4_alley.png");
                RenderShot(cam, new Vector3(63.5f, 4.2f, 3.0f), new Vector3(81.0f, 2.4f, 3.0f), "Screenshots/09_zone5_boss_arena.png");
            }
            finally
            {
                Object.DestroyImmediate(camObj);
            }
            Debug.Log("[NyangrakSceneBuilder] Captured all 4 showcase screenshots!");
        }

        private static void RenderShot(Camera cam, Vector3 pos, Vector3 lookTarget, string path)
        {
            cam.transform.position = pos;
            cam.transform.LookAt(lookTarget);

            int w = 1280, h = 720;
            RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            cam.Render();

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();

            cam.targetTexture = null;
            RenderTexture.active = prev;
            rt.Release();
            Object.DestroyImmediate(rt);

            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
#endif
