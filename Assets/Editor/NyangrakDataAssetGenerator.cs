#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Nyangrak;

namespace Nyangrak.EditorTools
{
    /// <summary>
    /// Nyangrak 데이터 에셋 생성기. Assets/Resources/Data 아래 4개의 ScriptableObject을 보증한다.
    /// - ShopCatalog.asset / CampaignBalance.asset : 씬 빌더·상점 UI의 하드코딩을 이전한 단일 진실원.
    ///   (이미 존재하면 디자이너 수정을 보존하고, forceOverwrite 또는 배열이 비어 있을 때만 재기록)
    /// - AudioLibrary.asset / VfxTextureCatalog.asset : Resources 폴더를 스캔해 AudioClip/Texture2D
    ///   직접 참조를 매번 재구성한다. (새 SFX/VFX 파일 자동 반영)
    /// </summary>
    public static class NyangrakDataAssetGenerator
    {
        private const string ResourcesRoot = "Assets/Resources";
        private const int OutpostMarketZoneThreshold = 4;
        private const float TunaRecommendHpRatio = 0.80f;
        private const float HighHpColorRatio = 0.60f;
        private const float MidHpColorRatio = 0.30f;

        private static readonly string DataFolder = ResourcesRoot + "/Data";
        private static readonly string SfxFolder = ResourcesRoot + "/" + NyangrakResourcePaths.SfxPrefix.TrimEnd('/');
        private static readonly string VfxKenneyFolder = ResourcesRoot + "/" + NyangrakResourcePaths.VfxKenneyPrefix.TrimEnd('/');
        private static readonly string VfxMaterialsFolder = DataFolder + "/VfxMaterials";
        private static readonly Regex TrailingIndexSuffix = new Regex(@"_[0-9]+$", RegexOptions.Compiled);

        [MenuItem("Nyangrak/Generate Data Assets")]
        public static void GenerateAllDataAssetsMenu()
        {
            EnsureAllDataAssets(false);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[NyangrakDataAssetGenerator] 데이터 에셋 생성/갱신 완료: " + DataFolder);
        }

        /// <summary>
        /// 4개 데이터 에셋을 모두 보증한다. 씬 빌더가 씬 생성 직전에 호출한다.
        /// </summary>
        public static void EnsureAllDataAssets(bool forceOverwrite = false)
        {
            EnsureDataFolder();
            EnsureShopCatalog(forceOverwrite);
            EnsureCampaignBalance(forceOverwrite);
            EnsureAudioLibrary();
            EnsureVfxTextureCatalog();
            AssetDatabase.SaveAssets();
        }

        private static void EnsureDataFolder()
        {
            if (!AssetDatabase.IsValidFolder(ResourcesRoot))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }
            if (!AssetDatabase.IsValidFolder(DataFolder))
            {
                AssetDatabase.CreateFolder(ResourcesRoot, "Data");
            }
        }

