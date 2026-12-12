using System;
using UnityEngine;

namespace Nyangrak
{
    [Serializable]
    public class EnemyUnitSpec
    {
        public string unitName = "AlleyEnemy";
        public string enemyTitle = "";
        public bool isElite;
        public string furStyle = NyangrakRigNames.FurStyleGreyTabby;
        public Vector3 spawnPosition;
        public float yaw;
        public float scale = 1.0f;
        public float maxHp = 85f;
        public float damage = 10f;
        public float speed = 3.8f;
        public int bottleCapDrop = 7;
    }

    [Serializable]
    public class BossUnitSpec
    {
        public string objectName = "Boss_Cat";
        public string bossName = "골목대장 뚱호";
        public bool isFinalBoss = true;
        public string furStyle = NyangrakRigNames.FurStyleBossTiger;
        public string portraitResourceName = NyangrakResourcePaths.PortraitBossDtungho;
        public Vector3 spawnPosition;
        public Vector3 scale = new Vector3(1.9f, 1.85f, 1.9f);
        public float maxHp = 850f;
        public float moveSpeed = 4.2f;
        public float chargeSpeed = 13.5f;
        public float punchDamage = 24f;
        public float punchDamagePhase2 = 30f;
        public int bottleCapDrop = 100;
        [TextArea(1, 2)] public string introBanner = "";
        [TextArea(1, 2)] public string phase2Banner = "";
    }

    [Serializable]
    public class ZoneWaveSpec
    {
        public string waveBanner = "";
        public EnemyUnitSpec[] enemies = Array.Empty<EnemyUnitSpec>();
    }

    [Serializable]
    public class ZoneEncounterSpec
    {
        public int zoneNumber = 1;
        public string zoneTitle = "";
        public string objectivePrefix = "";
        public string clearBannerMessage = "";
        public int nextZoneNumber = 2;
        public string nextObjectiveTitle = "";
        public string nextObjectiveDetail = "";
        public float clearHealAmount = 15f;
        public float nextWaveDelay = 1.6f;
        public bool startOnGameStart;
        public bool lockEntranceOnStart;
        public ZoneWaveSpec[] waves = Array.Empty<ZoneWaveSpec>();
    }

    /// <summary>
    /// 5구간 캠페인 전체 밸런스(적·엘리트·중간보스·최종보스 스탯, 웨이브 구성, 구간 회복량·목표 문구)의
    /// 단일 ScriptableObject 데이터 에셋.
    /// Assets/Resources/Data/CampaignBalance.asset 으로 저장되며 씬 빌더가 읽어 적용한다.
    /// </summary>
    [CreateAssetMenu(fileName = "CampaignBalance", menuName = "Nyangrak/Data/Campaign Balance")]
    public class CampaignBalanceAsset : ScriptableObject
    {
        [Header("캠페인 기본 설정")]
        public int totalZones = NyangrakGameplayRules.DefaultTotalZones;
        public int bonusCapValueSmall = 10;
        public int bonusCapValueLarge = 15;
        public int defaultCapTemplateValue = 10;

        [Header("구간별 전투 데이터 (Zone 1, Zone 3, Zone 4)")]
        public ZoneEncounterSpec zone1 = new ZoneEncounterSpec();
        public ZoneEncounterSpec zone3 = new ZoneEncounterSpec();
        public ZoneEncounterSpec zone4 = new ZoneEncounterSpec();

        [Header("보스 스펙")]
        public BossUnitSpec miniBossKami = new BossUnitSpec();
        public BossUnitSpec finalBossDtungho = new BossUnitSpec();

        [Header("최종 보스 2페이즈 호위대")]
        public EnemyUnitSpec[] finalBossPhase2Summons = Array.Empty<EnemyUnitSpec>();

        public static CampaignBalanceAsset Load()
        {
            return Resources.Load<CampaignBalanceAsset>(NyangrakResourcePaths.CampaignBalanceAssetPath);
        }
    }
}
