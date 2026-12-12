using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;

namespace Nyangrak
{
    [RequireComponent(typeof(PlayerController))]
    public class PlayerCombat : MonoBehaviour
    {
        [Header("Basic Attack (냥냥펀치)")]
        [SerializeField] private float basePunchDamage = 18f;
        [SerializeField] private float basePunchRange = 2.2f;
        [SerializeField] private float pollockDamageMult = NyangrakGameplayRules.DefaultPollockDamageMultiplier;
        [SerializeField] private float pollockRangeBonus = 0.85f;
        [SerializeField] private float attackCooldown = 0.32f;
        [SerializeField] private float comboResetTime = 1.0f;

        [Header("Skill Cooldowns")]
        [SerializeField] private float qCooldown = 5f;
        [SerializeField] private float eCooldown = 8f;
        [SerializeField] private float rCooldown = 10f;

        [Header("Ultimate (F: 냥떼 습격)")]
        [SerializeField] private float allyDuration = 5f;

        [Header("Kung Fu Skills")]
        [SerializeField] private float heavyKickCooldown = 0.75f;
        [SerializeField] private float parryCooldown = 4.5f;
        [SerializeField] private float hurricaneCooldown = 7.0f;

        [Header("스킬 밸런스")]
        [Tooltip("천강/벽차기 급강하 기본 데미지")]
        [SerializeField] private float diveKickDamage = 30f;
        [Tooltip("벽 달리기 중 급강하 데미지 배율")]
        [SerializeField] private float wallDiveBonusMult = 1.3f;
        [SerializeField] private float craneKickDamage = 28f;
        [SerializeField] private float sweepKickDamage = 24f;
        [SerializeField] private float parryCounterDamage = 42f;
        [SerializeField] private float parryPulseDamage = 14f;
        [SerializeField] private float hurricaneFinisherDamage = 26f;
        [SerializeField] private float hurricaneTickDamage = 15f;
        [SerializeField] private float flurryHitDamage = 12f;
        [Tooltip("북어포 장착 시 냥냥난무 타당 데미지")]
        [SerializeField] private float flurryPollockHitDamage = 16f;
        [SerializeField] private float bellySlamDamage = 35f;
        [Tooltip("배치기 기절 시간(초)")]
        [SerializeField] private float bellySlamStunDuration = 1.5f;
        [SerializeField] private float laserTickInterval = 0.15f;
        [SerializeField] private float laserRange = 14f;
        [SerializeField] private float laserDamagePerTick = 11f;
        [Tooltip("북어포 장착 시 스킬 데미지 배율 (펀치는 pollockDamageMult 사용)")]
        [SerializeField] private float pollockSkillDamageMult = 1.25f;

        [Header("Combo & Buffs")]
        [SerializeField] private float comboDecayDuration = 3.6f;
        [SerializeField] private float punchInputBufferWindow = 0.22f;
        [SerializeField] private float skillInputBufferWindow = 0.18f;
        [SerializeField] private float counterBuffDuration = 2.8f;

        [Header("타격감 (Hit Feel)")]
        [Tooltip("히트스톱 기준 스케일. 1에 가까울수록 느리고, 0에 가까울수록 타격이 '붙는다'. (Base hitstop time scale)")]
        [SerializeField] private float hitStopTimeScale = 0.025f;
        [Tooltip("히트스톱 해제 후 1배속으로 탄성 복귀하는 램프 시간(초). (Elastic ramp-out duration)")]
        [SerializeField] private float hitStopRampDuration = 0.032f;
        [Tooltip("1·2타 정권/호권 히트스톱(초). (Light punch hitstop)")]
        [SerializeField] private float lightPunchHitStop = 0.042f;
        [Tooltip("3타 선풍각 히트스톱(초). (Spin kick hitstop)")]
        [SerializeField] private float spinKickHitStop = 0.062f;
        [Tooltip("4타 발경장 피니셔 히트스톱(초). (Palm finisher hitstop)")]
        [SerializeField] private float finisherHitStop = 0.095f;
        [Tooltip("냥냥난무 1~4타 틱 히트스톱(초). (Flurry tick hitstop)")]
        [SerializeField] private float flurryTickHitStop = 0.018f;
        [Tooltip("냥냥난무 5타 피니셔 히트스톱(초). (Flurry finisher hitstop)")]
        [SerializeField] private float flurryFinisherHitStop = 0.068f;
        [Tooltip("중형 스킬(급강하/학권/지당/반격장/용권/배치기) 히트스톱(초). (Heavy skill hitstop)")]
        [SerializeField] private float heavySkillHitStop = 0.072f;
        [Tooltip("벽차기 급강하 히트스톱 배율(heavySkillHitStop에 곱함). (Wall dive hitstop multiplier)")]
        [SerializeField] private float wallDiveHitStopMult = 1.25f;
        [Tooltip("카운터 강타 히트스톱(초). (Counter critical hitstop)")]
        [SerializeField] private float counterCritHitStop = 0.082f;
        [Tooltip("막타(적 처치) 추가 히트스톱(초). (Kill blow bonus hitstop)")]
        [SerializeField] private float killBonusHitStop = 0.050f;

        [Tooltip("1·2타 FOV 펀치(도). (Light punch FOV delta)")]
        [SerializeField] private float lightPunchFovDelta = -2.0f;
        [Tooltip("1·2타 FOV 복귀 시간(초). (Light punch FOV duration)")]
        [SerializeField] private float lightPunchFovDuration = 0.12f;
        [Tooltip("3타 FOV 펀치(도). (Spin kick FOV delta)")]
        [SerializeField] private float spinKickFovDelta = -3.8f;
        [Tooltip("3타 FOV 복귀 시간(초). (Spin kick FOV duration)")]
        [SerializeField] private float spinKickFovDuration = 0.18f;
        [Tooltip("4타 FOV 펀치(도). (Palm finisher FOV delta)")]
        [SerializeField] private float finisherFovDelta = -6.8f;
        [Tooltip("4타 FOV 복귀 시간(초). (Palm finisher FOV duration)")]
        [SerializeField] private float finisherFovDuration = 0.26f;
        [Tooltip("막타 FOV 펀치(도). (Kill blow FOV delta)")]
        [SerializeField] private float killFovDelta = -5.2f;
        [Tooltip("막타 FOV 복귀 시간(초). (Kill blow FOV duration)")]
        [SerializeField] private float killFovDuration = 0.22f;

        [Tooltip("1·2타 히트 롤(도, 좌우 교차). (Light punch hit roll degrees)")]
        [SerializeField] private float lightPunchRollDeg = 1.35f;
        [Tooltip("3타 히트 롤(도). (Spin kick hit roll degrees)")]
        [SerializeField] private float spinKickRollDeg = 2.4f;
        [Tooltip("4타 히트 롤(도). (Palm finisher hit roll degrees)")]
        [SerializeField] private float finisherRollDeg = 3.2f;
        [Tooltip("냥냥난무 틱 롤 배율(lightPunchRollDeg에 곱함). (Flurry tick roll multiplier)")]
        [SerializeField] private float flurryTickRollMult = 0.65f;

        [Tooltip("중형 스킬 카메라 킥 거리(미터). (Heavy skill kick distance)")]
        [SerializeField] private float heavySkillKickDistance = 0.26f;
        [Tooltip("중형 스킬 FOV 펀치(도). (Heavy skill FOV delta)")]
        [SerializeField] private float heavySkillFovDelta = -4.5f;
        [Tooltip("중형 스킬 FOV 복귀 시간(초). (Heavy skill FOV duration)")]
        [SerializeField] private float heavySkillFovDuration = 0.20f;
        [Tooltip("중형 스킬 히트 롤(도). (Heavy skill hit roll degrees)")]
        [SerializeField] private float heavySkillRollDeg = 1.8f;
        [Tooltip("중형 스킬 셰이크 지속(초). (Heavy skill shake duration)")]
        [SerializeField] private float heavySkillShakeDuration = 0.22f;
        [Tooltip("중형 스킬 셰이크 강도. (Heavy skill shake magnitude)")]
        [SerializeField] private float heavySkillShakeMagnitude = 0.24f;
        [Tooltip("중형 스킬 임팩트 플래시 스케일. (Heavy skill impact flash scale)")]
        [SerializeField] private float heavySkillFlashScale = 1.4f;

        [Tooltip("1·2타 카메라 킥 거리(미터). (Light punch kick distance)")]
        [SerializeField] private float lightPunchKickDistance = 0.16f;
        [Tooltip("1·2타 셰이크 지속(초). (Light punch shake duration)")]
        [SerializeField] private float lightPunchShakeDuration = 0.10f;
        [Tooltip("1·2타 셰이크 강도. (Light punch shake magnitude)")]
        [SerializeField] private float lightPunchShakeMagnitude = 0.09f;
        [Tooltip("3타 카메라 킥 거리(미터). (Spin kick kick distance)")]
        [SerializeField] private float spinKickKickDistance = 0.22f;
        [Tooltip("3타 셰이크 지속(초). (Spin kick shake duration)")]
        [SerializeField] private float spinKickShakeDuration = 0.18f;
        [Tooltip("3타 셰이크 강도. (Spin kick shake magnitude)")]
        [SerializeField] private float spinKickShakeMagnitude = 0.20f;
        [Tooltip("4타 카메라 킥 거리(미터). (Palm finisher kick distance)")]
        [SerializeField] private float finisherKickDistance = 0.30f;
        [Tooltip("4타 셰이크 지속(초). (Palm finisher shake duration)")]
        [SerializeField] private float finisherShakeDuration = 0.24f;
        [Tooltip("4타 셰이크 강도. (Palm finisher shake magnitude)")]
        [SerializeField] private float finisherShakeMagnitude = 0.26f;
        [Tooltip("냥냥난무 셰이크 지속(초). (Flurry shake duration)")]
        [SerializeField] private float flurryShakeDuration = 0.08f;
        [Tooltip("냥냥난무 셰이크 강도. (Flurry shake magnitude)")]
        [SerializeField] private float flurryShakeMagnitude = 0.11f;
        [Tooltip("냥냥난무 5타 FOV 펀치(도). (Flurry finisher FOV delta)")]
        [SerializeField] private float flurryFinisherFovDelta = -4f;
        [Tooltip("냥냥난무 5타 FOV 복귀 시간(초). (Flurry finisher FOV duration)")]
        [SerializeField] private float flurryFinisherFovDuration = 0.20f;

        [Tooltip("막타 카메라 킥 거리(미터). (Kill blow kick distance)")]
        [SerializeField] private float killKickDistance = 0.24f;
        [Tooltip("막타 셰이크 지속(초). (Kill blow shake duration)")]
        [SerializeField] private float killShakeDuration = 0.20f;
        [Tooltip("막타 셰이크 강도. (Kill blow shake magnitude)")]
        [SerializeField] private float killShakeMagnitude = 0.22f;
        [Tooltip("막타 임팩트 플래시 스케일. (Kill blow impact flash scale)")]
        [SerializeField] private float killFlashScale = 1.55f;
        [Tooltip("막타 히트 링 스케일. (Kill blow hit ring scale)")]
        [SerializeField] private float killRingScale = 2.4f;

        public float QCooldown => qCooldown;
        public float QRemaining { get; private set; }
        public float ECooldown => eCooldown;
        public float ERemaining { get; private set; }
        public float RCooldown => rCooldown;
        public float RRemaining { get; private set; }
        public float HeavyKickCooldown => heavyKickCooldown;
        public float HeavyKickRemaining { get; private set; }
        public float ParryCooldown => parryCooldown;
        public float ParryRemaining { get; private set; }
        public float HurricaneCooldown => hurricaneCooldown;
        public float HurricaneRemaining { get; private set; }
        public float FGauge { get; private set; }
        public float MaxFGauge => NyangrakGameplayRules.MaxFGauge;
        public bool IsFReady => FGauge >= MaxFGauge;
        public bool HasPollockWeapon { get; private set; }

        // ---- HUD가 읽는 실시간 콤보/버프 상태 ----
        public int ComboCount { get; private set; }
        public float ComboTimerNormalized => _comboDecayTimer > 0f
            ? Mathf.Clamp01(_comboDecayTimer / Mathf.Max(0.01f, comboDecayDuration))
            : 0f;
        public bool HasCounterBuff => _counterBuffTimer > 0f;
        public float PerfectDodgeBannerTimer { get; private set; }