        private static T LoadOrCreateAsset<T>(string resourcesPath, out bool created) where T : ScriptableObject
        {
            string assetPath = ResourcesRoot + "/" + resourcesPath + ".asset";
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            created = asset == null;
            if (created)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, assetPath);
                Debug.Log("[NyangrakDataAssetGenerator] 새 데이터 에셋 생성: " + assetPath);
            }
            return asset;
        }

        // ──────────────────────────────────────────────
        // 1. ShopCatalog.asset
        // ──────────────────────────────────────────────

        private static void EnsureShopCatalog(bool forceOverwrite)
        {
            ShopCatalogAsset catalog = LoadOrCreateAsset<ShopCatalogAsset>(NyangrakResourcePaths.ShopCatalogAssetPath, out bool created);
            bool needsPopulate = forceOverwrite || created || catalog.items == null || catalog.items.Length == 0;
            if (!needsPopulate) return;

            catalog.shopTitle = "양말이의 뒷골목 암시장";
            catalog.merchantName = "암거래상 양말이";
            catalog.merchantPortraitKey = NyangrakResourcePaths.PortraitShopYangmal;
            catalog.outpostMarketZoneThreshold = OutpostMarketZoneThreshold;
            catalog.tunaRecommendHpRatio = TunaRecommendHpRatio;
            catalog.highHpColorRatio = HighHpColorRatio;
            catalog.midHpColorRatio = MidHpColorRatio;
            catalog.greetingDialogue = "어이 나비, 오늘 물건 기가 막히다냥~ 골라봐라냥!";
            catalog.items = BuildDefaultShopItems();

            EditorUtility.SetDirty(catalog);
            Debug.Log("[NyangrakDataAssetGenerator] ShopCatalog.asset 기본 상점 데이터를 기록했습니다.");
        }

        private static ShopItemDefinition[] BuildDefaultShopItems()
        {
            return new[]
            {
                new ShopItemDefinition
                {
                    id = ShopItemId.PollockWeapon,
                    objectName = "Item_Pollock",
                    iconName = "icon_pollock",
                    accentColor = NyangrakUIKit.StreetOrange,
                    categoryTagTemplate = "WEAPON · 1회 한정",
                    displayName = "북어포 몽둥이",
                    price = NyangrakGameplayRules.DefaultPollockPrice,
                    defaultPerkTemplate = "평타 데미지 +{pollockBonus}% · 공격 사거리 증가",
                    defaultHintTemplate = "단 1회 구매로 영구 장착"
                },
                new ShopItemDefinition
                {
                    id = ShopItemId.AllyCat,
                    objectName = "Item_Ally",
                    iconName = "icon_swarm",
                    accentColor = NyangrakUIKit.NeonCyan,
                    categoryTagTemplate = "SQUAD · 냥떼 습격 [{ultimate}]",
                    displayName = "부하 고양이 영입",
                    price = NyangrakGameplayRules.DefaultAllyPrice,
                    defaultPerkTemplate = "냥떼 습격 소환 수 +1 · 최대 {maxAllies}마리",
                    defaultHintTemplate = "현재 냥떼 인원수만큼 슬롯이 채워진다"
                },
                new ShopItemDefinition
                {
                    id = ShopItemId.TunaCan,
                    objectName = "Item_Tuna",
                    iconName = "icon_tuna",
                    accentColor = NyangrakUIKit.JadeMint,
                    categoryTagTemplate = "SUPPLY · 전투 중 [{tuna}] 회복",
                    displayName = "참치캔",
                    price = NyangrakGameplayRules.DefaultTunaPrice,
                    defaultPerkTemplate = "체력 {tunaHeal}% 즉시 회복",
                    defaultHintTemplate = "전투 중 [{tuna}]키로 즉시 사용 · 최대 체력의 {tunaHeal}% 회복"
                }
            };
        }

        // ──────────────────────────────────────────────
        // 2. CampaignBalance.asset
        // ──────────────────────────────────────────────

        private static void EnsureCampaignBalance(bool forceOverwrite)
        {
            CampaignBalanceAsset balance = LoadOrCreateAsset<CampaignBalanceAsset>(NyangrakResourcePaths.CampaignBalanceAssetPath, out bool created);
            if (!(forceOverwrite || created)) return;

            balance.totalZones = NyangrakGameplayRules.DefaultTotalZones;
            balance.bonusCapValueSmall = 10;
            balance.bonusCapValueLarge = 15;
            balance.defaultCapTemplateValue = 10;
            balance.zone1 = BuildZone1Spec();
            balance.zone3 = BuildZone3Spec();
            balance.zone4 = BuildZone4Spec();
            balance.miniBossKami = BuildMiniBossKamiSpec();
            balance.finalBossDtungho = BuildFinalBossSpec();
            balance.finalBossPhase2Summons = BuildPhase2SummonSpecs();

            EditorUtility.SetDirty(balance);
            Debug.Log("[NyangrakDataAssetGenerator] CampaignBalance.asset 캠페인 밸런스를 기록했습니다.");
        }

        private static EnemyUnitSpec Enemy(
            string unitName, string furStyle, Vector3 pos, float yaw,
            float scale, float maxHp, float damage, float speed, int caps,
            bool isElite = false, string title = "")
        {
            return new EnemyUnitSpec
            {
                unitName = unitName,
                enemyTitle = title,
                isElite = isElite,
                furStyle = furStyle,
                spawnPosition = pos,
                yaw = yaw,
                scale = scale,
                maxHp = maxHp,
                damage = damage,
                speed = speed,
                bottleCapDrop = caps
            };
        }

        private static ZoneEncounterSpec BuildZone1Spec()
        {
            return new ZoneEncounterSpec
            {
                zoneNumber = 1,
                zoneTitle = "1구간: 골목 입구",
                objectivePrefix = "1구간 적 격파",
                startOnGameStart = true,
                lockEntranceOnStart = false,
                clearBannerMessage = "1구간 돌파!! 바리케이드가 열렸다! 2구간 양말이 암시장으로 전진하라!",
                nextZoneNumber = 2,
                nextObjectiveTitle = "2구간: 양말이 암시장",
                nextObjectiveDetail = "양말이에게 정비 후 동쪽 3구간으로 전진",
                clearHealAmount = 15f,
                nextWaveDelay = 1.6f,
                waves = new[]
                {
                    new ZoneWaveSpec
                    {
                        waveBanner = "1구간: 골목 입구 — 적대 고양이 선발대를 격파하라!",
                        enemies = new[]
                        {
                            Enemy("Z1_W1_Calico", NyangrakRigNames.FurStyleCalico, new Vector3(-2.1f, 0.02f, 9.8f), 180f, 1.02f, 85f, 10f, 3.8f, 7),
                            Enemy("Z1_W1_Black", NyangrakRigNames.FurStyleBlackScar, new Vector3(2.2f, 0.02f, 14.8f), 180f, 1.02f, 85f, 10f, 3.9f, 7),
                            Enemy("Z1_W1_Tuxedo", NyangrakRigNames.FurStyleTuxedo, new Vector3(-0.2f, 0.02f, 19.4f), 180f, 1.04f, 90f, 11f, 3.9f, 7)
                        }
                    },
                    new ZoneWaveSpec
                    {
                        waveBanner = "경보!! 골목 증원대 3마리가 몰려온다!",
                        enemies = new[]
                        {
                            Enemy("Z1_W2_Scout", NyangrakRigNames.FurStyleCalico, new Vector3(-2.6f, 0.02f, 21.8f), 180f, 0.98f, 85f, 10f, 4.8f, 7),
                            Enemy("Z1_W2_Bruiser", NyangrakRigNames.FurStyleBlackScar, new Vector3(0.0f, 0.02f, 22.4f), 180f, 1.16f, 125f, 13f, 3.6f, 8),
                            Enemy("Z1_W2_Flanker", NyangrakRigNames.FurStyleTuxedo, new Vector3(2.6f, 0.02f, 21.6f), 180f, 1.02f, 95f, 11f, 4.5f, 7)
                        }
                    }
                }
            };
        }

        private static ZoneEncounterSpec BuildZone3Spec()
        {
            return new ZoneEncounterSpec
            {
                zoneNumber = 3,
                zoneTitle = "3구간: 포장마차 난투 광장",
                objectivePrefix = "3구간 적 격파",
                startOnGameStart = false,
                lockEntranceOnStart = false,
                clearBannerMessage = "3구간 정예 부대 격파!! 남쪽 네온 야시장으로 전진하라!",
                nextZoneNumber = 4,
                nextObjectiveTitle = "4구간: 네온 야시장 골목",
                nextObjectiveDetail = "남쪽 네온 골목으로 진입해 행동대장을 격파하라!",
                clearHealAmount = 20f,
                nextWaveDelay = 1.8f,
                waves = new[]
                {
                    new ZoneWaveSpec
                    {
                        waveBanner = "3구간: 포장마차 광장 — 매복한 갱단을 쓸어버려라!",
                        enemies = new[]
                        {
                            Enemy("Z3_W1_Fast1", NyangrakRigNames.FurStyleCalico, new Vector3(29.5f, 0.02f, 37.5f), -90f, 1.00f, 95f, 12f, 4.9f, 7),
                            Enemy("Z3_W1_Fast2", NyangrakRigNames.FurStyleTuxedo, new Vector3(30.5f, 0.02f, 29.5f), -90f, 1.00f, 95f, 12f, 4.9f, 7),
                            Enemy("Z3_W1_Bruiser1", NyangrakRigNames.FurStyleBlackScar, new Vector3(39.5f, 0.02f, 36.5f), -90f, 1.15f, 135f, 14f, 3.7f, 8),
                            Enemy("Z3_W1_Bruiser2", NyangrakRigNames.FurStyleCalico, new Vector3(40.5f, 0.02f, 30.0f), -90f, 1.15f, 135f, 14f, 3.7f, 8)
                        }
                    },
                    new ZoneWaveSpec
                    {
                        waveBanner = "엘리트 '철권 턱시도'와 정예 부대가 나타났다!!",
                        enemies = new[]
                        {
                            Enemy("Z3_W2_Guard1", NyangrakRigNames.FurStyleCalico, new Vector3(45.0f, 0.02f, 37.5f), -90f, 1.04f, 105f, 13f, 4.2f, 7),
                            Enemy("Z3_W2_Guard2", NyangrakRigNames.FurStyleBlackScar, new Vector3(45.0f, 0.02f, 29.0f), -90f, 1.04f, 110f, 13f, 4.2f, 7),
                            Enemy("Z3_W2_Guard3", NyangrakRigNames.FurStyleTuxedo, new Vector3(36.0f, 0.02f, 27.8f), -90f, 1.06f, 115f, 13f, 4.3f, 7),
                            Enemy("Z3_W2_EliteCaptain", NyangrakRigNames.FurStyleTuxedo, new Vector3(44.5f, 0.02f, 33.5f), -90f, 1.34f, 250f, 17f, 4.3f, 18, true, "철권 턱시도")
                        }
                    }
                }
            };
        }

        private static ZoneEncounterSpec BuildZone4Spec()
        {
            return new ZoneEncounterSpec
            {
                zoneNumber = 4,
                zoneTitle = "4구간: 네온 야시장 골목",
                objectivePrefix = "4구간 적 격파",
                startOnGameStart = false,
                lockEntranceOnStart = false,
                clearBannerMessage = "행동대장 까미 격파!! 양말이 출장점으로 전진하라!",
                nextZoneNumber = 5,
                nextObjectiveTitle = "5구간 진입 전: 양말이 출장점",
                nextObjectiveDetail = "최종 정비 후 동쪽 뚱호의 대광장으로 진입하라!",
                clearHealAmount = 30f,
                nextWaveDelay = 2.0f,
                waves = new[]
                {
                    new ZoneWaveSpec
                    {
                        waveBanner = "4구간: 네온 야시장 — 정예 순찰대를 돌파하라!",
                        enemies = new[]
                        {
                            Enemy("Z4_W1_Patrol1", NyangrakRigNames.FurStyleCalico, new Vector3(39.5f, 0.02f, 15.5f), 0f, 1.06f, 115f, 14f, 4.6f, 8),
                            Enemy("Z4_W1_Patrol2", NyangrakRigNames.FurStyleTuxedo, new Vector3(46.5f, 0.02f, 13.0f), 0f, 1.06f, 115f, 14f, 4.6f, 8),
                            Enemy("Z4_W1_Heavy", NyangrakRigNames.FurStyleBlackScar, new Vector3(43.0f, 0.02f, 9.0f), 0f, 1.20f, 150f, 15f, 3.9f, 10)
                        }
                    },
                    // 두 번째 웨이브는 씬 빌더가 balance.miniBossKami(행동대장 까미)를 WaveData.miniBoss로 연결한다.
                    new ZoneWaveSpec
                    {
                        waveBanner = "",
                        enemies = new[]
                        {
                            Enemy("Z4_W2_Escort1", NyangrakRigNames.FurStyleCalico, new Vector3(38.5f, 0.02f, 4.0f), 0f, 1.04f, 105f, 13f, 4.3f, 8),
                            Enemy("Z4_W2_Escort2", NyangrakRigNames.FurStyleTuxedo, new Vector3(47.5f, 0.02f, 4.0f), 0f, 1.04f, 105f, 13f, 4.3f, 8)
                        }
                    }
                }
            };
        }

        private static BossUnitSpec BuildMiniBossKamiSpec()
        {
            return new BossUnitSpec
            {
                objectName = "MiniBoss_Kami",
                bossName = "행동대장 까미",
                isFinalBoss = false,
                furStyle = NyangrakRigNames.FurStyleBlackScar,
                portraitResourceName = string.Empty,
                spawnPosition = new Vector3(43.0f, 0.02f, 1.5f),
                scale = new Vector3(1.58f, 1.50f, 1.56f),
                maxHp = 420f,
                moveSpeed = 5.0f,
                chargeSpeed = 14.5f,
                punchDamage = 18f,
                punchDamagePhase2 = 24f,
                bottleCapDrop = 30,
                introBanner = "중간 보스 '행동대장 까미' 출현!! 네온 골목의 수문장!",
                phase2Banner = "행동대장 까미가 폭주했다!! 날카로운 발톱 돌진을 피하라!"
            };
        }

        private static BossUnitSpec BuildFinalBossSpec()
        {
            return new BossUnitSpec
            {
                objectName = "Boss_Dtungho",
                bossName = "골목대장 뚱호",
                isFinalBoss = true,
                furStyle = NyangrakRigNames.FurStyleBossTiger,
                portraitResourceName = NyangrakResourcePaths.PortraitBossDtungho,
                spawnPosition = new Vector3(79f, 0.02f, 3f),
                scale = new Vector3(2.05f, 1.85f, 1.98f),
                maxHp = 850f,
                moveSpeed = 4.2f,
                chargeSpeed = 13.5f,
                punchDamage = 24f,
                punchDamagePhase2 = 30f,
                bottleCapDrop = 100,
                introBanner = "최종 보스 '골목대장 뚱호' 등장!! 5구간 최후의 결전!",
                phase2Banner = "뚱호가 도핑 츄르를 빨았다!! 호위대 소환 & 광폭화!!"
            };
        }

        private static EnemyUnitSpec[] BuildPhase2SummonSpecs()
        {
            return new[]
            {
                Enemy("Z5_Boss_Summon1", NyangrakRigNames.FurStyleTuxedo, new Vector3(76f, 0.02f, 10.5f), -90f, 1.06f, 110f, 13f, 4.7f, 10),
                Enemy("Z5_Boss_Summon2", NyangrakRigNames.FurStyleBlackScar, new Vector3(76f, 0.02f, -4.5f), -90f, 1.06f, 110f, 13f, 4.7f, 10)
            };
        }

        // ──────────────────────────────────────────────
        // 3. AudioLibrary.asset (매 실행마다 재스캔)
        // ──────────────────────────────────────────────

        private static void EnsureAudioLibrary()
        {
            AudioLibraryAsset library = LoadOrCreateAsset<AudioLibraryAsset>(NyangrakResourcePaths.AudioLibraryAssetPath, out _);

            if (!AssetDatabase.IsValidFolder(SfxFolder))
            {
                Debug.LogWarning("[NyangrakDataAssetGenerator] SFX 폴더를 찾지 못했습니다: " + SfxFolder);
            }

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { SfxFolder });
            Dictionary<string, List<AudioClip>> groups = new Dictionary<string, List<AudioClip>>(StringComparer.Ordinal);

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) continue;

                string fileName = Path.GetFileNameWithoutExtension(path);
                // 끝의 _0/_1/_2/_3 같은 인덱스 접미사를 제거해 큐 ID를 만든다. (punch_2 → punch)
                string cueId = TrailingIndexSuffix.Replace(fileName, string.Empty);
                if (string.IsNullOrEmpty(cueId)) cueId = fileName;

                if (!groups.TryGetValue(cueId, out List<AudioClip> bucket))
                {
                    bucket = new List<AudioClip>();
                    groups.Add(cueId, bucket);
                }
                bucket.Add(clip);
            }

            List<string> cueIds = new List<string>(groups.Keys);
            cueIds.Sort(StringComparer.Ordinal);

            List<AudioCueEntry> cues = new List<AudioCueEntry>(cueIds.Count);
            foreach (string cueId in cueIds)
            {
                List<AudioClip> clips = groups[cueId];
                // 같은 큐 내 클립 순서도 파일명 기준으로 결정적(deterministic)으로 정렬한다.
                clips.Sort((a, b) => string.CompareOrdinal(a != null ? a.name : string.Empty, b != null ? b.name : string.Empty));
                cues.Add(new AudioCueEntry { cueId = cueId, clips = clips.ToArray() });
            }

            library.cues = cues.ToArray();
            library.InvalidateLookup();
            EditorUtility.SetDirty(library);
            Debug.Log($"[NyangrakDataAssetGenerator] AudioLibrary.asset 재구성 완료: {cues.Count}개 큐, {guids.Length}개 클립.");
        }

        // ──────────────────────────────────────────────
        // 4. VfxTextureCatalog.asset (매 실행마다 재스캔)
        // ──────────────────────────────────────────────

        private static void EnsureVfxTextureCatalog()
        {
            VfxTextureCatalogAsset catalog = LoadOrCreateAsset<VfxTextureCatalogAsset>(NyangrakResourcePaths.VfxTextureCatalogAssetPath, out _);

            catalog.urpLitShader = FindShaderOrWarn(NyangrakShaders.UrpLitShaderName);
            catalog.urpUnlitShader = FindShaderOrWarn(NyangrakShaders.UrpUnlitShaderName);
            catalog.urpParticlesUnlitShader = FindShaderOrWarn(NyangrakShaders.UrpParticlesUnlitShaderName);
            catalog.catFurShader = FindShaderOrWarn(NyangrakShaders.CatFurShaderName);

            // 빌드에서 _SURFACE_TYPE_TRANSPARENT 프래그먼트 배리언트가 스트리핑되지 않도록
            // 키워드를 켠 상태로 베이크된 실제 .mat 템플릿 4종을 보증한다.
            EnsureVfxMaterialsFolder();
            catalog.particleAdditiveTemplate = EnsureTransparentTemplateMaterial(
                VfxMaterialsFolder + "/Mat_VfxParticle_Additive.mat", catalog.urpParticlesUnlitShader, true);
            catalog.particleAlphaTemplate = EnsureTransparentTemplateMaterial(
                VfxMaterialsFolder + "/Mat_VfxParticle_Alpha.mat", catalog.urpParticlesUnlitShader, false);
            catalog.unlitAdditiveTemplate = EnsureTransparentTemplateMaterial(
                VfxMaterialsFolder + "/Mat_VfxUnlit_Additive.mat", catalog.urpUnlitShader, true);
            catalog.unlitAlphaTemplate = EnsureTransparentTemplateMaterial(
                VfxMaterialsFolder + "/Mat_VfxUnlit_Alpha.mat", catalog.urpUnlitShader, false);

            if (!AssetDatabase.IsValidFolder(VfxKenneyFolder))
            {
                Debug.LogWarning("[NyangrakDataAssetGenerator] VFX 텍스처 폴더를 찾지 못했습니다: " + VfxKenneyFolder);
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { VfxKenneyFolder });
            List<string> paths = new List<string>(guids.Length);
            foreach (string guid in guids)
            {
                paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            }
            paths.Sort(StringComparer.Ordinal);

            List<VfxTextureEntry> entries = new List<VfxTextureEntry>(paths.Count);
            foreach (string path in paths)
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex == null) continue;
                entries.Add(new VfxTextureEntry
                {
                    key = Path.GetFileNameWithoutExtension(path),
                    texture = tex
                });
            }

            catalog.textures = entries.ToArray();
            catalog.InvalidateLookup();
            EditorUtility.SetDirty(catalog);
            Debug.Log($"[NyangrakDataAssetGenerator] VfxTextureCatalog.asset 재구성 완료: {entries.Count}개 텍스처, " +
                $"투명 템플릿 머티리얼 4종({VfxMaterialsFolder}) 설정 완료 — 빌드 _SURFACE_TYPE_TRANSPARENT 배리언트 보존.");
        }

        private static void EnsureVfxMaterialsFolder()
        {
            if (!AssetDatabase.IsValidFolder(DataFolder))
            {
                AssetDatabase.CreateFolder(ResourcesRoot, "Data");
            }
            if (!AssetDatabase.IsValidFolder(VfxMaterialsFolder))
            {
                AssetDatabase.CreateFolder(DataFolder, "VfxMaterials");
            }
        }

        /// <summary>
        /// URP 17.6 투명 상태로 베이크된 .mat 템플릿 에셋을 생성/갱신한다.
        /// _SURFACE_TYPE_TRANSPARENT 키워드가 켜진 .mat이 프로젝트에 존재해야
        /// 빌드 파이프라인이 해당 프래그먼트 배리언트를 스트리핑하지 않는다.
        /// </summary>
        private static Material EnsureTransparentTemplateMaterial(string assetPath, Shader shader, bool additive)
        {
            if (shader == null)
            {
                Debug.LogWarning("[NyangrakDataAssetGenerator] 투명 머티리얼 템플릿용 셰이더를 찾지 못해 스킵합니다: " + assetPath);
                return null;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
                Debug.Log("[NyangrakDataAssetGenerator] 투명 VFX 머티리얼 템플릿 생성: " + assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            if (mat.HasProperty(NyangrakShaders.PropBaseColor))
                mat.SetColor(NyangrakShaders.PropBaseColor, Color.white);
            if (mat.HasProperty(NyangrakShaders.PropColor))
                mat.SetColor(NyangrakShaders.PropColor, Color.white);

            // 블렌드/표면 상태는 런타임 VFXHelper와 동일한 공용 헬퍼로 적용해 불일치를 원천 차단한다.
            VFXHelper.ConfigureTransparentMaterialState(mat, additive);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Shader FindShaderOrWarn(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning("[NyangrakDataAssetGenerator] 셰이더를 찾지 못했습니다: " + shaderName);
            }
            return shader;
        }
    }
}
#endif
