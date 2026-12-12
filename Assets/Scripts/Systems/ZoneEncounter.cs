using System.Collections;
using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// 재사용 가능한 다중 웨이브 구간 전투 컨트롤러.
    /// 트리거에 플레이어가 들어오면 웨이브별 전투를 시작하고, 모든 웨이브를 정리하면
    /// 바리케이드 개방 / 다음 구역 목표 갱신까지 처리한다. 1·3·4구간에 배치한다.
    /// </summary>
    public class ZoneEncounter : MonoBehaviour
    {
        [System.Serializable]
        public class WaveData
        {
            [Tooltip("웨이브 시작 배너 문구. 중간 보스 웨이브에서는 보스 인트로 배너가 대신 표시된다.")]
            public string waveBanner = "";
            public EnemyAI[] enemies;
            public BossAI miniBoss;
        }

        [Header("구간 정보")]
        public int zoneNumber = 1;
        [Tooltip("구간 표시 제목. 비워 두면 'N구간' 형식으로 폴백한다. 씬 빌더가 구역별 값을 지정한다.")]
        public string zoneTitle = "";
        [Tooltip("웨이브 목표 접두어. 비워 두면 남은 적 수만 표시된다.")]
        public string objectivePrefix = "";
        [Tooltip("체크하면 게임 시작과 동시에 이 구간 전투가 열린다.")]
        public bool startOnGameStart = false;

        [Header("클리어 처리")]
        public ZoneBarricade barricadeToOpen;
        public string clearBannerMessage = "구간 돌파! 다음 구역으로 전진하라!";
        public string nextObjectiveTitle = "";
        public string nextObjectiveDetail = "";
        public int nextZoneNumber = 2;
        [Tooltip("구간 클리어 시 플레이어를 즉시 회복하는 양(0이면 회복 없음).")]
        public float clearHealAmount = 0f;

        [Header("입구 차단 / 웨이브 템포")]
        public bool lockEntranceOnStart = false;
        public Collider entranceBlocker;
        [Tooltip("다음 웨이브 증원 전 대기 시간(초).")]
        public float nextWaveDelay = 0.85f;

        [Header("웨이브 구성")]
        public WaveData[] waves;

        [Header("배너 지속시간(초)")]
        [Tooltip("적 격파 시 남은 적 수 배너 지속시간.")]
        [SerializeField] private float enemyDefeatedBannerDuration = 1.8f;
        [Tooltip("웨이브 시작 배너 지속시간.")]
        [SerializeField] private float waveBannerDuration = 3.0f;
        [Tooltip("구간 클리어 배너 지속시간.")]
        [SerializeField] private float clearBannerDuration = 3.6f;

        private bool _active;
        private bool _cleared;
        private bool _advancingWave;
        private int _currentWaveIndex;

        public bool IsActive => _active;
        public bool IsCleared => _cleared;
        public int CurrentWaveIndex => _currentWaveIndex;
        public int TotalWaves => waves != null ? waves.Length : 0;
        public int AliveInCurrentWave => CountAliveInWave(_currentWaveIndex);

        private void Awake()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            if (waves != null)
            {
                for (int i = 0; i < waves.Length; i++)
                {
                    WaveData wave = waves[i];
                    if (wave == null) continue;

                    if (i == 0)
                    {
                        // 0번 웨이브는 트리거를 밟기 전에 선제격당해도 처치 수가 세지도록 즉시 소속시킨다.
                        if (wave.enemies != null)
                        {
                            foreach (EnemyAI enemy in wave.enemies)
                            {
                                if (enemy != null) enemy.SetEncounter(this, false);
                            }
                        }
                        if (wave.miniBoss != null) wave.miniBoss.SetEncounter(this);
                        continue;
                    }

                    // 증원 웨이브는 자기 차례가 올 때까지 숨겨둔다.
                    if (wave.enemies != null)
                    {
                        foreach (EnemyAI enemy in wave.enemies)
                        {
                            if (enemy != null) enemy.gameObject.SetActive(false);
                        }
                    }
                    if (wave.miniBoss != null) wave.miniBoss.gameObject.SetActive(false);
                }
            }

            if (entranceBlocker != null) entranceBlocker.enabled = false;
        }

        private void Reset()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            TryStart(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryStart(other);
        }

        private void TryStart(Collider other)
        {
            if (_active || _cleared || startOnGameStart || other == null) return;

            PlayerController player = other.GetComponent<PlayerController>();
            if (player == null) player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.IsAlive) return;

            GameManager gm = GameManager.Instance;
            if (gm == null || gm.CurrentState != GameState.Playing) return;

            StartEncounter();
        }

        /// <summary>구간 전투를 시작한다. 이미 시작했거나 끝난 구간은 무시한다.</summary>
        public void StartEncounter()
        {
            if (_active || _cleared) return;

            _active = true;
            _currentWaveIndex = 0;

            if (lockEntranceOnStart && entranceBlocker != null)
            {
                entranceBlocker.enabled = true;
            }

            GameManager.Instance?.SetActiveEncounter(this);

            if (waves == null || waves.Length == 0)
            {
                CompleteEncounter();
                return;
            }

            ActivateWave(0, false);
        }

        /// <summary>트리거를 밟기 전에 웨이브 0 적을 먼저 때도 구간 전투를 시작시킨다.</summary>
        public void EnsureStartedFromCombat()
        {
            if (!_active && !_cleared)
            {
                StartEncounter();
            }
        }

        /// <summary>웨이브 멤버(일반 적/엘리트/중간 보스)가 죽었을 때 호출된다.</summary>
        public void NotifyMemberDefeated(Component member)
        {
            if (_cleared) return;

            if (!_active)
            {
                StartEncounter();
            }

            int alive = CountAliveInWave(_currentWaveIndex);
            if (alive > 0)
            {
                PushWaveObjective();
                GameManager.Instance?.ShowBanner($"적 격파! 남은 적: {alive}마리", enemyDefeatedBannerDuration);
                return;
            }

            OnWaveEmptied();
        }

        private void ActivateWave(int waveIdx, bool isReinforcement)
        {
            if (waves == null || waveIdx < 0 || waveIdx >= waves.Length) return;

            _currentWaveIndex = waveIdx;
            WaveData wave = waves[waveIdx];

            if (wave != null && wave.enemies != null)
            {
                foreach (EnemyAI enemy in wave.enemies)
                {
                    if (enemy == null) continue;

                    if (!enemy.gameObject.activeSelf)
                    {
                        enemy.gameObject.SetActive(true);
                    }
                    enemy.SetEncounter(this, forceAggro: isReinforcement);

                    if (isReinforcement)
                    {
                        VFXHelper.SpawnSkillCastBurst(enemy.transform.position, new Color(1f, 0.55f, 0.15f), 2.0f);
                    }
                }
            }

            if (isReinforcement)
            {
                // 적 증원은 플레이어 궁극기(F)와 소리가 겹치지 않도록 고양이 울음 + 스킬 캐스트로 구분한다.
                SoundManager.Instance?.PlayCatMeow(0.82f, 0.98f);
                SoundManager.Instance?.PlaySkillCast();
            }

            if (wave != null && wave.miniBoss != null)
            {
                if (!wave.miniBoss.gameObject.activeSelf)
                {
                    wave.miniBoss.gameObject.SetActive(true);
                }
                wave.miniBoss.SetEncounter(this);
                VFXHelper.SpawnSkillCastBurst(wave.miniBoss.transform.position, new Color(1f, 0.28f, 0.18f), 3.0f);
                GameManager.Instance?.TriggerMiniBossIntro(wave.miniBoss);
            }

            if (wave != null && !string.IsNullOrEmpty(wave.waveBanner) && wave.miniBoss == null)
            {
                GameManager.Instance?.ShowBanner(wave.waveBanner, waveBannerDuration);
            }

            PushWaveObjective();

            // 안전장치: 웨이브가 비어 있으면(구성 누락 등) 즉시 다음 웨이브 또는 클리어로 넘어간다.
            if (CountAliveInWave(waveIdx) == 0)
            {
                OnWaveEmptied();
            }
        }

        private IEnumerator AdvanceWaveRoutine(int nextIdx)
        {
            _advancingWave = true;

            float wait = 0f;
            float delay = Mathf.Max(0.05f, nextWaveDelay);
            while (wait < delay)
            {
                GameManager gm = GameManager.Instance;
                // 상점/인트로 등 논플레이 상태에서는 대기 시간을 세지 않는다.
                if (gm == null || gm.CurrentState == GameState.Playing)
                {
                    wait += Time.deltaTime;
                }
                yield return null;
            }

            _advancingWave = false;

            if (_cleared || !_active) yield break;

            ActivateWave(nextIdx, true);
        }

        /// <summary>현재 웨이브가 비었을 때 다음 웨이브 진행 또는 구간 클리어를 처리한다.</summary>
        private void OnWaveEmptied()
        {
            if (_cleared) return;

            if (_currentWaveIndex + 1 < TotalWaves)
            {
                if (!_advancingWave)
                {
                    StartCoroutine(AdvanceWaveRoutine(_currentWaveIndex + 1));
                }
            }
            else
            {
                CompleteEncounter();
            }
        }

        private void PushWaveObjective()
        {
            int alive = CountAliveInWave(_currentWaveIndex);
            WaveData wave = (waves != null && _currentWaveIndex >= 0 && _currentWaveIndex < waves.Length)
                ? waves[_currentWaveIndex]
                : null;
            string waveTag = TotalWaves > 1 ? $"WAVE {_currentWaveIndex + 1}/{TotalWaves} · " : "";
            string detail = (wave != null && wave.miniBoss != null && wave.miniBoss.IsAlive)
                ? $"{waveTag}중간 보스 '{wave.miniBoss.bossName}' 외 {alive}체 격파"
                : $"{waveTag}{FormatWaveObjective(alive)}";

            GameManager.Instance?.SetObjective(ResolvedZoneTitle, detail, zoneNumber);
        }

        /// <summary>구간 제목이 비어 있으면 'N구간' 형식으로 우아하게 폴백한다.</summary>
        private string ResolvedZoneTitle => string.IsNullOrEmpty(zoneTitle) ? $"{zoneNumber}구간" : zoneTitle;

        /// <summary>목표 접두어가 비어 있으면 남은 적 수만으로 목표 문구를 만든다.</summary>
        private string FormatWaveObjective(int alive)
        {
            return string.IsNullOrEmpty(objectivePrefix)
                ? $"남은 적 {alive}마리"
                : $"{objectivePrefix} ({alive}마리 남음)";
        }

        private int CountAliveInWave(int waveIdx)
        {
            if (waves == null || waveIdx < 0 || waveIdx >= waves.Length) return 0;

            WaveData wave = waves[waveIdx];
            if (wave == null) return 0;

            int alive = 0;
            if (wave.enemies != null)
            {
                foreach (EnemyAI enemy in wave.enemies)
                {
                    if (enemy != null && enemy.IsAlive) alive++;
                }
            }
            if (wave.miniBoss != null && wave.miniBoss.IsAlive) alive++;

            return alive;
        }

        private void CompleteEncounter()
        {
            _cleared = true;
            _active = false;
            _advancingWave = false;

            if (entranceBlocker != null) entranceBlocker.enabled = false;
            if (barricadeToOpen != null) barricadeToOpen.OpenBarricade();

            GameManager gm = GameManager.Instance;
            if (clearHealAmount > 0f && gm != null && gm.player != null && gm.player.IsAlive)
            {
                gm.player.Heal(clearHealAmount);
                VFXHelper.SpawnHealBurst(gm.player.transform.position + Vector3.up);
                VFXHelper.SpawnFloatingText(
                    gm.player.transform.position + Vector3.up * 2.3f,
                    $"구간 클리어! +{(int)clearHealAmount} HP",
                    NyangrakColors.HealGreen, 1.25f);
            }

            gm?.ShowBanner(clearBannerMessage, clearBannerDuration);
            SoundManager.Instance?.PlayZoneClear();
            gm?.cameraController?.Shake(0.32f, 0.28f);
            gm?.SetObjective(nextObjectiveTitle, nextObjectiveDetail, nextZoneNumber);
            gm?.NotifyEncounterCleared(this);
        }
    }
}
