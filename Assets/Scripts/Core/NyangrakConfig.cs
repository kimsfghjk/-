using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// 셰이더 이름·키워드·프로퍼티 ID 및 캐릭터 스케일 계약의 단일 진실원(Single Source of Truth).
    /// 런타임 스크립트와 에디터 빌더가 동일한 상수를 참조하여 문자열/수치 불일치를 방지한다.
    /// </summary>
    public static class NyangrakShaders
    {
        public const string CatFurShaderName = "StrayGodHand/CatFur";
        public const string UrpLitShaderName = "Universal Render Pipeline/Lit";
        public const string UrpSimpleLitShaderName = "Universal Render Pipeline/Simple Lit";
        public const string UrpUnlitShaderName = "Universal Render Pipeline/Unlit";
        public const string UrpParticlesUnlitShaderName = "Universal Render Pipeline/Particles/Unlit";
        public const string StandardShaderName = "Standard";
        public const string SkyboxProceduralShaderName = "Skybox/Procedural";
        public const string InternalErrorShaderName = "Hidden/InternalErrorShader";

        public const string FurShellKeyword = "_FURSHELL";

        /// <summary>URP 17.6 투명 표면 프래그먼트 배리언트 키워드. 빌드 스트리핑 방지를 위해 .mat 템플릿에 베이크한다.</summary>
        public const string SurfaceTransparentKeyword = "_SURFACE_TYPE_TRANSPARENT";

        /// <summary>URP 알파 클립(컷아웃) 키워드.</summary>
        public const string AlphaTestKeyword = "_ALPHATEST_ON";

        /// <summary>CatFur.shader의 clip(0.3 - (_Char * 1.5 + ...)) 셸 소멸 임계값.</summary>
        public const float FurShellClipCharLimit = 0.20f;

        /// <summary>퓨리(Phase 2) 시 셸 클리핑을 유발하지 않는 안전 최대 스코치 값.</summary>
        public const float FuryScorchSafeMax = 0.16f;

        /// <summary>바이페달 바디(1.0m) 대비 Kitty_001 FBX 헤드 바인드 공간 스케일 비율.</summary>
        public const float BodyToKittyHeadScale = 3.55f;

        public static readonly int PropBaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int PropColor = Shader.PropertyToID("_Color");
        public static readonly int PropTintColor = Shader.PropertyToID("_TintColor");
        public static readonly int PropBaseMap = Shader.PropertyToID("_BaseMap");
        public static readonly int PropMainTex = Shader.PropertyToID("_MainTex");
        public static readonly int PropEyeOpen = Shader.PropertyToID("_EyeOpen");
        public static readonly int PropPupil = Shader.PropertyToID("_Pupil");
        public static readonly int PropEmber = Shader.PropertyToID("_Ember");
        public static readonly int PropChar = Shader.PropertyToID("_Char");
        public static readonly int PropShellCount = Shader.PropertyToID("_ShellCount");
        public static readonly int PropFurLength = Shader.PropertyToID("_FurLength");

        // URP 표면/블렌드 상태 프로퍼티 ID (투명 VFX 머티리얼 설정 공용)
        public static readonly int PropSurface = Shader.PropertyToID("_Surface");
        public static readonly int PropBlend = Shader.PropertyToID("_Blend");
        public static readonly int PropSrcBlend = Shader.PropertyToID("_SrcBlend");
        public static readonly int PropDstBlend = Shader.PropertyToID("_DstBlend");
        public static readonly int PropSrcBlendAlpha = Shader.PropertyToID("_SrcBlendAlpha");
        public static readonly int PropDstBlendAlpha = Shader.PropertyToID("_DstBlendAlpha");
        public static readonly int PropZWrite = Shader.PropertyToID("_ZWrite");
        public static readonly int PropCull = Shader.PropertyToID("_Cull");
        public static readonly int PropAlphaClip = Shader.PropertyToID("_AlphaClip");
    }

    /// <summary>
    /// 고양이 FBX 리그 본 이름, 주요 하위 오브젝트 이름, 털 스타일 키의 단일 진실원.
    /// </summary>
    public static class NyangrakRigNames
    {
        public const string HeadMeshRoot = "Mesh_KittyHead";

        public const string BoneSkull = "scull";
        public const string BoneJaw = "jaw";
        public const string BoneEarLeft = "ear.L";
        public const string BoneEarRight = "ear.R";
        public const string BoneNeck = "spine.008";

        public const string FurStyleTabbyOrange = "tabby_orange";
        public const string FurStyleCalico = "calico";
        public const string FurStyleBlackScar = "black_scar";
        public const string FurStyleTuxedo = "tuxedo";
        public const string FurStyleGreyTabby = "grey_tabby";
        public const string FurStyleBossTiger = "boss_tiger";
        public const string FurStylePollockScales = "pollock_scales";

        public static readonly string[] AllFurStyles =
        {
            FurStyleTabbyOrange,
            FurStyleCalico,
            FurStyleBlackScar,
            FurStyleTuxedo,
            FurStyleGreyTabby,
            FurStyleBossTiger,
            FurStylePollockScales
        };
    }

    /// <summary>
    /// Resources 로드 경로, 초상화/아이콘 키, 번들 폰트 경로의 단일 진실원.
    /// </summary>
    public static class NyangrakResourcePaths
    {
        public const string SfxPrefix = "SFX/";
        public const string VfxKenneyPrefix = "VFX/Kenney/";
        public const string UiIconsPrefix = "UI/Icons/";
        public const string UiPortraitsPrefix = "UI/Portraits/";
        public const string KoreanFontPath = "Fonts/NyangrakKorean";

        public const string InputActionsAssetPath = "Data/NyangrakInput";
        public const string ShopCatalogAssetPath = "Data/ShopCatalog";
        public const string CampaignBalanceAssetPath = "Data/CampaignBalance";
        public const string AudioLibraryAssetPath = "Data/AudioLibrary";
        public const string VfxTextureCatalogAssetPath = "Data/VfxTextureCatalog";

        public const string VfxLaserBeamTex = "VFX/Kenney/trace_01";
        public const string VfxLaserCoreTex = "VFX/Kenney/light_03";

        public const string PortraitNabi = "portrait_nabi";
        public const string PortraitBossDtungho = "portrait_boss_dtungho";
        public const string PortraitShopYangmal = "portrait_shop_yangmal";
    }

    /// <summary>
    /// GameManager.RequestTimeScale / ReleaseTimeScale 키 문자열 단일 진실원.
    /// </summary>
    public static class NyangrakTimeScaleKeys
    {
        public const string HitStop = "HitStop";
        public const string BulletTime = "BulletTime";
        public const string Victory = "Victory";
        public const string Pause = "Pause";
    }

    /// <summary>
    /// 전투/VFX 전반에서 재사용되는 공통 테마 색상 팔레트.
    /// </summary>
    public static class NyangrakColors
    {
        public static readonly Color WallRunCyan = new Color(0.42f, 0.95f, 1f);
        public static readonly Color KungFuGold = new Color(1f, 0.82f, 0.24f);
        public static readonly Color TaichiTeal = new Color(0.28f, 1f, 0.82f);
        public static readonly Color HitRed = new Color(1f, 0.30f, 0.20f);
        public static readonly Color HealGreen = new Color(0.30f, 1f, 0.42f);
        public static readonly Color DustBeige = new Color(0.72f, 0.66f, 0.55f);
    }

    /// <summary>
    /// 상점 가격·효과, 콤보 공식, 단축키 표시 라벨의 단일 진실원.
    /// 로직과 UI가 동일한 상수/공식을 참조해 표기 불일치를 원천 차단한다.
    /// </summary>
    public static class NyangrakGameplayRules
    {
        public const int DefaultTotalZones = 5;

        // 상점 기본 가격 및 효과
        public const int DefaultPollockPrice = 10;
        public const int DefaultAllyPrice = 15;
        public const int DefaultTunaPrice = 5;
        public const float DefaultPollockDamageMultiplier = 1.5f;
        public const int DefaultPollockDamageBonusPercent = 50;
        public const float DefaultTunaHealRatio = 0.5f;
        public const int DefaultTunaHealPercent = 50;

        // 전투/게이지/콤보 규칙
        public const float MaxFGauge = 100f;
        public const int ComboStepCount = 4;
        public const float CounterCriticalMultiplier = 1.5f;
        public const int ComboTierStep = 5;
        public const float ComboBonusPerTier = 0.05f;
        public const float MaxComboBonus = 0.25f;

        // 단축키 표시 라벨 (UI 안내와 실제 입력 동기화용)
        public const string KeyLabelShop = "G";
        public const string KeyLabelTuna = "1";
        public const string KeyLabelUltimate = "F";
        public const string KeyLabelFlurry = "Q";
        public const string KeyLabelLaser = "E";
        public const string KeyLabelSlam = "R";
        public const string KeyLabelParry = "C";
        public const string KeyLabelHurricane = "V";
        public const string KeyLabelDodge = "Shift";
        public const string KeyLabelJump = "Space";
        public const string KeyLabelPause = "ESC";

        /// <summary>
        /// 현재 콤보 수에 따른 데미지 배율. PlayerCombat과 HUDController가 함께 사용한다.
        /// </summary>
        public static float GetComboMultiplier(int comboCount)
        {
            if (comboCount <= 0) return 1f;
            float bonus = Mathf.Min(MaxComboBonus, (comboCount / ComboTierStep) * ComboBonusPerTier);
            return 1f + bonus;
        }

        /// <summary>
        /// 현재 콤보 보너스를 정수 퍼센트(예: 5, 10, 15, 20, 25)로 반환한다.
        /// </summary>
        public static int GetComboBonusPercent(int comboCount)
        {
            return Mathf.RoundToInt((GetComboMultiplier(comboCount) - 1f) * 100f);
        }
    }

    /// <summary>
    /// Unity TagManager에 정의된 프로젝트 표준 레이어 이름 및 마스크 단일 진실원.
    /// </summary>
    public static class NyangrakLayers
    {
        public const string PlayerLayerName = "Player";
        public const string EnemyLayerName = "Enemy";
        public const string InteractableLayerName = "Interactable";
        public const string IgnoreRaycastLayerName = "Ignore Raycast";

        private static bool _cached;
        private static int _playerLayer = -1;
        private static int _enemyLayer = -1;
        private static int _interactableLayer = -1;
        private static int _dynamicActorMask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLayerCache()
        {
            _cached = false;
            _playerLayer = -1;
            _enemyLayer = -1;
            _interactableLayer = -1;
            _dynamicActorMask = 0;
        }

        private static void EnsureCached()
        {
            if (_cached) return;
            _cached = true;
            _playerLayer = LayerMask.NameToLayer(PlayerLayerName);
            _enemyLayer = LayerMask.NameToLayer(EnemyLayerName);
            _interactableLayer = LayerMask.NameToLayer(InteractableLayerName);

            int mask = 0;
            if (_playerLayer >= 0) mask |= 1 << _playerLayer;
            if (_enemyLayer >= 0) mask |= 1 << _enemyLayer;
            if (_interactableLayer >= 0) mask |= 1 << _interactableLayer;
            _dynamicActorMask = mask;
        }

        public static int PlayerLayer { get { EnsureCached(); return _playerLayer; } }
        public static int EnemyLayer { get { EnsureCached(); return _enemyLayer; } }
        public static int InteractableLayer { get { EnsureCached(); return _interactableLayer; } }
        public static int DynamicActorMask { get { EnsureCached(); return _dynamicActorMask; } }

        public static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null || layer < 0) return;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null) all[i].gameObject.layer = layer;
            }
        }
    }

    /// <summary>
    /// 카메라·벽달리기·AI 벽 충돌 판정에서 동적 캐릭터/픽업 콜라이더를 일관되게 제외하는 공용 필터.
    /// Unity Layer 비트마스크(O(1))를 우선 판정하고, 레이어 미할당 런타임 생성 오브젝트만 컴포넌트 폴백으로 보완한다.
    /// </summary>
    public static class NyangrakCollisionFilter
    {
        public const string IgnoreRaycastLayerName = NyangrakLayers.IgnoreRaycastLayerName;

        public static bool IsDynamicActorCollider(Collider col)
        {
            if (col == null) return false;

            int dynamicMask = NyangrakLayers.DynamicActorMask;
            if (dynamicMask != 0 && ((dynamicMask & (1 << col.gameObject.layer)) != 0))
            {
                return true;
            }

            if (col.GetComponentInParent<IDamageable>() != null) return true;
            if (col.GetComponentInParent<AllyCatAI>() != null) return true;
            if (col.GetComponentInParent<ShopNPC>() != null) return true;
            if (col.GetComponentInParent<BottleCapPickup>() != null) return true;
            return false;
        }
    }

    /// <summary>
    /// EnemyAI와 BossAI가 공유하는 피격 데미지 티어(플로팅 텍스트 색·크기·스파크 수) 계산 유틸리티.
    /// </summary>
    public static class NyangrakDamageFeedback
    {
        public const float HeavyHitThreshold = 38f;
        public const float MediumHitThreshold = 24f;
        public const float SparkBoostThreshold = 25f;

        public static void GetDamageVisuals(
            float damageAmount,
            out Color textColor,
            out float textScale,
            out int sparkCount,
            out bool isHeavyHit)
        {
            isHeavyHit = damageAmount >= HeavyHitThreshold;

            if (isHeavyHit)
            {
                textColor = new Color(1f, 0.38f, 0.18f);
                textScale = 1.42f;
            }
            else if (damageAmount >= MediumHitThreshold)
            {
                textColor = new Color(1f, 0.78f, 0.22f);
                textScale = 1.20f;
            }
            else
            {
                textColor = new Color(1f, 0.96f, 0.85f);
                textScale = 1.0f;
            }

            sparkCount = damageAmount >= SparkBoostThreshold ? 14 : 8;
        }
    }
}