        /// <summary>스킬 입력 큐. 스킬/공격 락 중에 눌러도 락이 풀리는 순간 즉시 발동한다.</summary>
        private enum BufferedSkill
        {
            None,
            HeavyKick,
            Q,
            E,
            R,
            C,
            V
        }

        private PlayerController _player;
        private CatProceduralAnimator _animator;
        private LineRenderer _laserLine;
        private LineRenderer _laserCoreLine;
        private Material _laserMaterial;
        private Material _laserCoreMaterial;

        private float _attackTimer;
        private int _comboIndex;
        private float _comboResetTimer;
        private bool _isExecutingSkill;
        private Coroutine _hitStopCoroutine;

        // ---- 히트스톱 업그레이드 상태: 진행 중 히트스톱을 끊지 않고 강한 타격이 이어 올린다 ----
        private float _hitStopEndRealtime;
        private float _hitStopTargetScale = 1f;
        private bool _isHitStopActive;

        // ---- 접촉점/막타(적 처치) 추적: 실제 적 히트 포인트에서 VFX·카메라 피드백을 재생한다 ----
        private Vector3 _lastHitContactPoint;
        private Vector3 _lastKillContactPoint;
        private bool _lastHitAnyKilled;

        private float _comboDecayTimer;
        private float _bufferedPunchTimer;
        private float _counterBuffTimer;
        private bool _parryCounterTriggered;
        private Coroutine _parryStanceCoroutine;

        // ---- 스킬/펀치 코루틴 중복 실행 방지 ----
        private Coroutine _activeSkillCoroutine;
        private Coroutine _activePunchCoroutine;
        private int _activeSkillToken;

        // ---- Zero-GC 판정용 재사용 버퍼 ----
        private readonly Collider[] _overlapBuffer = new Collider[64];
        private readonly Collider[] _targetingBuffer = new Collider[24];
        private readonly HashSet<IDamageable> _tempHitSet = new HashSet<IDamageable>();
        private readonly HashSet<IDamageable> _tempSeenSet = new HashSet<IDamageable>();
        private readonly HashSet<IDamageable> _laserHitSet = new HashSet<IDamageable>();
        private readonly RaycastHit[] _spawnProbeHits = new RaycastHit[12];

        private BufferedSkill _bufferedSkill = BufferedSkill.None;
        private float _bufferedSkillTimer;

        private void Awake()
        {
            _player = GetComponent<PlayerController>();
            _animator = GetComponent<CatProceduralAnimator>();
            SetupLaserRenderer();
        }

        private void Start()
        {
            if (_player != null) _player.OnPerfectDodge += HandlePerfectDodge;
            if (_player != null) _player.OnParrySuccess += HandleParrySuccess;
            if (_player != null) _player.OnActionInterrupted += HandleActionInterrupted;
        }

        private void OnDestroy()
        {
            if (_player != null) _player.OnPerfectDodge -= HandlePerfectDodge;
            if (_player != null) _player.OnParrySuccess -= HandleParrySuccess;
            if (_player != null) _player.OnActionInterrupted -= HandleActionInterrupted;

            // 빔 머티리얼은 런타임 생성물이므로 직접 정리한다.
            if (_laserMaterial != null) Destroy(_laserMaterial);
            if (_laserCoreMaterial != null) Destroy(_laserCoreMaterial);
        }

        private void OnDisable()
        {
            // HitStop 도중 오브젝트가 꺼지면 Time.timeScale이 얼어버리므로 상태와 키를 모두 회수한다.
            if (_hitStopCoroutine != null)
            {
                StopCoroutine(_hitStopCoroutine);
                _hitStopCoroutine = null;
                if (GameManager.Instance != null) GameManager.Instance.ReleaseTimeScale(NyangrakTimeScaleKeys.HitStop);
                else Time.timeScale = 1f;
            }
            _isHitStopActive = false;
            _hitStopEndRealtime = 0f;
            _hitStopTargetScale = 1f;
        }

        /// <summary>
        /// 진행 중인 스킬/펀치/패링 코루틴을 모두 정리한다. 토큰을 올려 이전 코루틴이
        /// 뒤늦게 깨어나도 공유 상태(_isExecutingSkill 등)를 건드리지 못하게 한다.
        /// </summary>
        private void CancelActiveCombatActions(bool clearLoopAnim)
        {
            if (_activePunchCoroutine != null)
            {
                StopCoroutine(_activePunchCoroutine);
                _activePunchCoroutine = null;
            }
            if (_activeSkillCoroutine != null)
            {
                StopCoroutine(_activeSkillCoroutine);
                _activeSkillCoroutine = null;
            }
            if (_parryStanceCoroutine != null)
            {
                StopCoroutine(_parryStanceCoroutine);
                _parryStanceCoroutine = null;
            }

            _activeSkillToken++;
            _isExecutingSkill = false;
            _parryCounterTriggered = false;

            if (_laserLine != null) _laserLine.enabled = false;
            if (_laserCoreLine != null) _laserCoreLine.enabled = false;

            _player?.ClearParryWindow();

            // 사망 연출(Dead 루프)은 절대 지우지 않는다.
            if (clearLoopAnim && _player != null && _player.IsAlive)
            {
                _animator?.ClearLoopAction();
            }
        }

        /// <summary>
        /// 스킬을 단일 활성 슬롯으로 시작한다. 진행 중이던 펀치/이전 스킬은 먼저 깔끔히 취소해서
        /// 두 모션이 동시에 터지거나 _isExecutingSkill이 잘못 풀리는 일을 막는다.
        /// </summary>
        private void StartSkillCoroutine(IEnumerator routine)
        {
            if (routine == null) return;

            if (_activePunchCoroutine != null)
            {
                StopCoroutine(_activePunchCoroutine);
                _activePunchCoroutine = null;
            }
            if (_activeSkillCoroutine != null)
            {
                StopCoroutine(_activeSkillCoroutine);
                _activeSkillCoroutine = null;
            }

            _activeSkillToken++;
            _isExecutingSkill = true;
            _activeSkillCoroutine = StartCoroutine(routine);
        }

        private void HandleActionInterrupted()
        {
            CancelActiveCombatActions(_player != null && _player.IsAlive);
        }

        private void HandlePerfectDodge()
        {
            // 반격 자세/스킬/펀치가 남아 있으면 정리하고, 회피가 우선권을 갖게 한다.
            CancelActiveCombatActions(_player != null && _player.IsAlive);

            AddFGauge(18f);
            _counterBuffTimer = counterBuffDuration;
            PerfectDodgeBannerTimer = 1.4f;
        }

        private void SetupLaserRenderer()
        {
            // 고해상도 트레이스 텍스처로 빔을 스트리킹 에너지처럼 보이게 한다.
            // VfxTextureCatalogAsset(단일 진실원 카탈로그)을 우선 조회하고, 없으면 기존 Resources 경로로 폴백한다.
            Texture2D beamTexture = LoadLaserTexture("trace_01", NyangrakResourcePaths.VfxLaserBeamTex);
            Texture2D coreTexture = LoadLaserTexture("light_03", NyangrakResourcePaths.VfxLaserCoreTex);
            // 리소스 누락 시 무음 저하를 막기 위해 경고를 남긴다.
            if (beamTexture == null)
                Debug.LogWarning($"[PlayerCombat] 레이저 빔 텍스처 로드 실패: Resources/{NyangrakResourcePaths.VfxLaserBeamTex}");
            if (coreTexture == null)
                Debug.LogWarning($"[PlayerCombat] 레이저 코어 텍스처 로드 실패: Resources/{NyangrakResourcePaths.VfxLaserCoreTex}");

            GameObject laserObj = new GameObject("LaserHissBeam");
            laserObj.transform.SetParent(transform, false);
            _laserLine = laserObj.AddComponent<LineRenderer>();
            _laserLine.positionCount = 2;
            _laserLine.startWidth = 0.36f;
            _laserLine.endWidth = 0.55f;
            _laserLine.useWorldSpace = true;
            _laserLine.textureMode = LineTextureMode.Stretch;
            _laserMaterial = CreateBeamMaterial(new Color(1f, 0.12f, 0.08f, 1f), beamTexture);
            _laserLine.sharedMaterial = _laserMaterial;
            _laserLine.startColor = new Color(1f, 0.25f, 0.1f, 1f);
            _laserLine.endColor = new Color(1f, 0.05f, 0.2f, 0.9f);
            _laserLine.enabled = false;

            // 내부 흰색 코어 빔 — 레이저를 2중 레이어로 만들어 훨씬 강렬하게 보이게 한다.
            GameObject coreObj = new GameObject("LaserHissCoreBeam");
            coreObj.transform.SetParent(transform, false);
            _laserCoreLine = coreObj.AddComponent<LineRenderer>();
            _laserCoreLine.positionCount = 2;
            _laserCoreLine.startWidth = 0.14f;
            _laserCoreLine.endWidth = 0.2f;
            _laserCoreLine.useWorldSpace = true;
            _laserCoreLine.textureMode = LineTextureMode.Stretch;
            _laserCoreMaterial = CreateBeamMaterial(Color.white, coreTexture);
            _laserCoreLine.sharedMaterial = _laserCoreMaterial;
            _laserCoreLine.startColor = Color.white;
            _laserCoreLine.endColor = new Color(1f, 0.96f, 0.82f, 1f);
            _laserCoreLine.enabled = false;
        }

        /// <summary>
        /// 레이저 빔 텍스처 로드. VfxTextureCatalogAsset 카탈로그를 우선 조회하고,
        /// 카탈로그/키가 없으면 기존 Resources 경로로 폴백한다.
        /// </summary>
        private static Texture2D LoadLaserTexture(string catalogKey, string fallbackResourcesPath)
        {
            VfxTextureCatalogAsset catalog = Resources.Load<VfxTextureCatalogAsset>(NyangrakResourcePaths.VfxTextureCatalogAssetPath);
            if (catalog != null && catalog.TryGetTexture(catalogKey, out Texture2D catalogTexture) && catalogTexture != null)
            {
                return catalogTexture;
            }
            return Resources.Load<Texture2D>(fallbackResourcesPath);
        }

        /// <summary>
        /// 레이저 빔용 가산(additive) 반투명 URP 머티리얼.
        /// 빌드에 베이크된 URP/Unlit 투명 템플릿 배리언트를 쓰므로 텍스처 알파가 살아
        /// 빔 테두리가 딱딱한 검은 사각형으로 보이지 않는다. 상태 설정은
        /// VFXHelper 공용 헬퍼가 단일 진실원으로 담당한다.
        /// </summary>
        private static Material CreateBeamMaterial(Color tint, Texture2D texture)
        {
            return VFXHelper.CreateUrpUnlitTransparentMaterial(tint, true, texture);
        }

        private void Update()
        {
            if (QRemaining > 0f) QRemaining = Mathf.Max(0f, QRemaining - Time.deltaTime);
            if (ERemaining > 0f) ERemaining = Mathf.Max(0f, ERemaining - Time.deltaTime);
            if (RRemaining > 0f) RRemaining = Mathf.Max(0f, RRemaining - Time.deltaTime);
            if (HeavyKickRemaining > 0f) HeavyKickRemaining = Mathf.Max(0f, HeavyKickRemaining - Time.deltaTime);
            if (ParryRemaining > 0f) ParryRemaining = Mathf.Max(0f, ParryRemaining - Time.deltaTime);
            if (HurricaneRemaining > 0f) HurricaneRemaining = Mathf.Max(0f, HurricaneRemaining - Time.deltaTime);
            if (_attackTimer > 0f) _attackTimer = Mathf.Max(0f, _attackTimer - Time.deltaTime);
            if (_comboResetTimer > 0f)
            {
                _comboResetTimer -= Time.deltaTime;
                if (_comboResetTimer <= 0f) _comboIndex = 0;
            }

            // ---- 실시간 콤보 카운터 감쇠 ----
            if (_comboDecayTimer > 0f)
            {
                _comboDecayTimer -= Time.deltaTime;
                if (_comboDecayTimer <= 0f)
                {
                    _comboDecayTimer = 0f;
                    ComboCount = 0;
                }
            }

            // ---- 카운터 크리티컬 버프 / 저스트 회피 배너 / 입력 버퍼 타이머 ----
            if (_counterBuffTimer > 0f) _counterBuffTimer = Mathf.Max(0f, _counterBuffTimer - Time.deltaTime);
            if (PerfectDodgeBannerTimer > 0f) PerfectDodgeBannerTimer = Mathf.Max(0f, PerfectDodgeBannerTimer - Time.deltaTime);
            if (_bufferedPunchTimer > 0f) _bufferedPunchTimer = Mathf.Max(0f, _bufferedPunchTimer - Time.deltaTime);
            if (_bufferedSkillTimer > 0f)
            {
                _bufferedSkillTimer = Mathf.Max(0f, _bufferedSkillTimer - Time.deltaTime);
                if (_bufferedSkillTimer <= 0f) _bufferedSkill = BufferedSkill.None;
            }

            if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing)
                return;
            if (!_player.IsAlive)
            {
                _bufferedPunchTimer = 0f;
                ClearBufferedSkill();
                return;
            }

