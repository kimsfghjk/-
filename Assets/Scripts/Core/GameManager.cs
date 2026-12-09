using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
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

        public GameState CurrentState { get; private set; } = GameState.Title;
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

        public event Action<GameState> OnStateChanged;
        public event Action OnResourcesChanged;
        public event Action<string, float> OnBannerMessage;
        public event Action<bool, string> OnInteractPromptChanged;
        public event Action<string, float, float, bool> OnBossHealthChanged;
        public event Action<bool> OnBossBarVisibilityChanged;

        private bool _bossIntroTriggered;
        private static bool _autoStartOnLoad;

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
            ClearTimeScaleOverrides();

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
            if (boss == null) boss = FindAnyObjectByType<BossAI>();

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
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (!mouse.leftButton.wasPressedThisFrame && !mouse.rightButton.wasPressedThisFrame) return;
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
            ShowBanner("1구간: 골목 입구 — 적대 고양이 3마리를 처치하라!", 3.2f);
            SoundManager.Instance?.PlaySwarmSummon();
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
            SetState(GameState.Playing);
        }

        public void ToggleShop()
        {
            if (CurrentState == GameState.Playing) OpenShop();
            else if (CurrentState == GameState.Shop) CloseShop();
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

        public bool TryBuyPollockWeapon(int cost = 10)
        {
            if (HasPollockWeapon) return false;
            if (!TrySpendBottleCaps(cost)) return false;

            HasPollockWeapon = true;
            if (playerCombat != null)
            {
                playerCombat.EquipPollockWeapon();
            }
            SoundManager.Instance?.PlayShopBuy();
            ShowBanner("북어포 몽둥이 장착! 평타 데미지 +50% & 사거리 증가!", 2.5f);
            OnResourcesChanged?.Invoke();
            return true;
        }

        public bool TryBuyAllyCat(int cost = 15)
        {
            if (AllyCount >= MaxAllyCount) return false;
            if (!TrySpendBottleCaps(cost)) return false;

            AllyCount = Mathf.Min(AllyCount + 1, MaxAllyCount);
            SoundManager.Instance?.PlayShopBuy();
            ShowBanner($"부하 고양이 영입 완료! (냥떼 습격: {AllyCount}마리)", 2.5f);
            OnResourcesChanged?.Invoke();
            return true;
        }

        public bool TryBuyTunaCan(int cost = 5)
        {
            if (!TrySpendBottleCaps(cost)) return false;

            TunaCans++;
            SoundManager.Instance?.PlayShopBuy();
            ShowBanner($"참치캔 구매 완료! (보유: {TunaCans}개, [1]키로 사용)", 2.2f);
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
            float healAmount = player.MaxHP * 0.5f;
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
                SoundManager.Instance?.PlayBossRoar();
                cameraController?.Shake(0.35f, 0.3f);
            }
        }

        public void SpawnBottleCapDrop(Vector3 position, int capValue = 10)
        {
            Vector3 spawnPos = position + Vector3.up * 0.6f;
            if (bottleCapTemplate != null)
            {
                GameObject drop = Instantiate(bottleCapTemplate, spawnPos, Quaternion.identity);
                drop.SetActive(true);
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
            }
        }

        public void TriggerBossIntro(BossAI targetBoss)
        {
            if (_bossIntroTriggered || CurrentState != GameState.Playing) return;
            _bossIntroTriggered = true;
            boss = targetBoss;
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

            ShowBanner("최종 보스 '뚱호' 등장!! 골목대장 쟁탈전 시작!", 3.0f);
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
            IsBossFightActive = false;
            StartCoroutine(VictoryRoutine());
        }

        private IEnumerator VictoryRoutine()
        {
            ShowBanner("뚱호가 백기를 들었다!! 항복 선언!", 2.5f);
            SoundManager.Instance?.PlayVictory();
            cameraController?.Shake(0.5f, 0.4f);

            RequestTimeScale("Victory", 0.45f);
            yield return new WaitForSecondsRealtime(1.6f);
            ReleaseTimeScale("Victory");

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
