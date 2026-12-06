using System;
using System.Collections;
using UnityEngine;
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

        public event Action<GameState> OnStateChanged;
        public event Action OnResourcesChanged;
        public event Action<string, float> OnBannerMessage;
        public event Action<bool, string> OnInteractPromptChanged;
        public event Action<string, float, float, bool> OnBossHealthChanged;
        public event Action<bool> OnBossBarVisibilityChanged;

        private bool _bossIntroTriggered;
        private static bool _autoStartOnLoad;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            BottleCaps = startingBottleCaps;
            TunaCans = startingTunaCans;
            AllyCount = Mathf.Clamp(startingAllyCount, 1, MaxAllyCount);
            HasPollockWeapon = false;
            IsBarricadeOpen = false;
            IsBossFightActive = false;
            Time.timeScale = 1f;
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
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (CurrentState == GameState.Playing || CurrentState == GameState.BossIntro)
            {
                ElapsedPlayTime += Time.deltaTime;
            }
        }

        public void SetState(GameState newState)
        {
            CurrentState = newState;
            UpdateCursorForState(newState);
            OnStateChanged?.Invoke(newState);
        }

        private void UpdateCursorForState(GameState state)
        {
            bool lockCursor = (state == GameState.Playing);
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
            Time.timeScale = 1f;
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
            if (CurrentState == GameState.Victory || CurrentState == GameState.GameOver) return;
            IsBossFightActive = false;
            StartCoroutine(VictoryRoutine());
        }

        private IEnumerator VictoryRoutine()
        {
            ShowBanner("뚱호가 백기를 들었다!! 항복 선언!", 2.5f);
            SoundManager.Instance?.PlayVictory();
            cameraController?.Shake(0.5f, 0.4f);

            Time.timeScale = 0.45f;
            yield return new WaitForSecondsRealtime(1.6f);
            Time.timeScale = 1f;

            yield return new WaitForSeconds(0.8f);
            OnBossBarVisibilityChanged?.Invoke(false);
            SetState(GameState.Victory);
        }

        public void NotifyPlayerDead()
        {
            if (CurrentState == GameState.GameOver || CurrentState == GameState.Victory) return;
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