            bool uiBlocked = IsPointerOverUi();
            bool canAct = !_isExecutingSkill
                && _player.CurrentState != PlayerState.Dodge
                && _player.CurrentState != PlayerState.Hit;

            // F: 냥떼 습격 (버퍼 없이 즉시 — 벽 달리기 중이면 벽 상태를 정리하고 발동)
            if (!uiBlocked && !_isExecutingSkill && NyangrakInput.UltimatePressed && IsFReady)
            {
                CastSwarmUltimate();
                return;
            }

            // 락 중에도 입력을 잃지 않도록 큐에 쌓아 둔다.
            if (!uiBlocked) CaptureSkillInputs();

            if (!canAct) return;

            // 락이 풀린 순간 대기 중이던 스킬 입력을 즉시 발동한다.
            if (TryConsumeBufferedSkill()) return;

            // 공중/벽 달리기 좌클릭: 천강 급강하 (지상 공격 판정보다 먼저 검사)
            if (!uiBlocked
                && NyangrakInput.AttackPressed
                && (_player.IsWallRunning || !_player.IsGrounded))
            {
                StartSkillCoroutine(ExecuteAirDiveKick(_player.IsWallRunning));
                return;
            }

            // Left Click: 냥냥펀치 4-hit Kung Fu combo (0.22s input buffering)
            if (!uiBlocked && NyangrakInput.AttackPressed)
            {
                if (_attackTimer <= 0f) StartPunchRoutine();
                else _bufferedPunchTimer = punchInputBufferWindow;
            }

            // Buffered click fires the next combo hit the instant the cooldown expires.
            if (_bufferedPunchTimer > 0f && _attackTimer <= 0f)
            {
                _bufferedPunchTimer = 0f;
                StartPunchRoutine();
            }
        }

        private void StartPunchRoutine()
        {
            if (_activePunchCoroutine != null) StopCoroutine(_activePunchCoroutine);
            _activePunchCoroutine = StartCoroutine(PerformBasicPunchRoutine());
        }

