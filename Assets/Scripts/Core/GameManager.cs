using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Nyangrak
{
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Scene References")]
        public PlayerController player;
        public PlayerCombat playerCombat;
        public ThirdPersonCamera cameraController;
        public ZoneBarricade zoneBarricade;
        public BossAI boss;

        [Header("Prefabs / Templates")]
        public GameObject allyCatTemplate;
        public GameObject bottleCapTemplate;

        [Header("Player Progression")]
        [SerializeField] private int startingBottleCaps = 0;
        [SerializeField] private int startingTunaCans = 1;
        [SerializeField] private int startingAllyCount = 2;
        public const int MaxAllyCount = 5;

        [Header("Zones & Objective")]
        [Tooltip("총 구간 수. 씬의 ZoneEncounter 구간 번호가 더 크면 Start에서 자동 보정된다.")]
        [SerializeField] private int totalZones = NyangrakGameplayRules.DefaultTotalZones;
        [SerializeField] private string initialObjectiveTitle = "1구간: 골목 입구";
        [SerializeField] private string initialObjectiveDetail = "적대 고양이를 처치하고 바리케이드를 돌파하라!";
        [Tooltip("참치캔 사용 시 최대 체력 기준 회복 비율.")]
        [SerializeField] private float tunaHealRatio = NyangrakGameplayRules.DefaultTunaHealRatio;

        public GameState CurrentState { get; private set; } = GameState.Title;
        public GameState StateBeforePause { get; private set; } = GameState.Playing;
        public int LastShopClosedFrame { get; private set; } = -1;
        public int BottleCaps { get; private set; }
        public int TunaCans { get; private set; }
        public bool HasPollockWeapon { get; private set; }
        public int AllyCount { get; private set; }

        public int Zone1EnemiesTotal { get; private set; }
        public int Zone1EnemiesDefeated { get; private set; }
        public bool IsBarricadeOpen { get; private set; }
        public bool IsBossFightActive { get; private set; }
        public float ElapsedPlayTime { get; private set; }

        /// <summary>승리/게임오버가 이미 확정됐는지. 두 연출이 동시에 겹치지 않도록 잠근다.</summary>
        public bool IsOutcomeLocked { get; private set; }

        public int TotalEnemiesDefeated { get; private set; }
        public int CurrentZoneIndex { get; private set; } = 1;
        public int TotalZones => Mathf.Max(1, totalZones);
        public string CurrentObjectiveTitle { get; private set; }
        public string CurrentObjectiveDetail { get; private set; }
        /// <summary>현재 인트로/전투 중인 보스(최종/중간 보스 공통).</summary>
        public BossAI ActiveBoss { get; private set; }

        public event Action<GameState> OnStateChanged;
        public event Action OnResourcesChanged;
        public event Action<string, float> OnBannerMessage;
        public event Action<bool, string> OnInteractPromptChanged;
        public event Action<string, float, float, bool> OnBossHealthChanged;
        public event Action<bool> OnBossBarVisibilityChanged;
        public event Action<string, string, int, int> OnObjectiveChanged;

        private bool _bossIntroTriggered;
        private static bool _autoStartOnLoad;
        private readonly HashSet<BossAI> _triggeredMiniBosses = new HashSet<BossAI>();
        private ZoneEncounter _activeEncounter;

        // 여러 시스템(Victory 슬로우모션 / BulletTime / HitStop)이 Time.timeScale을
        // 직접 덮어쓰며 경쟁하던 문제를 한 곳에서 조율한다. 가장 느린 배율이 항상 이긴다.
        private readonly Dictionary<string, float> _timeScaleOverrides = new Dictionary<string, float>();

        /// <summary>도메인 리로드가 꺼져 있어도 정적 상태가 이전 플레이에서 새지 않게 한다.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            _autoStartOnLoad = false;
            // 도메인 리로드가 꺼진 상태에서 이전 플레이의 슬로우모션이 남지 않게 한다.
            Time.timeScale = 1f;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            IsOutcomeLocked = false;
            StateBeforePause = GameState.Playing;
            LastShopClosedFrame = -1;
            ClearTimeScaleOverrides();

            TotalEnemiesDefeated = 0;
            CurrentZoneIndex = 1;
            ActiveBoss = null;
            CurrentObjectiveTitle = initialObjectiveTitle;
            CurrentObjectiveDetail = initialObjectiveDetail;
            _triggeredMiniBosses.Clear();
            _activeEncounter = null;

            BottleCaps = startingBottleCaps;
            TunaCans = startingTunaCans;
            AllyCount = Mathf.Clamp(startingAllyCount, 1, MaxAllyCount);
            HasPollockWeapon = false;
            IsBarricadeOpen = false;
            IsBossFightActive = false;
        }

        private void Start()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            if (playerCombat == null && player != null) playerCombat = player.GetComponent<PlayerCombat>();
            if (cameraController == null) cameraController = FindAnyObjectByType<ThirdPersonCamera>();
            if (zoneBarricade == null) zoneBarricade = FindAnyObjectByType<ZoneBarricade>();
            if (boss == null)
            {
                // 중간 보스와 최종 보스가 같은 씬에 있을 수 있으므로 최종 보스를 우선 선택한다.
                BossAI[] bossCandidates = FindObjectsByType<BossAI>();
                foreach (BossAI candidate in bossCandidates)
                {
                    if (candidate != null && candidate.isFinalBoss)
                    {
                        boss = candidate;
                        break;
                    }
                }
                if (boss == null) boss = FindAnyObjectByType<BossAI>();
            }

            // 캠페인 밸런스 에셋(단일 진실원)의 총 구간 수를 반영한다.
            // 씬에 배치된 구간 전투의 최대 zoneNumber가 더 크면 아래에서 그 값이 우선한다.
            CampaignBalanceAsset balance = CampaignBalanceAsset.Load();
            if (balance != null && balance.totalZones > 0)
            {
                totalZones = Mathf.Max(totalZones, balance.totalZones);
            }

            // 씬에 배치된 구간 전투의 최대 zoneNumber를 반영해 총 구간 수를 보정한다.
            foreach (ZoneEncounter placedEncounter in FindObjectsByType<ZoneEncounter>())
            {
                if (placedEncounter != null)
                {
                    totalZones = Mathf.Max(totalZones, placedEncounter.zoneNumber);
                }
            }

            SetState(GameState.Title);
            OnResourcesChanged?.Invoke();
            OnBossBarVisibilityChanged?.Invoke(false);

            if (_autoStartOnLoad)
            {
                _autoStartOnLoad = false;
                StartGame();
            }
        }

        private void OnDestroy()
        {
            // 중복 인스턴스가 정리될 때 살아 있는 매니저의 배율을 건드리지 않는다.
            if (Instance == this || Instance == null)
            {
                ClearTimeScaleOverrides();
            }
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (CurrentState == GameState.Playing || CurrentState == GameState.BossIntro)
            {
                ElapsedPlayTime += Time.deltaTime;
            }

            if (NyangrakInput.PausePressed && Time.frameCount != LastShopClosedFrame)
            {
                if (CurrentState == GameState.Playing || CurrentState == GameState.Title || CurrentState == GameState.Paused)
                {
                    ToggleOptions();
                    return;
                }
            }

            if (CurrentState == GameState.Playing && Cursor.lockState != CursorLockMode.Locked)
            {
                TryRelockCursorOnClick();
            }
        }

        /// <summary>
        /// 상점/UI에서 커서가 풀린 뒤, 게임 화면을 다시 클릭하면 즉시 재잠금한다.
        /// UI 위 클릭은 무시해 상점 버튼 조작이 막히지 않게 한다.
        /// </summary>
        private void TryRelockCursorOnClick()
        {
            if (!NyangrakInput.AttackPressed && !NyangrakInput.HeavyKickPressed) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            UpdateCursorForState(CurrentState);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) return;
            if (CurrentState == GameState.Playing || CurrentState == GameState.BossIntro)
            {
                UpdateCursorForState(CurrentState);
            }
        }

        // ==================== TimeScale 중앙 관리 ====================

        /// <summary>
        /// 지정한 키의 배율을 등록하고, 등록된 배율 중 가장 낮은 값을 실제 Time.timeScale로 적용한다.
        /// </summary>
        public void RequestTimeScale(string key, float scale)
        {
            if (string.IsNullOrEmpty(key)) return;
            _timeScaleOverrides[key] = Mathf.Clamp(scale, 0f, 1f);
            ApplyTimeScale();
        }

        /// <summary>지정한 키의 배율을 해제하고 나머지 배율로 다시 계산한다.</summary>
        public void ReleaseTimeScale(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!_timeScaleOverrides.Remove(key)) return;
            ApplyTimeScale();
        }

        /// <summary>모든 배율 요청을 비우고 정상 속도로 되돌린다.</summary>
        public void ClearTimeScaleOverrides()
        {
            _timeScaleOverrides.Clear();
            Time.timeScale = 1f;
        }

        private void ApplyTimeScale()
        {
            if (_timeScaleOverrides.Count == 0)
            {
                Time.timeScale = 1f;
                return;
            }

            float minScale = 1f;
            foreach (var pair in _timeScaleOverrides)
            {
                if (pair.Value < minScale) minScale = pair.Value;
            }
            Time.timeScale = minScale;
        }

        public void SetState(GameState newState)
        {
            CurrentState = newState;
            UpdateCursorForState(newState);
            OnStateChanged?.Invoke(newState);
        }

        private void UpdateCursorForState(GameState state)
        {
            bool lockCursor = (state == GameState.Playing || state == GameState.BossIntro);
            Cursor.lockState = lockCursor ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockCursor;
        }

        public void StartGame()
        {
            if (CurrentState != GameState.Title) return;
            ElapsedPlayTime = 0f;
            if (cameraController != null && player != null)
            {
                cameraController.SetYaw(player.transform.eulerAngles.y);
            }
            SetState(GameState.Playing);

            // 게임 시작과 동시에 열리는 구간 전투가 있으면 목표/배너를 그쪽이 전담한다.
            ZoneEncounter firstEncounter = null;
            ZoneEncounter[] encounters = FindObjectsByType<ZoneEncounter>();
            foreach (ZoneEncounter encounter in encounters)
            {
                if (encounter != null && encounter.startOnGameStart)
                {
                    firstEncounter = encounter;
                    break;
                }
            }

            if (firstEncounter != null)
            {
                firstEncounter.StartEncounter();
            }
            else
            {
                // 시작과 동시에 열리는 구간 전투가 없으면 1구간 전투의 남은 적 수를 동적으로 표기한다.
                int initialEnemies = 0;
                foreach (ZoneEncounter encounter in encounters)
                {
                    if (encounter != null && encounter.zoneNumber == 1)
                    {
                        initialEnemies = encounter.AliveInCurrentWave;
                        break;
                    }
                }

                if (initialEnemies > 0)
                {
                    ShowBanner($"{initialObjectiveTitle} — 적대 고양이 {initialEnemies}마리를 처치하라!", 3.2f);
                    SetObjective(initialObjectiveTitle, $"적대 고양이 {initialEnemies}마리 처치", 1);
                }
                else
                {
                    ShowBanner($"{initialObjectiveTitle} — {initialObjectiveDetail}", 3.2f);
                    SetObjective(initialObjectiveTitle, initialObjectiveDetail, 1);
                }
            }
            SoundManager.Instance?.PlayCatMeow(0.98f, 1.12f);
            SoundManager.Instance?.PlaySkillCast();
        }

        public void RestartGame()
        {
            ClearTimeScaleOverrides();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // The reloaded scene should boot straight into a fresh Zone 1 run,
            // not linger on the title screen after a restart.
            _autoStartOnLoad = true;

            // Drop the static handle so the new scene's GameManager wins the
            // singleton check instead of dying as a duplicate.
            if (Instance == this) Instance = null;

            Scene current = SceneManager.GetActiveScene();
            if (current.buildIndex >= 0) SceneManager.LoadScene(current.buildIndex);
            else SceneManager.LoadScene(current.name);
        }

        public void OpenShop()
        {
            if (CurrentState != GameState.Playing) return;
            SetState(GameState.Shop);
            SetInteractPrompt(false);
        }

        public void CloseShop()
        {
            if (CurrentState != GameState.Shop) return;
            LastShopClosedFrame = Time.frameCount;
            SetState(GameState.Playing);
        }

        public void ToggleShop()
        {
            if (CurrentState == GameState.Playing) OpenShop();
            else if (CurrentState == GameState.Shop) CloseShop();
        }

        public void OpenOptions()
        {
            if (CurrentState != GameState.Playing && CurrentState != GameState.Title) return;

            StateBeforePause = CurrentState;
            if (StateBeforePause == GameState.Playing)
            {
                RequestTimeScale(NyangrakTimeScaleKeys.Pause, 0f);
            }
            SetInteractPrompt(false);
            SetState(GameState.Paused);
            SoundManager.Instance?.PlayShopOpen();
        }

        public void CloseOptions()
        {
            if (CurrentState != GameState.Paused) return;

            ReleaseTimeScale(NyangrakTimeScaleKeys.Pause);
            GameState restore = StateBeforePause == GameState.Title ? GameState.Title : GameState.Playing;
            SetState(restore);
            SoundManager.Instance?.PlayShopClose();
        }

        public void ToggleOptions()
        {
            if (CurrentState == GameState.Paused) CloseOptions();
            else if (CurrentState == GameState.Playing || CurrentState == GameState.Title) OpenOptions();
        }

        public void QuitGame()
        {
            ClearTimeScaleOverrides();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void AddBottleCaps(int amount)
        {
            if (amount <= 0) return;
            BottleCaps += amount;
            OnResourcesChanged?.Invoke();
            SoundManager.Instance?.PlayPickup();
        }

        public bool TrySpendBottleCaps(int cost)
        {
            if (BottleCaps < cost) return false;
            BottleCaps -= cost;
            OnResourcesChanged?.Invoke();
            return true;
        }

        public bool TryBuyPollockWeapon(int cost = NyangrakGameplayRules.DefaultPollockPrice)
        {
            if (HasPollockWeapon) return false;
            if (!TrySpendBottleCaps(cost)) return false;

            HasPollockWeapon = true;
            if (playerCombat != null)
            {
                playerCombat.EquipPollockWeapon();
            }
            SoundManager.Instance?.PlayShopBuy();
            ShowBanner($"북어포 몽둥이 장착! 평타 데미지 +{NyangrakGameplayRules.DefaultPollockDamageBonusPercent}% & 사거리 증가!", 2.5f);
            OnResourcesChanged?.Invoke();
            return true;
        }

        public bool TryBuyAllyCat(int cost = NyangrakGameplayRules.DefaultAllyPrice)
        {
            if (AllyCount >= MaxAllyCount) return false;
            if (!TrySpendBottleCaps(cost)) return false;

            AllyCount = Mathf.Min(AllyCount + 1, MaxAllyCount);
            SoundManager.Instance?.PlayShopBuy();
            ShowBanner($"부하 고양이 영입 완료! (냥떼 습격: {AllyCount}마리)", 2.5f);
            OnResourcesChanged?.Invoke();
            return true;
        }

        public bool TryBuyTunaCan(int cost = NyangrakGameplayRules.DefaultTunaPrice)
        {
            if (!TrySpendBottleCaps(cost)) return false;

            TunaCans++;
            SoundManager.Instance?.PlayShopBuy();
            string tunaLabel = NyangrakInput.GetDisplayLabel("UseTuna", NyangrakGameplayRules.KeyLabelTuna);
            ShowBanner($"참치캔 구매 완료! (보유: {TunaCans}개, [{tunaLabel}]키로 사용)", 2.2f);
            OnResourcesChanged?.Invoke();
            return true;
        }

        public bool TryUseTunaCan()
        {
            if (CurrentState != GameState.Playing) return false;
            if (TunaCans <= 0 || player == null || !player.IsAlive) return false;
            if (player.CurrentHP >= player.MaxHP - 0.1f)
            {
                ShowBanner("체력이 이미 가득 차 있습니다!", 1.5f);
                return false;
            }

            TunaCans--;
            float healAmount = player.MaxHP * Mathf.Clamp01(tunaHealRatio);
            player.Heal(healAmount);
            SoundManager.Instance?.PlayHeal();
            VFXHelper.SpawnHealBurst(player.transform.position + Vector3.up * 1f);
            VFXHelper.SpawnFloatingText(player.transform.position + Vector3.up * 2.2f, $"+{(int)healAmount} 참치캔!", new Color(0.3f, 1f, 0.45f));
            OnResourcesChanged?.Invoke();
            return true;
        }

        public void RegisterZone1Enemy()
        {
            Zone1EnemiesTotal++;
        }

        public void NotifyZone1EnemyDefeated()
        {
            Zone1EnemiesDefeated++;
            int remaining = Mathf.Max(0, Zone1EnemiesTotal - Zone1EnemiesDefeated);
            if (remaining > 0)
            {
                ShowBanner($"적대 고양이 처치! 남은 적: {remaining}마리", 2.0f);
            }
            else if (!IsBarricadeOpen)
            {
                IsBarricadeOpen = true;
                if (zoneBarricade != null)
                {
                    zoneBarricade.OpenBarricade();
                }
                ShowBanner("길막 바리케이드 돌파! 2구간 양말이 암시장으로 전진하라!", 3.5f);
                SoundManager.Instance?.PlayZoneClear();
                cameraController?.Shake(0.35f, 0.3f);
            }
        }

        // ==================== 구간 진행 / 목표 / 중간 보스 ====================

        /// <summary>현재 목표를 갱신하고 UI 구독자에게 알린다. zoneIndex가 1 이상이면 현재 구역도 갱신한다.</summary>
        public void SetObjective(string title, string detail, int zoneIndex = -1)
        {
            CurrentObjectiveTitle = title;
            CurrentObjectiveDetail = detail;
            if (zoneIndex >= 1)
            {
                CurrentZoneIndex = Mathf.Clamp(zoneIndex, 1, TotalZones);
            }
            OnObjectiveChanged?.Invoke(CurrentObjectiveTitle, CurrentObjectiveDetail, CurrentZoneIndex, TotalZones);
        }

        /// <summary>모든 적 처치(일반/엘리트/보스 포함)를 집계한다.</summary>
        public void NotifyAnyEnemyDefeated()
        {
            TotalEnemiesDefeated++;
        }

        /// <summary>현재 진행 중인 구간 전투(ZoneEncounter)를 등록한다.</summary>
        public void SetActiveEncounter(ZoneEncounter encounter)
        {
            _activeEncounter = encounter;
        }

        /// <summary>구간 전투 클리어 통지. 1구간이면 레거시 바리케이드 상태도 함께 연다.</summary>
        public void NotifyEncounterCleared(ZoneEncounter encounter)
        {
            if (encounter != null && encounter.zoneNumber == 1)
            {
                IsBarricadeOpen = true;
            }
            if (_activeEncounter == encounter)
            {
                _activeEncounter = null;
            }
        }

        /// <summary>중간 보스 인트로(짧은 연출). 보스바를 띄우고 1.35초 후 전투를 시작한다.</summary>
        public void TriggerMiniBossIntro(BossAI miniBoss)
        {
            if (miniBoss == null || !miniBoss.IsAlive || _triggeredMiniBosses.Contains(miniBoss)) return;
            if (CurrentState != GameState.Playing) return;

            _triggeredMiniBosses.Add(miniBoss);
            ActiveBoss = miniBoss;
            StartCoroutine(MiniBossIntroRoutine(miniBoss));
        }

        private IEnumerator MiniBossIntroRoutine(BossAI miniBoss)
        {
            SetState(GameState.BossIntro);
            IsBossFightActive = true;
            OnBossBarVisibilityChanged?.Invoke(true);
            NotifyBossHealthChanged(miniBoss.bossName, miniBoss.CurrentHP, miniBoss.MaxHP, miniBoss.IsPhase2);

            string banner = !string.IsNullOrEmpty(miniBoss.introBanner)
                ? miniBoss.introBanner
                : $"중간 보스 '{miniBoss.bossName}' 등장!!";
            ShowBanner(banner, 2.8f);
            SoundManager.Instance?.PlayBossRoar();
            cameraController?.Shake(0.32f, 0.28f);

            yield return new WaitForSeconds(1.35f);

            if (CurrentState == GameState.BossIntro)
            {
                SetState(GameState.Playing);
                miniBoss?.ActivateBoss();
            }
        }

        /// <summary>중간 보스 격파 처리. 최종 보스의 승리 연출과 달리 캠페인 전투를 계속 진행한다.</summary>
        public void NotifyMiniBossDefeated(BossAI miniBoss)
        {
            TotalEnemiesDefeated++;
            if (ActiveBoss == miniBoss)
            {
                ActiveBoss = null;
            }
            IsBossFightActive = false;
            OnBossBarVisibilityChanged?.Invoke(false);
            ShowBanner($"중간 보스 '{(miniBoss != null ? miniBoss.bossName : "행동대장")}' 격파!!", 3.0f);
            SoundManager.Instance?.PlayHeavyImpact();
            cameraController?.Shake(0.38f, 0.30f);
        }

        public void SpawnBottleCapDrop(Vector3 position, int capValue = 10)
        {
            Vector3 spawnPos = position + Vector3.up * 0.6f;
            if (bottleCapTemplate != null)
            {
                GameObject drop = Instantiate(bottleCapTemplate, spawnPos, Quaternion.identity);
                drop.SetActive(true);
                ApplyInteractableLayer(drop);
                BottleCapPickup pickup = drop.GetComponent<BottleCapPickup>();
                if (pickup != null) pickup.capAmount = capValue;
            }
            else
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "BottleCapPickup";
                go.transform.position = spawnPos;
                go.transform.localScale = new Vector3(0.45f, 0.1f, 0.45f);
                var col = go.GetComponent<Collider>();
                if (col != null) col.isTrigger = true;
                var rend = go.GetComponent<Renderer>();
                if (rend != null)
                {
                    rend.material = VFXHelper.CreateUrpLitMaterial(new Color(1f, 0.8f, 0.1f), 0.7f, 0.6f, new Color(0.5f, 0.35f, 0f));
                }
                var pickup = go.AddComponent<BottleCapPickup>();
                pickup.capAmount = capValue;
                ApplyInteractableLayer(go);
            }
        }

        /// <summary>
        /// 동적 생성 병뚜껑을 Interactable 레이어로 맞춰 카메라/벽달리기 충돌 필터가
        /// 픽업 콜라이더를 일관되게 제외하도록 한다. 레이어가 프로젝트에 없으면 무시한다.
        /// </summary>
        private static void ApplyInteractableLayer(GameObject target)
        {
            if (target == null) return;
            int interactableLayer = NyangrakLayers.InteractableLayer;
            if (interactableLayer < 0) return;
            target.layer = interactableLayer;
        }

        public void TriggerBossIntro(BossAI targetBoss)
        {
            if (_bossIntroTriggered || CurrentState != GameState.Playing) return;
            _bossIntroTriggered = true;
            boss = targetBoss;
            ActiveBoss = targetBoss;
            SetObjective($"{TotalZones}구간: 골목대장 뚱호의 광장", "최종 보스 '골목대장 뚱호'를 격파하라!", TotalZones);
            StartCoroutine(BossIntroRoutine());
        }

        private IEnumerator BossIntroRoutine()
        {
            SetState(GameState.BossIntro);
            IsBossFightActive = true;
            OnBossBarVisibilityChanged?.Invoke(true);
            if (boss != null)
            {
                NotifyBossHealthChanged(boss.bossName, boss.CurrentHP, boss.MaxHP, boss.IsPhase2);
            }

            string introBanner = boss != null ? boss.introBanner : null;
            ShowBanner(
                !string.IsNullOrEmpty(introBanner) ? introBanner : "최종 보스 '골목대장 뚱호' 등장!! 골목대장 쟁탈전 시작!",
                3.0f);
            SoundManager.Instance?.PlayBossRoar();
            cameraController?.Shake(0.4f, 0.35f);

            yield return new WaitForSeconds(1.8f);

            if (CurrentState == GameState.BossIntro)
            {
                SetState(GameState.Playing);
                boss?.ActivateBoss();
            }
        }

        public void NotifyBossHealthChanged(string bossName, float currentHp, float maxHp, bool isPhase2)
        {
            OnBossHealthChanged?.Invoke(bossName, currentHp, maxHp, isPhase2);
        }

        public void NotifyBossDefeated()
        {
            if (IsOutcomeLocked || CurrentState == GameState.Victory || CurrentState == GameState.GameOver) return;
            IsOutcomeLocked = true;
            TotalEnemiesDefeated++;
            IsBossFightActive = false;
            StartCoroutine(VictoryRoutine());
        }

        private IEnumerator VictoryRoutine()
        {
            ShowBanner("뚱호가 백기를 들었다!! 항복 선언!", 2.5f);
            SoundManager.Instance?.PlayVictory();
            cameraController?.Shake(0.5f, 0.4f);

            RequestTimeScale(NyangrakTimeScaleKeys.Victory, 0.45f);
            yield return new WaitForSecondsRealtime(1.6f);
            ReleaseTimeScale(NyangrakTimeScaleKeys.Victory);

            yield return new WaitForSeconds(0.8f);
            OnBossBarVisibilityChanged?.Invoke(false);
            SetState(GameState.Victory);
        }

        public void NotifyPlayerDead()
        {
            if (IsOutcomeLocked || CurrentState == GameState.GameOver || CurrentState == GameState.Victory) return;
            IsOutcomeLocked = true;
            StartCoroutine(GameOverRoutine());
        }

        private IEnumerator GameOverRoutine()
        {
            ShowBanner("나비가 쓰러졌다...", 2.0f);
            SoundManager.Instance?.PlayGameOver();
            yield return new WaitForSeconds(1.5f);
            SetState(GameState.GameOver);
        }

        public void ShowBanner(string message, float duration = 2.5f)
        {
            OnBannerMessage?.Invoke(message, duration);
        }

        public void SetInteractPrompt(bool visible, string text = "")
        {
            OnInteractPromptChanged?.Invoke(visible, text);
        }
    }
}