        private static bool IsPointerOverUi()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject() && Cursor.visible;
        }

        /// <summary>스킬 락 중 눌린 Q/E/R/C/V/우클릭을 0.18초 큐에 보관한다.</summary>
        private void CaptureSkillInputs()
        {
            if (NyangrakInput.FlurryPressed && QRemaining <= 0f) QueueSkill(BufferedSkill.Q);
            if (NyangrakInput.LaserPressed && ERemaining <= 0f) QueueSkill(BufferedSkill.E);
            if (NyangrakInput.SlamPressed && RRemaining <= 0f) QueueSkill(BufferedSkill.R);
            if (NyangrakInput.ParryPressed && ParryRemaining <= 0f) QueueSkill(BufferedSkill.C);
            if (NyangrakInput.HurricanePressed && HurricaneRemaining <= 0f) QueueSkill(BufferedSkill.V);

            if (NyangrakInput.HeavyKickPressed
                && (HeavyKickRemaining <= 0f || _player.IsWallRunning || !_player.IsGrounded))
            {
                QueueSkill(BufferedSkill.HeavyKick);
            }
        }

        private void QueueSkill(BufferedSkill skill)
        {
            _bufferedSkill = skill;
            _bufferedSkillTimer = skillInputBufferWindow;
        }

        private void ClearBufferedSkill()
        {
            _bufferedSkill = BufferedSkill.None;
            _bufferedSkillTimer = 0f;
        }

        private bool TryConsumeBufferedSkill()
        {
            if (_bufferedSkill == BufferedSkill.None || _bufferedSkillTimer <= 0f) return false;

            switch (_bufferedSkill)
            {
                case BufferedSkill.Q:
                    if (QRemaining > 0f) return false;
                    ClearBufferedSkill();
                    StartSkillCoroutine(ExecuteFlurrySkill());
                    return true;
                case BufferedSkill.E:
                    if (ERemaining > 0f) return false;
                    ClearBufferedSkill();
                    StartSkillCoroutine(ExecuteLaserSkill());
                    return true;
                case BufferedSkill.R:
                    if (RRemaining > 0f) return false;
                    ClearBufferedSkill();
                    StartSkillCoroutine(ExecuteBellySlamSkill());
                    return true;
                case BufferedSkill.C:
                    if (ParryRemaining > 0f) return false;
                    ClearBufferedSkill();
                    StartSkillCoroutine(ExecuteTaiChiParry());
                    // 반격 자세 코루틴 핸들도 함께 보관해 HandleParrySuccess가 정확히 정리하게 한다.
                    _parryStanceCoroutine = _activeSkillCoroutine;
                    return true;
                case BufferedSkill.V:
                    if (HurricaneRemaining > 0f) return false;
                    ClearBufferedSkill();
                    StartSkillCoroutine(ExecuteHurricaneKick());
                    return true;
                case BufferedSkill.HeavyKick:
                    if (_player.IsWallRunning || !_player.IsGrounded)
                    {
                        ClearBufferedSkill();
                        StartSkillCoroutine(ExecuteAirDiveKick(_player.IsWallRunning));
                        return true;
                    }
                    if (HeavyKickRemaining > 0f) return false;
                    ClearBufferedSkill();
                    ExecuteHeavyKickFromInput();
                    return true;
            }

            return false;
        }

        private void ExecuteHeavyKickFromInput()
        {
            if (_comboIndex >= 1 && _comboResetTimer > 0f)
            {
                StartSkillCoroutine(ExecuteSweepKick());
                return;
            }
            StartSkillCoroutine(ExecuteCraneKick());
        }

        /// <summary>벽 달리기 상태가 남아 있으면 스킬 시작 전에 정리한다(잔상/스태미나 꼬임 방지).</summary>
        private void EnsureWallRunStopped()
        {
            if (_player != null && _player.IsWallRunning) _player.StopWallRun(true);
        }

        /// <summary>
        /// 히트스톱 요청. 진행 중인 히트스톱이 있으면 끊지 않고 <see cref="NyangrakTimeScaleKeys.HitStop"/>을
        /// 연장·강화한다(더 낮은 스케일 우선). 승리 슬로모/불릿타임 등 외부 타임스케일은 존중한다.
        /// </summary>
        /// <param name="durationSeconds">히트스톱 지속 시간(실시간 초).</param>
        /// <param name="targetScale">목표 스케일. 0 미만이면 <see cref="hitStopTimeScale"/>을 사용한다.</param>
        private void TriggerHitStop(float durationSeconds, float targetScale = -1f)
        {
            if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing) return;
            // 진행 중이 아닐 때는 승리 슬로모/불릿타임을 방해하지 않는다.
            if (!_isHitStopActive && Time.timeScale < 0.5f) return;

            float requestedScale = targetScale >= 0f
                ? Mathf.Clamp(targetScale, 0.01f, 0.5f)
                : Mathf.Clamp(hitStopTimeScale, 0.01f, 0.5f);
            float newEnd = Time.unscaledTime + Mathf.Max(0.005f, durationSeconds);

            if (_isHitStopActive)
            {
                // 강한 타격(카운터 크리티컬·막타 등)은 진행 중 히트스톱을 끊지 않고 이어 올린다.
                _hitStopEndRealtime = Mathf.Max(_hitStopEndRealtime, newEnd);
                _hitStopTargetScale = Mathf.Min(_hitStopTargetScale, requestedScale);
                return;
            }

            if (_hitStopCoroutine != null) StopCoroutine(_hitStopCoroutine);
            _hitStopCoroutine = StartCoroutine(HitStopRoutine(newEnd, requestedScale));
        }

        /// <summary>
        /// 히트스톱 코루틴. [강한 홀드] → [2차 이즈아웃 램프] → [해제] 순서로 동작하며,
        /// 홀드/램프 중이라도 더 강한 타격이 들어오거나 게임 상태가 바뀌면 즉시 반응한다.
        /// </summary>
        private IEnumerator HitStopRoutine(float endRealtime, float targetScale)
        {
            _isHitStopActive = true;
            _hitStopEndRealtime = endRealtime;
            _hitStopTargetScale = targetScale;
            float appliedScale = _hitStopTargetScale;
            float rampElapsed = 0f;

            if (GameManager.Instance != null) GameManager.Instance.RequestTimeScale(NyangrakTimeScaleKeys.HitStop, appliedScale);
            else Time.timeScale = appliedScale;

            while (true)
            {
                if (Time.unscaledTime < _hitStopEndRealtime)
                {
                    // 홀드 구간: 얼어 있는 스케일을 유지하되, 더 강한 타격이 오면 즉시 강화한다.
                    if (_hitStopTargetScale < appliedScale)
                    {
                        appliedScale = _hitStopTargetScale;
                        if (GameManager.Instance != null) GameManager.Instance.RequestTimeScale(NyangrakTimeScaleKeys.HitStop, appliedScale);
                        else Time.timeScale = appliedScale;
                    }
                }
                else
                {
                    // 탄성 램프아웃: 2차 이즈아웃으로 목표 스케일에서 1배속까지 부드럽게 복귀한다.
                    rampElapsed += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(rampElapsed / Mathf.Max(0.001f, hitStopRampDuration));
                    float eased = 1f - (1f - u) * (1f - u);
                    float rampScale = Mathf.Lerp(appliedScale, 1f, eased);
                    if (GameManager.Instance != null) GameManager.Instance.RequestTimeScale(NyangrakTimeScaleKeys.HitStop, rampScale);
                    else Time.timeScale = rampScale;

                    // 램프 도중 다시 강한 타격이 들어와 연장되면 홀드 단계로 되돌리고 타임스케일을 즉시 재고정한다.
                    if (Time.unscaledTime < _hitStopEndRealtime)
                    {
                        rampElapsed = 0f;
                        appliedScale = _hitStopTargetScale;
                        if (GameManager.Instance != null) GameManager.Instance.RequestTimeScale(NyangrakTimeScaleKeys.HitStop, appliedScale);
                        else Time.timeScale = appliedScale;
                        continue;
                    }
                    if (u >= 1f) break;
                }

                // 일시정지/승리/게임오버 등으로 상태가 바뀌면 즉시 정리한다.
                if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing) break;
                yield return null;
            }

            if (GameManager.Instance != null) GameManager.Instance.ReleaseTimeScale(NyangrakTimeScaleKeys.HitStop);
            else Time.timeScale = 1f;
            _isHitStopActive = false;
            _hitStopEndRealtime = 0f;
            _hitStopTargetScale = 1f;
            _hitStopCoroutine = null;
        }

        // ==================== 접촉점 · 막타(적 처치) 추적 ====================

        /// <summary>판정 시작 시 추적 상태를 초기화한다. 폴백 접촉점은 판정 중심(공기 허공)이다.</summary>
        private void BeginHitTracking(Vector3 fallbackContact)
        {
            _lastHitContactPoint = fallbackContact;
            _lastKillContactPoint = fallbackContact;
            _lastHitAnyKilled = false;
        }

        /// <summary>개별 대상에게 데미지를 적용하고 실제 접촉점과 막타 여부를 기록한다.</summary>
        private void ApplyDamageToTarget(IDamageable target, float damage, Vector3 contactPoint, Vector3 knockback,
            float stunDuration, bool isStagger)
        {
            bool wasAlive = target.IsAlive;
            target.TakeDamage(damage, contactPoint, knockback, stunDuration, isStagger);
            _lastHitContactPoint = contactPoint;
            if (wasAlive && !target.IsAlive)
            {
                _lastHitAnyKilled = true;
                _lastKillContactPoint = contactPoint;
            }
        }

        /// <summary>이번 판정에서 막타가 있었으면 킬블로우 피드백을 재생하고 기록을 비운다.</summary>
        private void PlayKillBlowFeedbackIfAny()
        {
            if (!_lastHitAnyKilled) return;
            _lastHitAnyKilled = false;
            ApplyKillBlowFeedback(_lastKillContactPoint);
        }

        /// <summary>
        /// 막타 연출: 추가 히트스톱 + 황금 임팩트 플래시/링 + 카메라 펀치로 적을 쓰러뜨린 타격의 무게를 강조한다.
        /// </summary>
        private void ApplyKillBlowFeedback(Vector3 contactPos)
        {
            TriggerHitStop(killBonusHitStop, Mathf.Max(0.015f, hitStopTimeScale * 0.7f));
            VFXHelper.SpawnImpactFlashCross(contactPos, NyangrakColors.KungFuGold, killFlashScale);
            VFXHelper.SpawnHitRing(contactPos, NyangrakColors.KungFuGold, killRingScale);
            float killRoll = (Random.value < 0.5f ? -1f : 1f) * finisherRollDeg * 0.85f;
            GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * killKickDistance,
                killFovDelta, killFovDuration, killRoll, killShakeDuration, killShakeMagnitude);
        }

        public void EquipPollockWeapon()
        {
            HasPollockWeapon = true;
            _animator?.SetPollockEquipped(true);
            VFXHelper.SpawnHitSpark(transform.position + Vector3.up * 1.2f, new Color(1f, 0.85f, 0.35f), 16);
        }

        public void AddFGauge(float amount)
        {
            if (amount <= 0f) return;
            bool wasReady = IsFReady;
            FGauge = Mathf.Clamp(FGauge + amount, 0f, MaxFGauge);
            if (!wasReady && IsFReady)
            {
                string ultimateLabel = NyangrakInput.GetDisplayLabel("SkillUltimate", NyangrakGameplayRules.KeyLabelUltimate);
                GameManager.Instance?.ShowBanner($"필살기 충전 완료!! [{ultimateLabel}] 냥떼 습격 발동 가능!", 2.5f);
                SoundManager.Instance?.PlayPickup();
            }
        }

        private IEnumerator PerformBasicPunchRoutine()
        {
            EnsureWallRunStopped();
            TryFaceNearestEnemy();
            _comboIndex = (_comboIndex % NyangrakGameplayRules.ComboStepCount) + 1;
            int step = _comboIndex;
            _comboResetTimer = comboResetTime;

            // 3타(선풍각) / 4타(발경장)는 쿨다운과 모션 길이가 다르다.
            _attackTimer = step == 3 ? attackCooldown * 1.15f
                : step == 4 ? attackCooldown * 1.55f
                : attackCooldown;

            CatAnimationAction animAction = step == 1 ? CatAnimationAction.Punch1
                : step == 2 ? CatAnimationAction.Punch2
                : step == 3 ? CatAnimationAction.KungFuSpinKick
                : CatAnimationAction.KungFuPalm;

            float animDuration = step == 3 ? 0.40f : step == 4 ? 0.48f : 0.30f;
            float lockDuration = step == 3 ? 0.30f : step == 4 ? 0.38f : 0.24f;
            float lungeSpeed = step == 3 ? 5.2f : step == 4 ? 6.8f : 4.5f;
            float lungeTime = step == 3 ? 0.15f : step == 4 ? 0.18f : 0.12f;

            _player.ApplyActionLock(PlayerState.Attack, lockDuration, step <= 2);
            _player.LaunchForwardImpulse(transform.forward * lungeSpeed, lungeTime);
            _animator?.PlayAction(animAction, animDuration);

            // Sync hit & slash arc to the exact strike frame after brief anticipation!
            float windup = step == 3 ? 0.11f : step == 4 ? 0.15f : 0.07f;
            if (step == 4)
            {
                // 발경장 기 모으기: 손바닥에 황금 기운이 모여든다.
                VFXHelper.SpawnSkillCastBurst(transform.position, NyangrakColors.KungFuGold, 2.2f);
                SoundManager.Instance?.PlaySkillCast();
            }
            yield return new WaitForSeconds(windup);

            // Windup 도중 회피/피격/사망/스킬 발동으로 끊겼다면 히트 판정을 내지 않는다.
            if (!_player.IsAlive
                || _player.CurrentState == PlayerState.Dodge
                || _player.CurrentState == PlayerState.Hit
                || _isExecutingSkill) yield break;

            if (step == 3)
            {
                // ---- 3타: 선풍각 360° 돌려차기 ----
                SoundManager.Instance?.PlayKungFuKick();
                VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.9f, transform.forward, new Color(0.32f, 1f, 0.80f), 8);

                Vector3 spinCenter = transform.position + Vector3.up * 1.0f + transform.forward * 0.55f;
                float spinRadius = HasPollockWeapon ? 2.8f : 2.55f;
                VFXHelper.SpawnSlashArc(spinCenter, transform.rotation, new Color(0.32f, 1f, 0.80f), 1.65f, 0f, 2);
                VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(0.32f, 1f, 0.80f), 2.3f);

                int spinHits = HitEnemiesInSphere(spinCenter, spinRadius, basePunchDamage * 1.35f * (HasPollockWeapon ? pollockDamageMult : 1f),
                    transform.forward * 4.8f, 0f, true, 15f);

                if (spinHits > 0)
                {
                    Vector3 contactPos = _lastHitContactPoint;
                    TriggerHitStop(spinKickHitStop);
                    VFXHelper.SpawnHitBurstDirectional(contactPos, transform.forward, new Color(0.32f, 1f, 0.80f), 10);
                    VFXHelper.SpawnHitRing(contactPos, new Color(0.32f, 1f, 0.80f), 2.3f);
                    VFXHelper.SpawnImpactFlashCross(contactPos, new Color(0.32f, 1f, 0.80f), 1.25f);
                    VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, HasPollockWeapon ? "북어 선풍각!" : "선풍각!", new Color(0.4f, 1f, 0.82f), 1.2f);
                    GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * spinKickKickDistance,
                        spinKickFovDelta, spinKickFovDuration, spinKickRollDeg, spinKickShakeDuration, spinKickShakeMagnitude);
                }

                yield break;
            }

            if (step == 4)
            {
                // ---- 4타 피니셔: 마보 촌경 발경장 ----
                SoundManager.Instance?.PlayKungFuPalm();

                float dmg = basePunchDamage * 1.75f * (HasPollockWeapon ? pollockDamageMult : 1f);
                // 손바닥 앞 + 치파 끝자락 두 판정을 하나의 HashSet으로 합쳐 같은 적을 두 번 때리지 않는다.
                Vector3 palmCenter = transform.position + Vector3.up * 1.15f + transform.forward * 1.65f;

                VFXHelper.SpawnChiWave(palmCenter, transform.forward, NyangrakColors.KungFuGold, 4.6f);
                VFXHelper.SpawnShockwaveRing(transform.position + transform.forward * 1.3f, new Color(1f, 0.78f, 0.22f), 2.9f);
                VFXHelper.SpawnDustPuff(transform.position + transform.forward * 1.35f);
                VFXHelper.SpawnSlashArc(palmCenter, transform.rotation, NyangrakColors.KungFuGold, 1.45f, 0f, 2);
                VFXHelper.SpawnImpactCraterFlash(palmCenter, NyangrakColors.KungFuGold, 3.4f);
                VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.9f, transform.forward, NyangrakColors.KungFuGold, 10);

                int palmHits = HitEnemiesInTwoSpheres(palmCenter, 2.05f, palmCenter + transform.forward * 1.35f, 1.7f,
                    dmg, transform.forward * 9.5f, 0.6f, true, 20f);

                if (palmHits > 0)
                {
                    Vector3 contactPos = _lastHitContactPoint;
                    TriggerHitStop(finisherHitStop);
                    SoundManager.Instance?.PlayHeavyImpact();
                    VFXHelper.SpawnHitBurstDirectional(contactPos, transform.forward, NyangrakColors.KungFuGold, 14);
                    VFXHelper.SpawnHitRing(contactPos, NyangrakColors.KungFuGold, 2.7f);
                    VFXHelper.SpawnImpactFlashCross(contactPos, NyangrakColors.KungFuGold, 1.65f);
                    GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * finisherKickDistance,
                        finisherFovDelta, finisherFovDuration, finisherRollDeg, finisherShakeDuration, finisherShakeMagnitude);
                    VFXHelper.SpawnFloatingText(contactPos + Vector3.up * 1.3f, "촌경 발경!!", new Color(1f, 0.85f, 0.28f), 1.35f);
                }

                yield break;
            }

            // ---- 1 / 2타: 정권 · 호권 ----
            SoundManager.Instance?.PlayPunch(step);

            float punchDmg = basePunchDamage * (HasPollockWeapon ? pollockDamageMult : 1f);
            float punchRange = basePunchRange + (HasPollockWeapon ? pollockRangeBonus : 0f);
            float radius = HasPollockWeapon ? 1.65f : 1.35f;

            Vector3 hitCenter = transform.position + Vector3.up * 1.15f + transform.forward * (punchRange * 0.55f);
            Color slashColor = HasPollockWeapon
                ? new Color(1f, 0.84f, 0.25f)
                : new Color(1f, 0.92f, 0.72f);
            float tilt = step == 1 ? -24f : 24f;
            VFXHelper.SpawnSlashArc(hitCenter, transform.rotation, slashColor, HasPollockWeapon ? 1.45f : 1.15f, tilt, HasPollockWeapon ? 1 : 2);

            // 맨손 1·2타는 웹 슬래시 아트로 발톱 자국을 또렷하게 남긴다.
            if (!HasPollockWeapon)
            {
                VFXHelper.SpawnClawSlash(hitCenter, transform.rotation, slashColor, 1.5f,
                    step == 1 ? -28f : 28f);
            }

            int hits = HitEnemiesInSphere(hitCenter, radius, punchDmg, transform.forward * 2.8f, 0f, false, 12f);

            if (hits > 0)
            {
                Vector3 contactPos = _lastHitContactPoint;
                TriggerHitStop(lightPunchHitStop);
                VFXHelper.SpawnHitBurstDirectional(contactPos, transform.forward, slashColor, 10);
                VFXHelper.SpawnHitRing(contactPos, HasPollockWeapon ? new Color(1f, 0.88f, 0.4f) : new Color(1f, 0.92f, 0.7f), 1.5f);
                VFXHelper.SpawnImpactFlashCross(contactPos, slashColor, HasPollockWeapon ? 1.15f : 0.92f);
                float punchRoll = step == 1 ? -lightPunchRollDeg : lightPunchRollDeg;
                GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * lightPunchKickDistance,
                    lightPunchFovDelta, lightPunchFovDuration, punchRoll, lightPunchShakeDuration, lightPunchShakeMagnitude);

                if (HasPollockWeapon)
                {
                    VFXHelper.SpawnFloatingText(contactPos + Vector3.up * 0.7f, "북어 퍽!", new Color(1f, 0.85f, 0.35f));
                }
            }
        }

        private IEnumerator ExecuteAirDiveKick(bool fromWallRun = false)
        {
            int myToken = _activeSkillToken;

            // 벽 점프 연출에 쓸 법선은 StopWallRun이 지우기 전에 확보한다.
            Vector3 wallNormal = _player.WallNormal;
            if (_player.IsWallRunning) _player.StopWallRun(true);

            TryFaceNearestEnemy(fromWallRun ? 8.5f : 6.5f);

            _player.ApplyActionLock(PlayerState.Skill, 0.65f, false);
            _animator?.SetLoopAction(CatAnimationAction.KungFuAirDiveKick);

            if (fromWallRun)
            {
                // 벽차기 급강하: 벽을 박차고 더 멀리, 더 빠르게 내려꽂는다.
                Vector3 burstNormal = wallNormal.sqrMagnitude > 0.0001f ? wallNormal.normalized : -transform.forward;
                VFXHelper.SpawnWallJumpBurst(transform.position, burstNormal, new Color(0.4f, 0.95f, 1f));
                VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.9f, transform.forward, new Color(0.38f, 0.98f, 1f), 10);
                SoundManager.Instance?.PlayWallJump();
                SoundManager.Instance?.PlayKungFuKick();
                VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(0.4f, 0.95f, 1f, 0.7f));

                _player.SetVerticalVelocity(-17.5f);
                _player.LaunchForwardImpulse(transform.forward * 12.5f, 0.42f);
            }
            else
            {
                SoundManager.Instance?.PlayKungFuKick();
                VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(1f, 0.85f, 0.25f, 0.65f));

                _player.SetVerticalVelocity(-16.5f);
                _player.LaunchForwardImpulse(transform.forward * 10.5f, 0.38f);
            }

            Color diveColor = fromWallRun ? new Color(0.5f, 1f, 1f) : new Color(1f, 0.82f, 0.25f);

            float elapsed = 0f;
            float nextSpeedLineTime = 0f;
            while (!_player.IsGrounded && elapsed < 0.52f && _player.IsAlive)
            {
                elapsed += Time.deltaTime;

                // 급강하 내내 속도선을 뿌려 낙하감을 강조한다.
                if (elapsed >= nextSpeedLineTime)
                {
                    nextSpeedLineTime = elapsed + 0.11f;
                    VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.9f, transform.forward, diveColor, 6);
                }

                // 적 머리 위에 닿는 순간 착지 판정을 터뜨려, 적을 지나쳐 날아가는 것을 막는다.
                if (elapsed >= 0.04f)
                {
                    int nearCount = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 0.7f, 1.55f, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
                    bool enemyUnderneath = false;
                    for (int n = 0; n < nearCount; n++)
                    {
                        Collider nearCol = _overlapBuffer[n];
                        if (nearCol == null) continue;
                        if (nearCol.transform.IsChildOf(transform)) continue;
                        IDamageable nearTarget = nearCol.GetComponentInParent<IDamageable>();
                        if (nearTarget != null && nearTarget.IsAlive)
                        {
                            enemyUnderneath = true;
                            break;
                        }
                    }
                    if (enemyUnderneath) break;
                }

                yield return null;
            }

            if (!_player.IsAlive)
            {
                // 사망 시에는 Dead 루프를 유지한다.
                if (myToken == _activeSkillToken)
                {
                    _isExecutingSkill = false;
                    _activeSkillCoroutine = null;
                }
                yield break;
            }

            // ---- 착지 충격 ----
            SoundManager.Instance?.PlayKungFuPalm();
            SoundManager.Instance?.PlayHeavyImpact();
            Vector3 impactPos = transform.position + transform.forward * 0.35f;
            float impactRadius = fromWallRun ? 3.6f : 3.2f;
            VFXHelper.SpawnShockwaveRing(impactPos, diveColor, fromWallRun ? 3.8f : 3.4f);
            VFXHelper.SpawnImpactCraterFlash(impactPos, diveColor, impactRadius);
            VFXHelper.SpawnDustPuff(impactPos);
            VFXHelper.SpawnSlashArc(impactPos + Vector3.up * 0.5f, transform.rotation, diveColor, 1.8f, 88f, 2);

            // 벽차기 급강하는 wallDiveBonusMult배 피해에 판정/게이지 회수까지 커진다.
            float diveDamage = fromWallRun ? diveKickDamage * wallDiveBonusMult : diveKickDamage;
            int hits = HitEnemiesInSphere(impactPos + Vector3.up * 0.75f, impactRadius,
                diveDamage * (HasPollockWeapon ? pollockSkillDamageMult : 1f),
                transform.forward * (fromWallRun ? 9.5f : 7.5f), 0.75f, true, fromWallRun ? 24f : 18f);

            GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * heavySkillKickDistance,
                heavySkillFovDelta, heavySkillFovDuration, heavySkillRollDeg, heavySkillShakeDuration, heavySkillShakeMagnitude);

            if (hits > 0)
            {
                Vector3 contactPos = _lastHitContactPoint;
                TriggerHitStop(heavySkillHitStop * (fromWallRun ? wallDiveHitStopMult : 1f));
                VFXHelper.SpawnHitBurstDirectional(contactPos, transform.forward, diveColor, fromWallRun ? 16 : 12);
                VFXHelper.SpawnImpactFlashCross(contactPos, diveColor, heavySkillFlashScale);
                VFXHelper.SpawnFloatingText(contactPos + Vector3.up * 2.0f,
                    fromWallRun ? "벽차기 급강하!!" : "천강 급강하!!",
                    fromWallRun ? new Color(0.62f, 1f, 0.92f) : new Color(1f, 0.85f, 0.28f), 1.35f);
            }

            yield return new WaitForSeconds(0.14f);
            if (myToken == _activeSkillToken)
            {
                if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
            }
        }

        /// <summary>학권 도약 이단 비각: 살짝 떠오르며 정면을 걷어찬다.</summary>
        private IEnumerator ExecuteCraneKick()
        {
            int myToken = _activeSkillToken;
            EnsureWallRunStopped();
            HeavyKickRemaining = heavyKickCooldown;
            _comboIndex = 0;
            TryFaceNearestEnemy(6.0f);

            // PlayerState.Attack: 필요하면 회피로 캔슬할 수 있다.
            _player.ApplyActionLock(PlayerState.Attack, 0.44f, false);
            _animator?.PlayAction(CatAnimationAction.KungFuCraneKick, 0.48f);
            _player.SetVerticalVelocity(4.8f);
            _player.LaunchForwardImpulse(transform.forward * 13.5f, 0.30f);
            VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(0.32f, 1f, 0.84f, 0.65f));
            VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.9f, transform.forward, new Color(0.35f, 1f, 0.85f), 8);
            SoundManager.Instance?.PlaySkillCast();
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "학권 비각!", new Color(0.35f, 1f, 0.85f));

            // 도약 중 매 프레임 판정을 훑어 적을 지나쳐 버리는 일이 없게 한다.
            bool counterCrit = HasCounterBuff;
            float finalDamage = craneKickDamage * (HasPollockWeapon ? pollockSkillDamageMult : 1f) * CurrentComboMultiplier * (counterCrit ? NyangrakGameplayRules.CounterCriticalMultiplier : 1f);
            Vector3 counterPos = transform.position;
            HashSet<IDamageable> hitTargets = new HashSet<IDamageable>();
            bool kickVfxPlayed = false;
            bool firstHitFeedbackPlayed = false;

            float elapsed = 0f;
            const float sweepDuration = 0.30f;
            // 스윕 전체에 걸친 판정이므로 접촉점/막타 추적을 루프 밖에서 한 번 초기화한다.
            BeginHitTracking(transform.position);
            while (elapsed < sweepDuration)
            {
                if (!_player.IsAlive || _player.CurrentState == PlayerState.Dodge) break;

                if (elapsed >= 0.04f)
                {
                    Vector3 center = transform.position + Vector3.up * 0.95f + transform.forward * 0.95f;
                    int prevHitCount = hitTargets.Count;
                    HitEnemiesInSphereCollect(center, 2.15f, finalDamage, transform.forward * 9.5f, 0.8f, true, 18f, hitTargets, ref counterPos);
                    bool newHit = hitTargets.Count > prevHitCount;

                    if (!kickVfxPlayed && (newHit || elapsed >= 0.14f))
                    {
                        kickVfxPlayed = true;
                        SoundManager.Instance?.PlayKungFuKick();
                        VFXHelper.SpawnSlashArc(center, transform.rotation, new Color(0.35f, 1f, 0.85f), 1.55f, -18f, 2);
                    }

                    if (!firstHitFeedbackPlayed && hitTargets.Count > 0)
                    {
                        firstHitFeedbackPlayed = true;
                        Vector3 contactPos = _lastHitContactPoint;
                        TriggerHitStop(heavySkillHitStop);
                        SoundManager.Instance?.PlayHeavyImpact();
                        VFXHelper.SpawnHitBurstDirectional(contactPos, transform.forward, new Color(0.35f, 1f, 0.85f), 12);
                        VFXHelper.SpawnHitRing(contactPos, new Color(0.35f, 1f, 0.85f), 2.3f);
                        VFXHelper.SpawnImpactFlashCross(contactPos, new Color(0.35f, 1f, 0.85f), heavySkillFlashScale);
                        GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * heavySkillKickDistance,
                            heavySkillFovDelta, heavySkillFovDuration, heavySkillRollDeg, heavySkillShakeDuration, heavySkillShakeMagnitude);
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (hitTargets.Count > 0)
            {
                RegisterComboHit(hitTargets.Count);
                if (counterCrit) TryConsumeCounterCritical(counterPos);
            }

            if (!_player.IsAlive || _player.CurrentState == PlayerState.Dodge)
            {
                if (myToken == _activeSkillToken)
                {
                    if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();
                    _isExecutingSkill = false;
                    _activeSkillCoroutine = null;
                }
                yield break;
            }

            yield return new WaitForSeconds(0.10f);
            if (myToken == _activeSkillToken)
            {
                if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
            }
        }

        /// <summary>지당권 하단 360° 쓸어차기: 콤보 도중 우클릭으로 이어진다.</summary>
        private IEnumerator ExecuteSweepKick()
        {
            int myToken = _activeSkillToken;
            EnsureWallRunStopped();
            HeavyKickRemaining = heavyKickCooldown;
            _comboIndex = 0;
            TryFaceNearestEnemy(4.8f);

            _player.ApplyActionLock(PlayerState.Attack, 0.42f, false);
            _animator?.PlayAction(CatAnimationAction.KungFuSweepKick, 0.48f);
            // 콤보 넉백으로 벌어진 거리를 메우는 짧은 전진 슬라이드.
            _player.LaunchForwardImpulse(transform.forward * 4.5f, 0.14f);
            VFXHelper.SpawnDustPuff(transform.position);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.1f, "하단 쓸어차기!", new Color(1f, 0.82f, 0.30f));

            yield return new WaitForSeconds(0.12f);

            if (!_player.IsAlive || _player.CurrentState == PlayerState.Dodge)
            {
                if (myToken == _activeSkillToken)
                {
                    _isExecutingSkill = false;
                    _activeSkillCoroutine = null;
                }
                yield break;
            }

            SoundManager.Instance?.PlayKungFuKick();
            VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.08f, new Color(1f, 0.80f, 0.25f), 2.9f);
            VFXHelper.SpawnSlashArc(transform.position + Vector3.up * 0.35f, transform.rotation, new Color(1f, 0.85f, 0.3f), 2.0f, 0f, 2);
            VFXHelper.SpawnImpactCraterFlash(transform.position, new Color(1f, 0.80f, 0.25f), 2.8f);

            int hits = HitEnemiesInSphere(transform.position + Vector3.up * 0.55f, 3.1f, sweepKickDamage * (HasPollockWeapon ? pollockSkillDamageMult : 1f),
                transform.forward * 5.0f, 0.95f, true, 16f);

            if (hits > 0)
            {
                Vector3 contactPos = _lastHitContactPoint;
                TriggerHitStop(heavySkillHitStop);
                VFXHelper.SpawnHitBurstDirectional(contactPos, transform.forward, new Color(1f, 0.82f, 0.3f), 10);
                VFXHelper.SpawnImpactFlashCross(contactPos, new Color(1f, 0.82f, 0.3f), heavySkillFlashScale);
                GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * heavySkillKickDistance,
                    heavySkillFovDelta, heavySkillFovDuration, heavySkillRollDeg, heavySkillShakeDuration, heavySkillShakeMagnitude);
            }

            yield return new WaitForSeconds(0.26f);
            if (myToken == _activeSkillToken)
            {
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
            }
        }

        /// <summary>태극 반격 자세: 0.65초간 공격을 받아내고 성공 시 반격장으로 전환된다.</summary>
        private IEnumerator ExecuteTaiChiParry()
        {
            int myToken = _activeSkillToken;
            EnsureWallRunStopped();
            _parryCounterTriggered = false;
            ParryRemaining = parryCooldown;
            // 태극 자세로 기를 모은다 — 긴 쿨다운(4.5s)이 반복 수급을 막아준다.
            AddFGauge(6f);
            TryFaceNearestEnemy(5.5f);

            const float stanceDuration = 0.65f;
            _player.ApplyActionLock(PlayerState.Skill, stanceDuration, false);
            _player.StartParryWindow(stanceDuration);
            _animator?.SetLoopAction(CatAnimationAction.KungFuParryStance);
            VFXHelper.SpawnParryAura(transform.position, NyangrakColors.TaichiTeal, stanceDuration);
            VFXHelper.SpawnSkillCastBurst(transform.position, NyangrakColors.TaichiTeal, 2.2f);
            SoundManager.Instance?.PlaySkillCast();
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "태극 반격 자세!", new Color(0.35f, 1f, 0.85f));

            float elapsed = 0f;
            while (elapsed < stanceDuration)
            {
                if (!_player.IsAlive || _parryCounterTriggered)
                {
                    // 반격 성공 시에는 HandleParrySuccess가 이어서 상태를 넘겨받는다.
                    if (!_player.IsAlive && myToken == _activeSkillToken)
                    {
                        _player.ClearParryWindow();
                        _isExecutingSkill = false;
                        _activeSkillCoroutine = null;
                        _parryStanceCoroutine = null;
                    }
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            _player.ClearParryWindow();
            if (myToken != _activeSkillToken) yield break;
            if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();

            // 반격 없이 자세를 끝까지 유지했다면 태극 발기(근접 기파)로 마무리한다.
            if (!_parryCounterTriggered && _player.IsAlive)
            {
                SoundManager.Instance?.PlayKungFuPalm();
                VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.12f, NyangrakColors.TaichiTeal, 3.0f);
                int pulseHits = HitEnemiesInSphere(transform.position + Vector3.up * 0.9f, 3.0f, parryPulseDamage,
                    transform.forward * 5.0f, 0.35f, true, 14f);

                if (pulseHits > 0)
                {
                    VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "태극 발기!", new Color(0.35f, 1f, 0.85f), 1.15f);
                    GameManager.Instance?.cameraController?.Shake(0.14f, 0.15f);
                }
            }

            if (myToken == _activeSkillToken)
            {
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
                _parryStanceCoroutine = null;
            }
        }

        /// <summary>반격 성공 콜백: 자세 코루틴을 정리하고 반격장을 날린다.</summary>
        private void HandleParrySuccess()
        {
            _parryCounterTriggered = true;
            if (_parryStanceCoroutine != null)
            {
                StopCoroutine(_parryStanceCoroutine);
                _parryStanceCoroutine = null;
            }

            AddFGauge(25f);
            _counterBuffTimer = counterBuffDuration;
            StartSkillCoroutine(ExecuteParryCounterRoutine());
        }

        private IEnumerator ExecuteParryCounterRoutine()
        {
            int myToken = _activeSkillToken;
            EnsureWallRunStopped();
            _player.ClearActionLock();
            TryFaceNearestEnemy(6.0f);
            if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();

            _player.ApplyActionLock(PlayerState.Skill, 0.42f, false);
            _animator?.PlayAction(CatAnimationAction.KungFuPalm, 0.46f);

            yield return new WaitForSeconds(0.10f);

            if (_player.IsAlive)
            {
                SoundManager.Instance?.PlayKungFuPalm();
                Vector3 origin = transform.position + Vector3.up * 1.15f + transform.forward * 1.0f;
                VFXHelper.SpawnChiWave(origin, transform.forward, new Color(0.3f, 1f, 0.84f), 5.5f);
                VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.12f, new Color(0.3f, 1f, 0.84f), 4.2f);
                VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.5f, "천근추 반격장!!", new Color(1f, 0.90f, 0.30f), 1.45f);

                int hits = HitEnemiesInSphere(transform.position + Vector3.up * 1.0f + transform.forward * 1.2f, 3.8f,
                    parryCounterDamage, transform.forward * 11f, 1.8f, true, 18f);

                if (hits > 0)
                {
                    Vector3 contactPos = _lastHitContactPoint;
                    TriggerHitStop(heavySkillHitStop);
                    SoundManager.Instance?.PlayHeavyImpact();
                    VFXHelper.SpawnImpactCraterFlash(contactPos, new Color(0.3f, 1f, 0.84f), 4.0f);
                    VFXHelper.SpawnHitBurstDirectional(contactPos, transform.forward, new Color(0.3f, 1f, 0.84f), 16);
                    VFXHelper.SpawnImpactFlashCross(contactPos, new Color(0.3f, 1f, 0.84f), heavySkillFlashScale);
                    GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * heavySkillKickDistance,
                        heavySkillFovDelta, heavySkillFovDuration, heavySkillRollDeg, heavySkillShakeDuration, heavySkillShakeMagnitude);
                }
            }

            yield return new WaitForSeconds(0.28f);
            if (myToken == _activeSkillToken)
            {
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
            }
        }

        /// <summary>용권 선풍각: 1.12초 동안 4번 회전하며 광범위하게 난타한다.</summary>
        private IEnumerator ExecuteHurricaneKick()
        {
            int myToken = _activeSkillToken;
            EnsureWallRunStopped();
            HurricaneRemaining = hurricaneCooldown;
            TryFaceNearestEnemy(5.5f);

            const float duration = 1.12f;
            _player.ApplyActionLock(PlayerState.Skill, duration, true);
            _animator?.SetLoopAction(CatAnimationAction.KungFuHurricaneKick);
            VFXHelper.SpawnSkillCastBurst(transform.position, new Color(1f, 0.68f, 0.20f), 2.6f);
            SoundManager.Instance?.PlaySkillCast();
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.3f, "용권 선풍각!!", new Color(1f, 0.68f, 0.20f), 1.35f);
            GameManager.Instance?.cameraController?.PulseFov(7f, 0.45f);

            int ticks = 4;
            float interval = duration / ticks;

            for (int i = 0; i < ticks; i++)
            {
                if (!_player.IsAlive || _player.CurrentState == PlayerState.Dodge) break;

                bool isFinal = (i == ticks - 1);
                SoundManager.Instance?.PlayKungFuKick();

                Quaternion spinRot = transform.rotation * Quaternion.Euler(0f, i * 90f, 0f);
                Color col = isFinal ? new Color(1f, 0.78f, 0.22f) : new Color(0.32f, 1f, 0.82f);

                VFXHelper.SpawnSlashArc(transform.position + Vector3.up * 1.0f, spinRot, col, 2.0f, 0f, 3);
                VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, col, isFinal ? 3.5f : 2.5f);
                VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.9f, transform.forward, col, isFinal ? 12 : 6);

                // 회전 시작과 중반에 화염 소용돌이를 다시 세워 고양이를 완전히 감싼다.
                if (i == 0 || i == 2)
                {
                    VFXHelper.SpawnFireVortex(transform.position, new Color(1f, 0.62f, 0.18f), 3.0f, 0.55f);
                    VFXHelper.SpawnAfterimage(transform.position, spinRot, new Color(0.32f, 1f, 0.82f, 0.5f));
                }

                float dmg = (isFinal ? hurricaneFinisherDamage : hurricaneTickDamage) * (HasPollockWeapon ? pollockSkillDamageMult : 1f);
                Vector3 kb = isFinal ? transform.forward * 9.5f : transform.forward * 0.35f;
                int count = HitEnemiesInSphere(transform.position + Vector3.up * 1.0f, 3.2f, dmg, kb,
                    isFinal ? 0.85f : 0f, true, isFinal ? 16f : 8f);

                if (isFinal)
                {
                    VFXHelper.SpawnImpactCraterFlash(transform.position, new Color(1f, 0.78f, 0.22f), 3.6f);
                    SoundManager.Instance?.PlayHeavyImpact();
                }

                if (count > 0)
                {
                    Vector3 contactPos = _lastHitContactPoint;
                    if (isFinal)
                    {
                        TriggerHitStop(heavySkillHitStop);
                        VFXHelper.SpawnChiWave(transform.position + Vector3.up * 1.0f, transform.forward, NyangrakColors.KungFuGold, 4.2f);
                        VFXHelper.SpawnImpactFlashCross(contactPos, col, heavySkillFlashScale);
                        GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * heavySkillKickDistance,
                            heavySkillFovDelta, heavySkillFovDuration, finisherRollDeg, heavySkillShakeDuration, heavySkillShakeMagnitude);
                    }
                    else
                    {
                        // 틱 타격: 접촉점 플래시 + 가벼운 셰이크로 리듬감만 유지한다.
                        VFXHelper.SpawnImpactFlashCross(contactPos, col, heavySkillFlashScale * 0.7f);
                        GameManager.Instance?.cameraController?.Shake(flurryShakeDuration, flurryShakeMagnitude);
                    }
                }

                yield return new WaitForSeconds(interval);
            }

            if (myToken == _activeSkillToken)
            {
                if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
            }
        }

        private IEnumerator ExecuteFlurrySkill()
        {
            int myToken = _activeSkillToken;
            EnsureWallRunStopped();
            QRemaining = qCooldown;
            TryFaceNearestEnemy();

            float duration = 0.75f;
            _player.ApplyActionLock(PlayerState.Skill, duration, true);
            _animator?.SetLoopAction(CatAnimationAction.Flurry);
            VFXHelper.SpawnSkillCastBurst(transform.position, new Color(1f, 0.72f, 0.2f), 2.0f);
            SoundManager.Instance?.PlaySkillCast();
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "냥냥난무!!", new Color(1f, 0.75f, 0.2f));

            int flurryHits = 5;
            float interval = duration / flurryHits;
            float perHitDamage = HasPollockWeapon ? flurryPollockHitDamage : flurryHitDamage;

            for (int i = 0; i < flurryHits; i++)
            {
                if (!_player.IsAlive) break;
                if (_player.CurrentState == PlayerState.Dodge) break; // 회피 캔슬 시 즉시 중단
                SoundManager.Instance?.PlayFlurry();
                Vector3 center = transform.position + Vector3.up * 1.18f + transform.forward * 1.45f;
                bool isFinisher = i == flurryHits - 1;

                float slashTilt = (i % 2 == 0 ? -32f : 32f) + Random.Range(-10f, 10f);
                VFXHelper.SpawnSlashArc(center, transform.rotation, new Color(1f, 0.72f, 0.2f), 1.3f, slashTilt, 3);
                VFXHelper.SpawnHitSpark(center + Random.insideUnitSphere * 0.4f, new Color(1f, 0.85f, 0.25f), 6);

                if (isFinisher)
                {
                    // 5타 피니셔는 X자 교차 발톱 두 장으로 마무리한다.
                    Color finisherSlash = new Color(1f, 0.85f, 0.3f);
                    VFXHelper.SpawnClawSlash(center, transform.rotation, finisherSlash, 2.3f, 38f);
                    VFXHelper.SpawnClawSlash(center, transform.rotation, finisherSlash, 2.3f, -38f);
                }
                else
                {
                    VFXHelper.SpawnClawSlash(center, transform.rotation, new Color(1f, 0.78f, 0.24f),
                        1.4f, i % 2 == 0 ? -30f : 30f);
                }

                // 5번째 타격은 살짝 더 묵직한 마무리타로 만든다.
                float hitDamage = isFinisher ? perHitDamage * 1.45f : perHitDamage;

                int count = HitEnemiesInSphere(center, 1.85f, hitDamage, transform.forward * 1.8f, 0f, true, 6f);
                if (count > 0)
                {
                    Vector3 contactPos = _lastHitContactPoint;
                    VFXHelper.SpawnHitBurstDirectional(contactPos, transform.forward, new Color(1f, 0.72f, 0.2f), 10);

                    if (isFinisher)
                    {
                        TriggerHitStop(flurryFinisherHitStop);
                        VFXHelper.SpawnHitRing(contactPos, new Color(1f, 0.78f, 0.24f), 2.2f);
                        VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(1f, 0.78f, 0.24f), 2.6f);
                        VFXHelper.SpawnImpactFlashCross(contactPos, new Color(1f, 0.78f, 0.24f), 1.5f);
                        SoundManager.Instance?.PlayHeavyImpact();
                        GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * lightPunchKickDistance,
                            flurryFinisherFovDelta, flurryFinisherFovDuration, finisherRollDeg, flurryShakeDuration, flurryShakeMagnitude);
                    }
                    else
                    {
                        // 틱 타격: 짧은 히트스톱 + 좌우 교차 마이크로 롤로 연타의 타격 리듬을 만든다.
                        TriggerHitStop(flurryTickHitStop);
                        VFXHelper.SpawnImpactFlashCross(contactPos, new Color(1f, 0.72f, 0.2f), 0.95f);
                        float tickRoll = (i % 2 == 0 ? -1f : 1f) * lightPunchRollDeg * flurryTickRollMult;
                        GameManager.Instance?.cameraController?.AddHitPunch(Vector3.zero, 0f, 0f,
                            tickRoll, flurryShakeDuration, flurryShakeMagnitude);
                    }
                }
                yield return new WaitForSeconds(interval);
            }

            if (myToken == _activeSkillToken)
            {
                if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
            }
        }

        private IEnumerator ExecuteLaserSkill()
        {
            int myToken = _activeSkillToken;
            EnsureWallRunStopped();
            ERemaining = eCooldown;
            _player.FaceCameraForward();

            float duration = 1.5f;
            _player.ApplyActionLock(PlayerState.Skill, duration, false);
            _animator?.SetLoopAction(CatAnimationAction.Laser);
            SoundManager.Instance?.PlayLaser();
            SoundManager.Instance?.PlaySkillCast();
            VFXHelper.SpawnSkillCastBurst(transform.position, new Color(1f, 0.18f, 0.12f), 2.4f);
            GameManager.Instance?.cameraController?.PulseFov(-4f, 0.35f);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.3f, "레이저 하악질!!", new Color(1f, 0.2f, 0.2f));

            _laserLine.enabled = true;
            if (_laserCoreLine != null) _laserCoreLine.enabled = true;
            float elapsed = 0f;
            float tickTimer = 0f;

            while (elapsed < duration && _player.IsAlive)
            {
                elapsed += Time.deltaTime;
                tickTimer += Time.deltaTime;

                // Gently steer facing toward camera forward so aiming feels great
                if (Camera.main != null)
                {
                    Vector3 camFwd = Camera.main.transform.forward;
                    camFwd.y = 0f;
                    if (camFwd.sqrMagnitude > 0.01f)
                    {
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(camFwd.normalized), 1f - Mathf.Exp(-6f * Time.deltaTime));
                    }
                }

                Vector3 origin = _animator != null && _animator.mouthPoint != null
                    ? _animator.mouthPoint.position
                    : transform.position + Vector3.up * 1.35f + transform.forward * 0.55f;
                Vector3 dir = transform.forward;
                Vector3 endPoint = origin + dir * laserRange;

                if (Physics.Raycast(origin, dir, out RaycastHit wallHit, laserRange, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!wallHit.transform.IsChildOf(transform) && wallHit.collider.GetComponentInParent<IDamageable>() == null)
                    {
                        endPoint = wallHit.point;
                    }
                }

                float pulseWidth = 0.34f + Mathf.Sin(elapsed * 45f) * 0.1f;
                _laserLine.startWidth = pulseWidth;
                _laserLine.endWidth = pulseWidth * 1.45f;
                _laserLine.SetPosition(0, origin);
                _laserLine.SetPosition(1, endPoint);

                // 내부 흰색 코어 빔: 외곽 붉은 빔 안에서 강하게 맥동한다.
                if (_laserCoreLine != null)
                {
                    float coreWidth = pulseWidth * (0.36f + Mathf.Abs(Mathf.Sin(elapsed * 32f)) * 0.12f);
                    _laserCoreLine.startWidth = coreWidth;
                    _laserCoreLine.endWidth = coreWidth * 1.2f;
                    _laserCoreLine.SetPosition(0, origin);
                    _laserCoreLine.SetPosition(1, endPoint);
                }

                if (tickTimer >= laserTickInterval)
                {
                    tickTimer = 0f;
                    float beamDist = Vector3.Distance(origin, endPoint);
                    RaycastHit[] hits = Physics.SphereCastAll(origin, 0.65f, dir, beamDist, ~0, QueryTriggerInteraction.Collide);
                    _laserHitSet.Clear();
                    HashSet<IDamageable> damaged = _laserHitSet;
                    bool counterCrit = HasCounterBuff;
                    float tickDamage = laserDamagePerTick * CurrentComboMultiplier * (counterCrit ? NyangrakGameplayRules.CounterCriticalMultiplier : 1f);
                    Vector3 counterPos = endPoint;
                    bool hasCounterPos = false;
                    BeginHitTracking(endPoint);
                    foreach (var hit in hits)
                    {
                        if (hit.transform.IsChildOf(transform)) continue;
                        IDamageable dmgTarget = hit.collider.GetComponentInParent<IDamageable>();
                        if (dmgTarget != null && dmgTarget.IsAlive && !damaged.Contains(dmgTarget))
                        {
                            damaged.Add(dmgTarget);
                            ApplyDamageToTarget(dmgTarget, tickDamage, hit.point, dir * 1.5f, 0f, false);
                            VFXHelper.SpawnHitSpark(hit.point, new Color(1f, 0.18f, 0.1f), 6);
                            AddFGauge(4.5f);
                            if (!hasCounterPos) { counterPos = hit.point; hasCounterPos = true; }
                        }
                    }

                    if (damaged.Count > 0)
                    {
                        PlayKillBlowFeedbackIfAny();
                        RegisterComboHit(damaged.Count);
                        if (counterCrit) TryConsumeCounterCritical(counterPos);
                    }

                    VFXHelper.SpawnHitSpark(endPoint, new Color(1f, 0.25f, 0.1f), 4);
                    VFXHelper.SpawnHitRing(endPoint, new Color(1f, 0.22f, 0.10f), 1.7f);
                    VFXHelper.SpawnLaserMuzzleFlash(origin, dir, new Color(1f, 0.25f, 0.12f));
                    VFXHelper.SpawnShockwaveRing(endPoint, new Color(1f, 0.22f, 0.10f), 1.6f);
                    GameManager.Instance?.cameraController?.Shake(0.08f, 0.07f);
                }

                yield return null;
            }

            _laserLine.enabled = false;
            if (_laserCoreLine != null) _laserCoreLine.enabled = false;
            if (myToken == _activeSkillToken)
            {
                if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
            }
        }

        private IEnumerator ExecuteBellySlamSkill()
        {
            int myToken = _activeSkillToken;
            EnsureWallRunStopped();
            RRemaining = rCooldown;
            TryFaceNearestEnemy();

            float dashDuration = 0.42f;
            _player.ApplyActionLock(PlayerState.Skill, dashDuration + 0.12f, false);
            _animator?.SetLoopAction(CatAnimationAction.BellySlam);
            SoundManager.Instance?.PlayBellySlam();
            SoundManager.Instance?.PlaySkillCast();
            VFXHelper.SpawnSkillCastBurst(transform.position, new Color(0.3f, 0.85f, 1f), 2.3f);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "배치기!!", new Color(0.3f, 0.85f, 1f));
            VFXHelper.SpawnDustPuff(transform.position);
            GameManager.Instance?.cameraController?.PulseFov(10f, 0.35f);

            Vector3 dashDir = transform.forward;
            _player.LaunchForwardImpulse(dashDir * 17f, dashDuration);

            HashSet<IDamageable> hitTargets = new HashSet<IDamageable>();
            float elapsed = 0f;
            float nextAfterimageTime = 0.05f;
            int afterimageCount = 0;
            const int maxAfterimages = 3;
            bool slamCounterCrit = HasCounterBuff;
            Vector3 slamCounterPos = transform.position;
            BeginHitTracking(transform.position);
            while (elapsed < dashDuration && _player.IsAlive)
            {
                elapsed += Time.deltaTime;

                // 돌진 잔상 2~3회
                if (afterimageCount < maxAfterimages && elapsed >= nextAfterimageTime)
                {
                    afterimageCount++;
                    nextAfterimageTime += dashDuration / (maxAfterimages + 1);
                    VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(0.3f, 0.85f, 1f, 0.55f));

                    // 돌진 중 두 번 속도선을 뿌려 속도감을 끌어올린다.
                    if (afterimageCount == 1 || afterimageCount == 3)
                    {
                        VFXHelper.SpawnSpeedLinesBurst(transform.position + Vector3.up * 0.9f, dashDir, new Color(0.35f, 0.88f, 1f), 8);
                    }
                }

                Vector3 center = transform.position + Vector3.up * 0.9f + dashDir * 0.8f;
                int colCount = Physics.OverlapSphereNonAlloc(center, 1.55f, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
                for (int c = 0; c < colCount; c++)
                {
                    Collider col = _overlapBuffer[c];
                    if (col == null) continue;
                    if (col.transform.IsChildOf(transform)) continue;
                    IDamageable target = col.GetComponentInParent<IDamageable>();
                    if (target != null && target.IsAlive && !hitTargets.Contains(target))
                    {
                        hitTargets.Add(target);
                        Vector3 kb = (target.Transform.position - transform.position).normalized;
                        kb.y = 0f;
                        if (kb.sqrMagnitude < 0.01f) kb = dashDir;
                        float slamDamage = bellySlamDamage * CurrentComboMultiplier * (slamCounterCrit ? NyangrakGameplayRules.CounterCriticalMultiplier : 1f);
                        Vector3 hitPoint = SafeClosestPoint(col, center);
                        ApplyDamageToTarget(target, slamDamage, hitPoint, kb * 13f, bellySlamStunDuration, true);
                        VFXHelper.SpawnShockwaveRing(target.Transform.position + Vector3.up * 0.15f, new Color(0.35f, 0.85f, 1f), 3.0f);
                        VFXHelper.SpawnImpactCraterFlash(target.Transform.position, new Color(0.35f, 0.88f, 1f), 3.2f);
                        VFXHelper.SpawnHitBurstDirectional(hitPoint, kb, new Color(0.35f, 0.88f, 1f), 14);
                        VFXHelper.SpawnImpactFlashCross(hitPoint, new Color(0.35f, 0.88f, 1f), heavySkillFlashScale);
                        SoundManager.Instance?.PlayHeavyImpact();
                        VFXHelper.SpawnFloatingText(target.Transform.position + Vector3.up * 2.4f, $"기절 {bellySlamStunDuration:0.#}초!", Color.yellow);
                        GameManager.Instance?.cameraController?.AddHitPunch(-dashDir * heavySkillKickDistance,
                            heavySkillFovDelta, heavySkillFovDuration, heavySkillRollDeg, heavySkillShakeDuration, heavySkillShakeMagnitude);
                        TriggerHitStop(heavySkillHitStop);
                        AddFGauge(18f);
                        if (slamCounterCrit) slamCounterPos = target.Transform.position;
                        PlayKillBlowFeedbackIfAny();
                    }
                }
                yield return null;
            }

            if (hitTargets.Count > 0)
            {
                RegisterComboHit(hitTargets.Count);
                if (slamCounterCrit) TryConsumeCounterCritical(slamCounterPos);
            }

            if (myToken == _activeSkillToken)
            {
                if (_player != null && _player.IsAlive) _animator?.ClearLoopAction();
                _isExecutingSkill = false;
                _activeSkillCoroutine = null;
            }
        }

        private void CastSwarmUltimate()
        {
            EnsureWallRunStopped();
            FGauge = 0f;
            int allyCount = GameManager.Instance != null ? GameManager.Instance.AllyCount : 2;
            SoundManager.Instance?.PlaySwarmSummon();
            SoundManager.Instance?.PlayHeavyImpact();
            GameManager.Instance?.ShowBanner($"필살기 발동!! 박스 부하 고양이 {allyCount}마리 냥떼 습격!!", 2.8f);
            GameManager.Instance?.cameraController?.Shake(0.32f, 0.25f);
            GameManager.Instance?.cameraController?.PulseFov(-8f, 0.35f);
            VFXHelper.SpawnSkillCastBurst(transform.position, new Color(1f, 0.78f, 0.18f), 4.2f);
            VFXHelper.SpawnImpactCraterFlash(transform.position, new Color(1f, 0.68f, 0.15f), 4.5f);
            VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(1f, 0.65f, 0.15f), 4.0f);

            // 황금 소환진 + 화염 소용돌이로 냥떼 강림을 크게 연출한다.
            VFXHelper.SpawnSummonCircle(transform.position, new Color(1f, 0.78f, 0.2f), 3.4f, 0.85f);
            VFXHelper.SpawnFireVortex(transform.position, new Color(1f, 0.66f, 0.16f), 3.2f, 0.7f);

            // 전방 3갈래 부채꼴 치파로 냥떼가 몰려가는 방향을 크게 그린다.
            for (int fan = -1; fan <= 1; fan++)
            {
                Vector3 fanDir = Quaternion.Euler(0f, fan * 25f, 0f) * transform.forward;
                VFXHelper.SpawnChiWave(transform.position + Vector3.up * 0.9f + fanDir * 0.6f, fanDir, new Color(1f, 0.78f, 0.18f), 5.0f);
            }

            for (int i = 0; i < allyCount; i++)
            {
                float lateral = (i - (allyCount - 1) * 0.5f) * 1.45f;
                Vector3 spawnPos = transform.position - transform.forward * (3.2f + (i % 2) * 1.1f) + transform.right * lateral;
                spawnPos.y = transform.position.y;

                spawnPos = ResolveSafeAllySpawn(spawnPos);

                GameObject allyObj = null;
                AllyCatAI allyCat = null;
                if (GameManager.Instance != null && GameManager.Instance.allyCatTemplate != null)
                {
                    allyObj = Instantiate(GameManager.Instance.allyCatTemplate, spawnPos, transform.rotation);
                    allyObj.name = $"AllyBoxCat_{i + 1}";
                    allyObj.SetActive(true);
                }
                else
                {
                    allyObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    allyObj.name = $"AllyBoxCat_{i + 1}";
                    allyObj.transform.position = spawnPos + Vector3.up * 0.8f;
                    // 폴백 원시 프리미티브 아군도 수명을 부여하지 않으면 씬에 영원히 남으므로
                    // AddComponent 결과를 잡아 두어 반드시 Initialize 되게 한다.
                    allyCat = allyObj.AddComponent<AllyCatAI>();
                }

                VFXHelper.SpawnSummonCircle(spawnPos, new Color(1f, 0.78f, 0.2f), 1.7f, 0.6f);
                VFXHelper.SpawnDustPuff(spawnPos + Vector3.up * 0.4f);
                if (allyCat == null && allyObj != null) allyCat = allyObj.GetComponent<AllyCatAI>();
                if (allyCat != null)
                {
                    allyCat.Initialize(allyDuration);
                }
            }
        }

        /// <summary>
        /// 냥떼 소환 위치를 벽/공중에서 안전하게 보정한다. 플레이어→소환점 사이에 벽이 있으면
        /// 그 앞으로 당기고, 마지막으로 NavMesh 위로 스냅해 허공 소환을 막는다.
        /// </summary>
        private Vector3 ResolveSafeAllySpawn(Vector3 spawnPos)
        {
            // 1) 벽 너머 소환 방지: 플레이어 가슴 높이에서 수평으로 레이를 쏴 막히면 그 앞으로 당긴다.
            //    (바닥에 레이가 닿지 않도록 시작/도착 높이를 동일하게 유지한다.)
            Vector3 rayOrigin = transform.position + Vector3.up * 0.6f;
            Vector3 rayTarget = spawnPos + Vector3.up * 0.6f;
            Vector3 toSpawn = rayTarget - rayOrigin;
            float spawnDist = toSpawn.magnitude;
            if (spawnDist > 0.0001f)
            {
                Vector3 rayDir = toSpawn / spawnDist;
                int wallCount = Physics.RaycastNonAlloc(rayOrigin, rayDir, _spawnProbeHits, spawnDist, ~0, QueryTriggerInteraction.Ignore);
                float closestWall = float.MaxValue;
                for (int i = 0; i < wallCount; i++)
                {
                    RaycastHit probe = _spawnProbeHits[i];
                    if (probe.collider == null) continue;
                    if (probe.distance <= 0.01f) continue;
                    if (probe.collider.GetComponentInParent<IDamageable>() != null) continue; // 캐릭터 통과
                    if (probe.collider.GetComponentInParent<AllyCatAI>() != null) continue;
                    if (probe.collider.transform.IsChildOf(transform)) continue;
                    if (probe.distance < closestWall) closestWall = probe.distance;
                }

                if (closestWall < float.MaxValue)
                {
                    Vector3 pulled = rayOrigin + rayDir * Mathf.Max(0f, closestWall - 0.45f);
                    spawnPos = new Vector3(pulled.x, spawnPos.y, pulled.z);
                }
            }

            // 2) NavMesh 위로 클램프: 아군 고양이 AI가 즉시 이동 가능한 지면만 허용한다.
            if (NavMesh.SamplePosition(spawnPos, out NavMeshHit navHit, 3.5f, NavMesh.AllAreas))
            {
                spawnPos = navHit.position;
            }
            else if (NavMesh.SamplePosition(transform.position, out NavMeshHit fallbackHit, 3.5f, NavMesh.AllAreas))
            {
                spawnPos = fallbackHit.position;
            }
            else
            {
                spawnPos = transform.position;
            }

            return spawnPos;
        }

        /// <summary>실시간 콤보 누적. 5콤보마다 데미지가 5%씩 오른다 (최대 +25%).</summary>
        public void RegisterComboHit(int hitCount)
        {
            if (hitCount <= 0) return;
            ComboCount += hitCount;
            _comboDecayTimer = comboDecayDuration;
        }

        private float CurrentComboMultiplier => NyangrakGameplayRules.GetComboMultiplier(ComboCount);

        /// <summary>카운터 크리티컬 소모 연출: 황금 링 + 대형 텍스트 + 강한 히트스톱.</summary>
        private void TryConsumeCounterCritical(Vector3 worldPos)
        {
            if (_counterBuffTimer <= 0f) return;
            _counterBuffTimer = 0f;
            VFXHelper.SpawnHitRing(worldPos + Vector3.up * 0.3f, new Color(1f, 0.84f, 0.2f), 2.6f);
            VFXHelper.SpawnImpactFlashCross(worldPos + Vector3.up * 0.3f, NyangrakColors.KungFuGold, heavySkillFlashScale);
            VFXHelper.SpawnFloatingText(worldPos + Vector3.up * 1.5f, "카운터 강타!!", new Color(1f, 0.88f, 0.25f), 1.4f);
            TriggerHitStop(counterCritHitStop);
            GameManager.Instance?.cameraController?.AddHitPunch(-transform.forward * heavySkillKickDistance);
        }

        /// <summary>
        /// 소프트 타겟팅: 주변에서 가장 가깝고 정면에 있는 적을 향해 즉시 회전한다.
        /// 적이 없으면 카메라 정면을 바라본다. (아군 고양이/본인 제외)
        /// </summary>
        public void TryFaceNearestEnemy(float searchRange = 4.6f)
        {
            IDamageable nearest = null;
            float bestScore = float.MaxValue;

            int colCount = Physics.OverlapSphereNonAlloc(transform.position, searchRange, _targetingBuffer, ~0, QueryTriggerInteraction.Collide);
            _tempSeenSet.Clear();
            for (int i = 0; i < colCount; i++)
            {
                Collider col = _targetingBuffer[i];
                if (col == null) continue;
                if (col.transform.IsChildOf(transform)) continue;
                if (col.GetComponentInParent<AllyCatAI>() != null) continue;

                IDamageable candidate = col.GetComponentInParent<IDamageable>();
                if (candidate == null || !candidate.IsAlive || _tempSeenSet.Contains(candidate)) continue;
                _tempSeenSet.Add(candidate);

                Vector3 toTarget = candidate.Transform.position - transform.position;
                toTarget.y = 0f;
                float distance = toTarget.magnitude;
                if (distance < 0.05f) continue;

                // 정면 쪽 적을 우선하되, 너무 뒤에 있으면 제외한다.
                float facing = Vector3.Dot(transform.forward, toTarget / distance);
                if (facing < -0.35f) continue;

                float score = distance - facing * 1.6f;
                if (score < bestScore)
                {
                    bestScore = score;
                    nearest = candidate;
                }
            }
            _tempSeenSet.Clear();

            if (nearest != null)
            {
                _player.FaceDirectionImmediate(nearest.Transform.position - transform.position);
            }
            else
            {
                _player.FaceCameraForward();
            }
        }

        private int HitEnemiesInSphere(Vector3 center, float radius, float damage, Vector3 knockback, float stunDuration, bool isStagger, float fGaugePerHit)
        {
            _tempHitSet.Clear();
            HashSet<IDamageable> hitSet = _tempHitSet;
            BeginHitTracking(center);

            bool counterCritical = HasCounterBuff;
            float finalDamage = damage * CurrentComboMultiplier * (counterCritical ? NyangrakGameplayRules.CounterCriticalMultiplier : 1f);
            Vector3 counterPos = center;

            int colCount = Physics.OverlapSphereNonAlloc(center, radius, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < colCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;
                if (col.transform.IsChildOf(transform)) continue;
                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive && !hitSet.Contains(target))
                {
                    hitSet.Add(target);
                    Vector3 closest = SafeClosestPoint(col, center);
                    ApplyDamageToTarget(target, finalDamage, closest, knockback, stunDuration, isStagger);
                    AddFGauge(fGaugePerHit);
                    counterPos = closest;
                }
            }

            int hitCount = hitSet.Count;
            if (hitCount > 0)
            {
                RegisterComboHit(hitCount);
                PlayKillBlowFeedbackIfAny();
                if (counterCritical) TryConsumeCounterCritical(counterPos);
            }

            _tempHitSet.Clear();
            return hitCount;
        }

        /// <summary>
        /// 두 개의 구체 판정을 하나의 HashSet으로 합쳐 같은 적을 한 번만 때린다.
        /// (발경장: 손바닥 앞 판정 + 치파가 뻗은 끝자락 판정)
        /// </summary>
        private int HitEnemiesInTwoSpheres(Vector3 centerA, float radiusA, Vector3 centerB, float radiusB,
            float damage, Vector3 knockback, float stunDuration, bool isStagger, float fGaugePerHit)
        {
            _tempHitSet.Clear();
            HashSet<IDamageable> hitSet = _tempHitSet;
            BeginHitTracking(centerA);
            bool counterCritical = HasCounterBuff;
            float finalDamage = damage * CurrentComboMultiplier * (counterCritical ? NyangrakGameplayRules.CounterCriticalMultiplier : 1f);
            Vector3 counterPos = centerA;

            HitEnemiesInSphereCollect(centerA, radiusA, finalDamage, knockback, stunDuration, isStagger, fGaugePerHit, hitSet, ref counterPos);
            HitEnemiesInSphereCollect(centerB, radiusB, finalDamage, knockback, stunDuration, isStagger, fGaugePerHit, hitSet, ref counterPos);

            int hitCount = hitSet.Count;
            if (hitCount > 0)
            {
                RegisterComboHit(hitCount);
                if (counterCritical) TryConsumeCounterCritical(counterPos);
            }

            _tempHitSet.Clear();
            return hitCount;
        }

        private void HitEnemiesInSphereCollect(Vector3 center, float radius, float damage, Vector3 knockback,
            float stunDuration, bool isStagger, float fGaugePerHit, HashSet<IDamageable> hitSet, ref Vector3 counterPos)
        {
            int colCount = Physics.OverlapSphereNonAlloc(center, radius, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < colCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;
                if (col.transform.IsChildOf(transform)) continue;
                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive && !hitSet.Contains(target))
                {
                    hitSet.Add(target);
                    Vector3 closest = SafeClosestPoint(col, center);
                    ApplyDamageToTarget(target, damage, closest, knockback, stunDuration, isStagger);
                    AddFGauge(fGaugePerHit);
                    counterPos = closest;
                }
            }
            // 스윕 판정(학권 도약 등) 중에도 막타 피드백이 즉시 터지도록 여기서 소비한다.
            PlayKillBlowFeedbackIfAny();
        }

        /// <summary>
        /// Collider.ClosestPoint은 convex 콜라이더에서만 안전하다. 비-convex MeshCollider 등에서는
        /// bounds 기준으로 폴백해 잘못된 히트 포인트(또는 예외)를 막는다.
        /// </summary>
        private static Vector3 SafeClosestPoint(Collider col, Vector3 point)
        {
            if (col == null) return point;
            if (col is BoxCollider || col is SphereCollider || col is CapsuleCollider) return col.ClosestPoint(point);
            if (col is MeshCollider meshCollider && meshCollider.convex) return col.ClosestPoint(point);
            return col.bounds.ClosestPoint(point);
        }
    }
}
