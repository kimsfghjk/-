using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// B-grade cat-kung-fu SFX. Every cue layers 2-3 clips with anti-repeating random
    /// variation. Cue clips resolve from the AudioLibraryAsset catalog (direct asset
    /// references, build-safe) first, then from the real CC0 clips under
    /// Assets/Resources/SFX; the classic procedural PCM synthesis is kept only as an
    /// automatic fallback that runs when (and only when) every source for a cue fails.
    /// </summary>
    [DisallowMultipleComponent]
    public class SoundManager : MonoBehaviour
    {
        private const int SampleRate = 44100;
        private const float TwoPi = Mathf.PI * 2f;
        private const int SfxPoolSize = 12;
        private const float RetriggerCooldown = 0.035f;
        private const float CatMeowCooldown = 0.08f;

        public static SoundManager Instance { get; private set; }

        [Header("Mix")]
        [Range(0f, 1f)] public float masterVolume = 0.85f;
        [Range(0f, 1f)] public float sfxVolume = 1f;

        [Header("Hit Impact Feel")]
        [Tooltip("콤보 단계마다 올려 붙이는 타격음 피치 보너스.")]
        [SerializeField] private float comboPitchStep = 0.016f;
        [Tooltip("콤보 피치 보너스의 상한.")]
        [SerializeField] private float maxComboPitchBonus = 0.22f;
        [Tooltip("이 강도 이상이면 묵직한 펀치 바디 레이어가 얹힌다.")]
        [SerializeField] private float mediumHitIntensity = 0.75f;
        [Tooltip("이 강도 이상이면 헤비 크런치 + 서브 베이스 레이어가 얹힌다.")]
        [SerializeField] private float heavyHitIntensity = 1.05f;
        [Tooltip("헤비/처형 타격 전용 재트리거 가드(초). 라이트 히트 쿨다운보다 짧아야 헤비 타격이 삼켜지지 않는다.")]
        [SerializeField] private float heavyHitThrottle = 0.018f;

        /// <summary>
        /// 모든 SFX AudioClip을 직접 참조로 보관하는 오디오 라이브러리 카탈로그.
        /// 비워 두면 Resources.Load(NyangrakResourcePaths.AudioLibraryAssetPath)로 자동 로드하고,
        /// 카탈로그에 없는 큐만 기존 Resources/SFX 폴백과 절차 합성으로 저하한다.
        /// </summary>
        [Header("Catalog")]
        [SerializeField] private AudioLibraryAsset audioLibrary;

        private AudioSource[] _sfxPool;
        private AudioSource _stepSource;
        private int _nextPoolIndex;
        // 절차 합성 "폴백" 클립만 추적한다. Resources 오디오 에셋은 절대 넣지 않는다.
        private readonly List<AudioClip> _ownedClips = new List<AudioClip>(8);

        // AudioLibrary 카탈로그에서 직접 참조로 해결된 클립 수 (빌드 요약 로그에 사용).
        private int LoadedResourceClipCount;

        // Per-cue retrigger throttles so a whole combo in one frame cannot stack.
        private float _lastHitTime = -999f;
        private float _lastPunchTime = -999f;
        private float _lastFlurryTime = -999f;
        private float _lastFootstepTime = -999f;
        private float _lastWallRunStepTime = -999f;
        private float _lastUiHoverTime = -999f;
        private float _lastUiDenyTime = -999f;
        private float _lastCatMeowTime = -999f;
        // 헤비/처형 타격은 라이트 히트보다 짧은 전용 가드로 스치지 않고 반드시 울린다.
        private float _lastHeavyHitTime = -999f;

        // 큐 계열별 그룹: Resources에서 로드한 실제 변형 클립들, 재생 반 커서,
        // 그리고 변형 전체 로드에 실패했을 때만 합성되는 절차 폴백 클립.
        private readonly CueGroup _punch = new CueGroup();
        private readonly CueGroup _punchHeavy = new CueGroup();
        private readonly CueGroup _swish = new CueGroup();
        private readonly CueGroup _kick = new CueGroup();
        private readonly CueGroup _hit = new CueGroup();
        private readonly CueGroup _heavyBoom = new CueGroup();
        private readonly CueGroup _heavyCrunch = new CueGroup();
        private readonly CueGroup _parryBell = new CueGroup();
        private readonly CueGroup _parryMetal = new CueGroup();
        private readonly CueGroup _laser = new CueGroup();
        private readonly CueGroup _slam = new CueGroup();
        private readonly CueGroup _dodge = new CueGroup();
        private readonly CueGroup _perfectDodge = new CueGroup();
        private readonly CueGroup _step = new CueGroup();
        private readonly CueGroup _wallStep = new CueGroup();
        private readonly CueGroup _jump = new CueGroup();
        private readonly CueGroup _doubleJump = new CueGroup();
        private readonly CueGroup _wallJump = new CueGroup();
        private readonly CueGroup _skillCast = new CueGroup();
        private readonly CueGroup _pickup = new CueGroup();
        private readonly CueGroup _heal = new CueGroup();
        private readonly CueGroup _shopOpen = new CueGroup();
        private readonly CueGroup _shopClose = new CueGroup();
        private readonly CueGroup _shopBuy = new CueGroup();
        private readonly CueGroup _uiHover = new CueGroup();
        private readonly CueGroup _uiDeny = new CueGroup();
        private readonly CueGroup _barricade = new CueGroup();
        private readonly CueGroup _catMeow = new CueGroup();
        private readonly CueGroup _bossRoar = new CueGroup();
        private readonly CueGroup _zoneClear = new CueGroup();
        private readonly CueGroup _victory = new CueGroup();
        private readonly CueGroup _gameOver = new CueGroup();

        private readonly List<CueGroup> _allGroups = new List<CueGroup>(32);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInstanceExists()
        {
            if (Instance != null) return;

            // A SoundManager placed in the scene wins; otherwise create one on demand.
            if (FindAnyObjectByType<SoundManager>() != null) return;

            GameObject go = new GameObject("SoundManager (SFX)");
            go.AddComponent<SoundManager>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            // Domain Reload가 꺼진 환경에서도 이전 씬의 파괴된 인스턴스를 물고 있지 않도록 한다.
            Instance = null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // Never destroy the whole object when it also hosts the GameManager;
                // only this duplicate component should go.
                if (GetComponent<GameManager>() != null) Destroy(this);
                else Destroy(gameObject);
                return;
            }

            Instance = this;
            if (transform.parent == null && GetComponent<GameManager>() == null)
            {
                DontDestroyOnLoad(gameObject);
            }

            // 호스트에 이미 붙어 있는 AudioSource는 절대 건드리지 않고, 전용 풀을 따로 만든다.
            BuildSourcePool();

            BuildClipBank();
            GameSettings.ApplyAudio();

#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.audioMasterMute)
            {
                Debug.LogWarning("[SoundManager] Unity Game View의 'Mute Audio'가 켜져 있어 소리가 나지 않습니다. Game 창 상단 Mute Audio 버튼을 해제해 주세요.");
            }
#endif
        }

        /// <summary>
        /// Creates the dedicated child "SFX_AudioPool" with 12 pooled one-shot sources plus
        /// one step source, so layered cues never starve each other and a random footstep
        /// pitch can never bend a long laser cue.
        /// </summary>
        private void BuildSourcePool()
        {
            GameObject poolRoot = new GameObject("SFX_AudioPool");
            poolRoot.transform.SetParent(transform, false);

            _sfxPool = new AudioSource[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                AudioSource source = poolRoot.AddComponent<AudioSource>();
                ConfigureSource(source, i == 0 ? 32 : 64 + i);
                _sfxPool[i] = source;
            }

            _nextPoolIndex = 0;

            _stepSource = poolRoot.AddComponent<AudioSource>();
            ConfigureSource(_stepSource, 64);
        }

        private static void ConfigureSource(AudioSource source, int priority)
        {
            if (source == null) return;

            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.volume = 1f;
            source.pitch = 1f;
            source.priority = priority;
            source.bypassReverbZones = true;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;

            // 합성 폴백 클립만 여기서 정리해 누수를 막는다.
            // Resources로 로드한 에셋은 프로젝트 자산이므로 절대 파괴하지 않는다.
            for (int i = 0; i < _ownedClips.Count; i++)
            {
                AudioClip clip = _ownedClips[i];
                if (clip != null) Destroy(clip);
            }
            _ownedClips.Clear();
        }

        // ------------------------------------------------------------------
        // Public playback API (called from GameManager / combat scripts)
        // ------------------------------------------------------------------

        public void PlayPunch()
        {
            if (!TryThrottle(ref _lastPunchTime)) return;
            PlayWithPitch(Pick(_swish), 0.45f, Random.Range(0.96f, 1.08f));
            PlayWithPitch(Pick(_punch), 0.78f, Random.Range(0.94f, 1.06f));
        }

        /// <summary>Combo-step punch: 1 = light jab, 2 = sharper cross, 3 = spin kick, 4 = chi palm.</summary>
        public void PlayPunch(int comboStep)
        {
            if (!TryThrottle(ref _lastPunchTime)) return;

            switch (comboStep)
            {
                case 1:
                    PlayWithPitch(Pick(_swish), 0.42f, Random.Range(1.00f, 1.08f));
                    PlayWithPitch(Pick(_punch), 0.76f, Random.Range(0.95f, 1.03f));
                    break;
                case 2:
                    PlayWithPitch(Pick(_swish), 0.48f, Random.Range(1.08f, 1.16f));
                    PlayWithPitch(Pick(_punch), 0.80f, Random.Range(1.05f, 1.13f));
                    break;
                case 3: // 회전 킥 마무리
                    PlayWithPitch(Pick(_kick), 0.65f, Random.Range(0.96f, 1.04f));
                    PlayWithPitch(Pick(_punchHeavy), 0.85f, Random.Range(0.90f, 0.98f));
                    break;
                case 4: // 기(氣) 장풍
                    PlayWithPitch(Pick(_punchHeavy), 0.88f, Random.Range(0.84f, 0.92f));
                    PlayWithPitch(Pick(_heavyBoom), 0.62f, Random.Range(0.92f, 1.00f));
                    break;
                default:
                    PlayWithPitch(Pick(_swish), 0.45f, Random.Range(0.96f, 1.08f));
                    PlayWithPitch(Pick(_punch), 0.78f, Random.Range(0.94f, 1.06f));
                    break;
            }
        }

        public void PlayFlurry()
        {
            if (!TryThrottle(ref _lastFlurryTime)) return;
            PlayWithPitch(Pick(_swish), 0.40f, Random.Range(1.18f, 1.30f));
            PlayWithPitch(Pick(_punch), 0.72f, Random.Range(1.10f, 1.22f));
        }

        /// <summary>Laser zap with the iconic high-pitched cat hiss layered on top.</summary>
        public void PlayLaser()
        {
            PlayWithPitch(Pick(_laser), 0.82f, Random.Range(0.96f, 1.04f));
            PlayMeowLayer(0.36f, 1.28f, 1.42f);
        }

        public void PlayBellySlam()
        {
            PlayWithPitch(Pick(_slam), 0.90f, Random.Range(0.88f, 0.96f));
            PlayWithPitch(Pick(_heavyBoom), 0.58f, Random.Range(0.95f, 1.02f));
        }

        public void PlaySwarmSummon()
        {
            // 파워업 차임(perfect_dodge_1) 위로 고양이 소환 합창을 얹는다.
            AudioClip chime = At(_perfectDodge.Clips, 1);
            if (chime == null) chime = _perfectDodge.Fallback;
            PlayWithPitch(chime, 0.65f, 1.08f);

            PlayMeowLayer(0.54f, 0.90f, 1.25f);
            StartCoroutine(SwarmMeowChorus());
        }

        /// <summary>Two more chorus meows, staggered at +0.09s and +0.19s with varied pitches.</summary>
        private IEnumerator SwarmMeowChorus()
        {
            yield return new WaitForSecondsRealtime(0.09f);
            PlayMeowLayer(0.54f, 0.90f, 1.25f);

            yield return new WaitForSecondsRealtime(0.10f);
            PlayMeowLayer(0.54f, 0.90f, 1.25f);
        }

        public void PlayDodge()
        {
            PlayWithPitch(Pick(_dodge), 0.68f, Random.Range(1.00f, 1.12f));
            PlayWithPitch(Pick(_swish), 0.38f, Random.Range(1.16f, 1.26f));
        }

        /// <summary>Perfect dodge: the two chime variants ring together for a bright shimmer.</summary>
        public void PlayPerfectDodge()
        {
            AudioClip open = At(_perfectDodge.Clips, 0);
            AudioClip lift = At(_perfectDodge.Clips, 1);

            if (open == null && lift == null)
            {
                Play(_perfectDodge.Fallback, 0.86f);
                return;
            }

            PlayWithPitch(open, 0.82f, 1.00f);
            if (lift != null && !ReferenceEquals(lift, open)) PlayWithPitch(lift, 0.74f, 1.08f);
        }

        /// <summary>
        /// 강도·콤보·처형 여부에 따라 레이어가 늘어나는 타격 임팩트 큐.
        /// 일반 타격은 날카로운 스냅 한 층, 미디엄 이상은 펀치 바디, 헤비는 크런치+서브 베이스,
        /// 처형은 "KO" 크런치 팝까지 얹어 무게가 단계적으로 느껴진다.
        /// </summary>
        /// <param name="intensity">타격 강도(0.35~2.0으로 클램프). 0.6 전후 일반, 1.0 이상 헤비.</param>
        /// <param name="comboCount">현재 콤보 수. 1단계마다 피치가 위로 lift된다.</param>
        /// <param name="isKill">처형 블로우 여부. 전용 KO 크런치 레이어가 추가된다.</param>
        public void PlayHitImpact(float intensity, int comboCount = 0, bool isKill = false)
        {
            float power = Mathf.Clamp(intensity, 0.35f, 2.0f);
            bool isPriority = isKill || power >= heavyHitIntensity;

            if (isPriority)
            {
                // 헤비/처형은 라이트 히트의 35ms 가드에 삼켜지지 않도록 짧은 전용 가드를 쓴다.
                float now = Time.unscaledTime;
                if (now - _lastHeavyHitTime < heavyHitThrottle) return;
                _lastHeavyHitTime = now;
                _lastHitTime = now;
            }
            else if (!TryThrottle(ref _lastHitTime))
            {
                return;
            }

            // 콤보가 이어질수록 타격음이 조금씩 위로 올라가며 점점 날카로워진다.
            float comboLift = Mathf.Min(maxComboPitchBonus, Mathf.Max(0, comboCount - 1) * comboPitchStep);

            // 레이어 1 — 모든 타격이 공유하는 날카로운 타격 스냅.
            PlayWithPitch(Pick(_hit),
                Mathf.Lerp(0.74f, 0.92f, Mathf.Clamp01((power - 0.4f) / 1.0f)),
                Random.Range(0.95f, 1.03f) + comboLift);

            // 레이어 2 — 미디엄 이상 타격에 얹히는 묵직한 펀치 바디.
            if (power >= mediumHitIntensity)
            {
                PlayWithPitch(Pick(_punch),
                    Mathf.Lerp(0.42f, 0.72f, Mathf.Clamp01((power - mediumHitIntensity) / 0.7f)),
                    Random.Range(0.88f, 0.98f) + comboLift * 0.45f);
            }

            // 레이어 3 — 헤비 타격의 뼈 빠지는 크런치 + 서브 베이스 쿵.
            if (power >= heavyHitIntensity)
            {
                PlayWithPitch(Pick(_heavyCrunch), 0.70f, Random.Range(0.92f, 1.04f) + comboLift * 0.35f);
                PlayWithPitch(Pick(_heavyBoom), 0.50f, Random.Range(0.86f, 0.96f));
            }

            // 레이어 4 — 처형 블로우 전용 "KO" 크런치 팝.
            if (isKill)
            {
                PlayWithPitch(Pick(_heavyCrunch), 0.82f, Random.Range(1.06f, 1.16f));
                PlayWithPitch(Pick(_punchHeavy), 0.76f, Random.Range(0.92f, 1.02f));
            }
        }

        public void PlayHit()
        {
            PlayHitImpact(0.6f, 0, false);
        }

        public void PlayPickup() => PlayWithPitch(Pick(_pickup), 0.78f, Random.Range(0.96f, 1.08f));
        public void PlayHeal() => PlayWithPitch(Pick(_heal), 0.78f, Random.Range(1.00f, 1.06f));

        public void PlayBossRoar()
        {
            PlayWithPitch(Pick(_bossRoar), 0.86f, Random.Range(0.90f, 1.00f));
            PlayWithPitch(Pick(_heavyBoom), 0.52f, 0.88f);
        }

        public void PlayVictory()
        {
            PlayWithPitch(Pick(_victory), 0.90f, 1.00f);
            PlayMeowLayer(0.38f, 1.12f, 1.20f);
        }

        public void PlayGameOver() => PlayWithPitch(Pick(_gameOver), 0.88f, 1.00f);

        public void PlayShopBuy()
        {
            PlayWithPitch(Pick(_shopBuy), 0.78f, 1.00f);
            PlayWithPitch(Pick(_pickup), 0.52f, Random.Range(1.10f, 1.18f));
        }

        // ---- 상점 / UI (SimpleShopUI) ----
        public void PlayShopOpen()
        {
            PlayWithPitch(Pick(_shopOpen), 0.72f, 1.00f);
            PlayMeowLayer(0.28f, 1.04f, 1.14f);
        }

        public void PlayShopClose() => PlayWithPitch(Pick(_shopClose), 0.62f, 1.00f);

        public void PlayUiHover()
        {
            if (!TryThrottle(ref _lastUiHoverTime)) return;
            PlayWithPitch(Pick(_uiHover), 0.36f, Random.Range(0.96f, 1.05f));
        }

        public void PlayUiDeny()
        {
            if (!TryThrottle(ref _lastUiDenyTime)) return;
            PlayWithPitch(Pick(_uiDeny), 0.68f, 1.00f);
        }

        // ---- 쿵푸 무술 (냥권) ----
        public void PlayKungFuKick()
        {
            PlayWithPitch(Pick(_kick), 0.78f, Random.Range(0.96f, 1.06f));
            PlayWithPitch(Pick(_punchHeavy), 0.62f, Random.Range(1.02f, 1.10f));
        }

        public void PlayKungFuPalm()
        {
            PlayWithPitch(Pick(_heavyBoom), 0.86f, Random.Range(0.92f, 1.00f));
            PlayWithPitch(Pick(_punchHeavy), 0.76f, Random.Range(0.84f, 0.92f));
        }

        /// <summary>Parry: bell and metal ring together for a bright "챙~!".</summary>
        public void PlayKungFuParry()
        {
            PlayWithPitch(Pick(_parryBell), 0.88f, Random.Range(0.96f, 1.04f));
            PlayWithPitch(Pick(_parryMetal), 0.80f, Random.Range(1.06f, 1.16f));
        }

        // ---- 이동 / 벽타기 / 스킬 ----
        public void PlayWallRunStep()
        {
            if (!TryThrottle(ref _lastWallRunStepTime)) return;
            PlayStep(Pick(_wallStep), 0.50f, 0.96f, 1.18f);
        }

        public void PlayFootstep()
        {
            if (!TryThrottle(ref _lastFootstepTime)) return;
            PlayStep(Pick(_step), 0.44f, 0.92f, 1.10f);
        }

        /// <summary>
        /// Landing thud. Intensity 0..1 scales the step volume; above 0.5 a soft low hit
        /// layer is added for hard landings.
        /// </summary>
        public void PlayLanding(float intensity = 0.6f)
        {
            float clamped = Mathf.Clamp01(intensity);
            PlayStep(Pick(_step), Mathf.Lerp(0.38f, 0.68f, clamped), 0.72f, 0.84f);

            if (clamped > 0.5f)
            {
                PlayWithPitch(Pick(_hit), 0.28f, 0.78f);
            }
        }

        public void PlayJump()
        {
            PlayWithPitch(Pick(_jump), 0.52f, Random.Range(0.96f, 1.06f));
            PlayWithPitch(Pick(_dodge), 0.26f, Random.Range(1.22f, 1.30f));
        }

        public void PlayDoubleJump()
        {
            PlayWithPitch(Pick(_doubleJump), 0.66f, Random.Range(0.98f, 1.08f));
            PlayWithPitch(Pick(_swish), 0.48f, Random.Range(1.24f, 1.34f));
        }

        public void PlayWallJump()
        {
            PlayWithPitch(Pick(_wallJump), 0.70f, Random.Range(0.98f, 1.06f));
            PlayStep(Pick(_wallStep), 0.62f, 0.88f, 0.96f);
        }

        public void PlaySkillCast() => PlayWithPitch(Pick(_skillCast), 0.72f, Random.Range(0.96f, 1.06f));

        /// <summary>Heavy finisher impact: the loudest three-layer cue in the game.</summary>
        public void PlayHeavyImpact()
        {
            PlayWithPitch(Pick(_heavyBoom), 0.90f, Random.Range(0.90f, 0.98f));
            PlayWithPitch(Pick(_heavyCrunch), 0.70f, Random.Range(0.94f, 1.04f));
            PlayWithPitch(Pick(_punchHeavy), 0.65f, Random.Range(0.85f, 0.92f));
        }

        // ---- 월드 오브젝트 / 진행 ----

        /// <summary>Wooden barricade splintering apart.</summary>
        public void PlayBarricadeBreak()
        {
            PlayWithPitch(Pick(_barricade), 0.88f, Random.Range(0.92f, 1.02f));
            PlayWithPitch(Pick(_heavyCrunch), 0.76f, Random.Range(0.95f, 1.05f));
        }

        public void PlayZoneClear() => PlayWithPitch(Pick(_zoneClear), 0.82f, 1.00f);

        /// <summary>
        /// Ambient / dying-cat meow. Shared 0.08s cooldown so a chorus of calls cannot
        /// stack into clipping.
        /// </summary>
        public void PlayCatMeow(float pitchMin = 0.92f, float pitchMax = 1.15f)
        {
            float now = Time.unscaledTime;
            if (now - _lastCatMeowTime < CatMeowCooldown) return;
            _lastCatMeowTime = now;

            PlayMeowLayer(0.54f, pitchMin, pitchMax);
        }

        /// <summary>
        /// Meow layer for composite cues — deliberately not throttled (designed chorus),
        /// with the pitch range normalised so inverted arguments cannot break Random.Range.
        /// </summary>
        private void PlayMeowLayer(float volumeScale, float minPitch, float maxPitch)
        {
            float lo = Mathf.Min(minPitch, maxPitch);
            float hi = Mathf.Max(minPitch, maxPitch);
            PlayWithPitch(Pick(_catMeow), volumeScale, Random.Range(lo, hi));
        }

        /// <summary>Returns false when the same cue was triggered within the throttle window.</summary>
        private static bool TryThrottle(ref float lastTime)
        {
            float now = Time.unscaledTime;
            if (now - lastTime < RetriggerCooldown) return false;
            lastTime = now;
            return true;
        }

        /// <summary>
        /// Footsteps run on the dedicated step source so their random pitch never
        /// shifts a long one-shot (laser, victory, boss roar) that is still playing.
        /// </summary>
        private void PlayStep(AudioClip clip, float volumeScale, float minPitch, float maxPitch)
        {
            if (clip == null || _stepSource == null) return;
            EnsureClipAudioLoaded(clip);
            float volume = Mathf.Clamp01(volumeScale * masterVolume * sfxVolume);
            if (volume <= 0.0001f) return;
            _stepSource.pitch = Random.Range(minPitch, maxPitch);
            _stepSource.PlayOneShot(clip, volume);
        }

        private void Play(AudioClip clip, float volumeScale)
        {
            PlayWithPitch(clip, volumeScale, 1f);
        }

        private void PlayWithPitch(AudioClip clip, float volumeScale, float pitch)
        {
            if (clip == null) return;
            EnsureClipAudioLoaded(clip);
            float volume = Mathf.Clamp01(volumeScale * masterVolume * sfxVolume);
            if (volume <= 0.0001f) return;

            AudioSource source = RentPooledSource();
            if (source == null) return;

            source.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
            source.PlayOneShot(clip, volume);
        }

        /// <summary>
        /// First idle pool source, otherwise the oldest used one (round-robin), so a
        /// pitch change can never bleed into another still-playing cue.
        /// </summary>
        private AudioSource RentPooledSource()
        {
            if (_sfxPool == null || _sfxPool.Length == 0) return null;

            for (int i = 0; i < _sfxPool.Length; i++)
            {
                int index = (_nextPoolIndex + i) % _sfxPool.Length;
                AudioSource source = _sfxPool[index];
                if (source == null) continue;
                if (!source.isPlaying)
                {
                    _nextPoolIndex = (index + 1) % _sfxPool.Length;
                    return source;
                }
            }

            AudioSource fallback = _sfxPool[_nextPoolIndex];
            _nextPoolIndex = (_nextPoolIndex + 1) % _sfxPool.Length;
            if (fallback != null)
            {
                fallback.Stop();
                fallback.pitch = 1f;
            }
            return fallback;
        }

        /// <summary>
        /// Anti-repeat random pick: with two or more variants loaded it never plays the
        /// same clip twice in a row; with none loaded it degrades to the synthesised
        /// procedural fallback so a missing asset can never mute a cue entirely.
        /// </summary>
        private AudioClip Pick(AudioClip[] variants, ref int lastIndex, AudioClip fallback)
        {
            if (variants == null || variants.Length == 0) return fallback;
            if (variants.Length == 1) return variants[0];

            int index = Random.Range(0, variants.Length);
            if (index == lastIndex) index = (index + 1) % variants.Length;
            lastIndex = index;
            return variants[index];
        }

        /// <summary>Group convenience overload of <see cref="Pick(AudioClip[], ref int, AudioClip)"/>.</summary>
        private AudioClip Pick(CueGroup group)
        {
            if (group == null) return null;
            return Pick(group.Clips, ref group.LastIndex, group.Fallback);
        }

        /// <summary>Indexed variant access that clamps instead of throwing; null when empty.</summary>
        private static AudioClip At(AudioClip[] variants, int index)
        {
            if (variants == null || variants.Length == 0) return null;
            return variants[Mathf.Clamp(index, 0, variants.Length - 1)];
        }

        // ------------------------------------------------------------------
        // Clip bank: real CC0 variants from Resources/SFX + procedural fallback
        // ------------------------------------------------------------------

        /// <summary>
        /// One cue family: the clips resolved from the AudioLibrary catalog (preferred)
        /// or the Resources/SFX variants, the anti-repeat cursor, and a procedural clip
        /// built only when every source failed to load. Catalog and Resource clips are
        /// shared project assets — only <see cref="Fallback"/> ever reaches
        /// <see cref="_ownedClips"/>, so OnDestroy never destroys a project asset.
        /// </summary>
        private sealed class CueGroup
        {
            public AudioClip[] Clips = System.Array.Empty<AudioClip>();
            public AudioClip Fallback;
            public int LastIndex = -1;
            public System.Func<float[], System.Random, AudioClip> Builder;
        }

        private void BuildClipBank()
        {
            _ownedClips.Clear();
            _allGroups.Clear();
            LoadedResourceClipCount = 0;

            // 인스펙터에 연결되지 않았으면 Resources에서 오디오 라이브러리 카탈로그를 자동 로드한다.
            if (audioLibrary == null)
            {
                audioLibrary = Resources.Load<AudioLibraryAsset>(NyangrakResourcePaths.AudioLibraryAssetPath);
                if (audioLibrary == null)
                {
                    Debug.LogWarning($"[SoundManager] AudioLibrary 카탈로그를 찾지 못했습니다 ({NyangrakResourcePaths.AudioLibraryAssetPath}). 기존 Resources/SFX 폴백과 절차 합성으로 진행합니다.");
                }
            }

            // 타격 계열
            LoadGroup(_punch, "punch", BuildPunch, "punch_0", "punch_1", "punch_2", "punch_3");
            LoadGroup(_punchHeavy, "punch_heavy", BuildPunchHeavy, "punch_heavy_0", "punch_heavy_1", "punch_heavy_2");
            LoadGroup(_swish, "swish", BuildSwish, "swish_0", "swish_1", "swish_2", "swish_3");
            LoadGroup(_kick, "kick", BuildKick, "kick_0", "kick_1", "kick_2");
            LoadGroup(_hit, "hit", BuildHit, "hit_0", "hit_1", "hit_2");
            LoadGroup(_heavyBoom, "heavy_boom", BuildHeavyBoom, "heavy_boom_0", "heavy_boom_1");
            LoadGroup(_heavyCrunch, "heavy_crunch", BuildHeavyCrunch, "heavy_crunch_0", "heavy_crunch_1");
            LoadGroup(_parryBell, "parry_bell", BuildParryBell, "parry_bell_0", "parry_bell_1");
            LoadGroup(_parryMetal, "parry_metal", BuildParryMetal, "parry_metal_0", "parry_metal_1");

            // 액션 계열
            LoadGroup(_laser, "laser", BuildLaser, "laser_0", "laser_1");
            LoadGroup(_slam, "slam", BuildBellySlam, "slam_0", "slam_1");
            LoadGroup(_dodge, "dodge", BuildDodge, "dodge_0", "dodge_1");
            LoadGroup(_perfectDodge, "perfect_dodge", BuildPerfectDodge, "perfect_dodge_0", "perfect_dodge_1");
            LoadGroup(_barricade, "barricade", BuildBarricade, "barricade_0", "barricade_1");

            // 이동 계열
            LoadGroup(_step, "step", BuildFootstep, "step_0", "step_1", "step_2", "step_3");
            LoadGroup(_wallStep, "wallstep", BuildWallRunStep, "wallstep_0", "wallstep_1", "wallstep_2");
            LoadGroup(_jump, "jump", BuildJump, "jump");
            LoadGroup(_doubleJump, "double_jump", BuildDoubleJump, "double_jump");
            LoadGroup(_wallJump, "wall_jump", BuildWallJump, "wall_jump");
            LoadGroup(_skillCast, "skill_cast", BuildSkillCast, "skill_cast");

            // 수집 / 상점 / UI 계열
            LoadGroup(_pickup, "pickup", BuildPickup, "pickup_0", "pickup_1");
            LoadGroup(_heal, "heal", BuildHeal, "heal");
            LoadGroup(_shopOpen, "shop_open", BuildShopOpen, "shop_open");
            LoadGroup(_shopClose, "shop_close", BuildShopClose, "shop_close");
            LoadGroup(_shopBuy, "shop_buy", BuildShopBuy, "shop_buy");
            LoadGroup(_uiHover, "ui_hover", BuildUiHover, "ui_hover_0", "ui_hover_1");
            LoadGroup(_uiDeny, "ui_deny", BuildUiDeny, "ui_deny");

            // 고양이 / 보스 / 진행 계열
            LoadGroup(_catMeow, "cat_meow", BuildCatMeow, "cat_meow_0", "cat_meow_1", "cat_meow_2");
            LoadGroup(_bossRoar, "boss_roar", BuildBossRoar, "boss_roar");
            LoadGroup(_zoneClear, "zone_clear", BuildZoneClear, "zone_clear");
            LoadGroup(_victory, "victory", BuildVictory, "victory");
            LoadGroup(_gameOver, "gameover", BuildGameOver, "gameover");

            // 외부 클립이 모두 정상 로드되면 합성을 완전히 건너뛴다 → Awake가 즉시 끝난다.
            SynthesizeMissingFallbacks();

            if (audioLibrary != null)
            {
                Debug.Log($"[SoundManager] AudioLibrary '{audioLibrary.name}' 적용: 카탈로그에서 클립 {LoadedResourceClipCount}개 직접 참조로 해결 (큐 {_allGroups.Count}종).");
            }
        }

        /// <summary>
        /// Registers one cue family. Clips resolve from the AudioLibrary catalog by
        /// <paramref name="cueId"/> first (direct references — never owned); only a cue
        /// the catalog does not cover falls back to its Resources/SFX variants, and
        /// <see cref="SynthesizeMissingFallbacks"/> synthesises a procedural clip when
        /// both sources fail.
        /// </summary>
        private void LoadGroup(CueGroup group, string cueId, System.Func<float[], System.Random, AudioClip> builder,
            params string[] fallbackResourceNames)
        {
            group.Builder = builder;
            group.Fallback = null;
            group.LastIndex = -1;

            AudioClip[] resolved = System.Array.Empty<AudioClip>();

            // 1순위: 오디오 라이브러리 카탈로그의 직접 참조. 프로젝트 에셋이므로 절대 _ownedClips에 넣지 않는다.
            if (audioLibrary != null && audioLibrary.TryGetClips(cueId, out AudioClip[] libClips))
            {
                List<AudioClip> valid = new List<AudioClip>(libClips.Length);
                for (int i = 0; i < libClips.Length; i++)
                {
                    AudioClip clip = libClips[i];
                    if (clip == null) continue;
                    EnsureClipAudioLoaded(clip);
                    valid.Add(clip);
                }

                if (valid.Count > 0)
                {
                    resolved = valid.ToArray();
                    LoadedResourceClipCount += resolved.Length;
                }
            }

            // 2순위: 카탈로그가 커버하지 않는 큐만 Resources/SFX 문자열 폴백.
            if (resolved.Length == 0)
            {
                resolved = LoadVariants(fallbackResourceNames);
            }

            group.Clips = resolved;
            _allGroups.Add(group);
        }

        /// <summary>Fallback: loads every named clip from Assets/Resources/SFX (no extension), skipping misses.</summary>
        private static AudioClip[] LoadVariants(params string[] names)
        {
            if (names == null || names.Length == 0) return System.Array.Empty<AudioClip>();

            List<AudioClip> loaded = new List<AudioClip>(names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                AudioClip clip = LoadOne(names[i]);
                if (clip != null) loaded.Add(clip);
            }

            return loaded.Count > 0 ? loaded.ToArray() : System.Array.Empty<AudioClip>();
        }

        private static AudioClip LoadOne(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            AudioClip clip = Resources.Load<AudioClip>(NyangrakResourcePaths.SfxPrefix + name);
            if (clip == null)
            {
                // 오타/삭제된 에셋을 즉시 드러내기 위해 폴백으로 덮이더라도 반드시 경고를 남긴다.
                Debug.LogWarning($"[SoundManager] Missing SFX resource: {NyangrakResourcePaths.SfxPrefix}{name} (falling back if group empty)");
                return null;
            }
            EnsureClipAudioLoaded(clip);
            return clip;
        }

        /// <summary>스트리밍 오디오 클립이 아직 언로드 상태면 데이터 로드를 예약한다.</summary>
        private static void EnsureClipAudioLoaded(AudioClip clip)
        {
            if (clip == null) return;
            if (clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
        }

        /// <summary>
        /// Synthesises a procedural clip only for families whose every variant failed to
        /// load, so a missing or renamed asset degrades to the old goofy synth sound
        /// instead of silence. Resource-loaded clips are never touched here.
        /// </summary>
        private void SynthesizeMissingFallbacks()
        {
            float[] scratch = null;
            System.Random rng = null;

            for (int i = 0; i < _allGroups.Count; i++)
            {
                CueGroup group = _allGroups[i];
                if (group == null || group.Clips.Length > 0 || group.Builder == null) continue;

                // 최장 폴백 클립(2.25s)에 맞춘 재사용 스크래치 버퍼를 실제 필요 시점에 만든다.
                if (scratch == null)
                {
                    scratch = new float[Mathf.CeilToInt(SampleRate * 2.25f)];
                    rng = new System.Random(20260417);
                }

                group.Fallback = Track(group.Builder(scratch, rng));
            }
        }

        private AudioClip Track(AudioClip clip)
        {
            if (clip != null) _ownedClips.Add(clip);
            return clip;
        }

        private AudioClip BuildPunch(float[] scratch, System.Random rng)
        {
            const float duration = 0.16f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;
            float noiseState = 0f;
            float noiseStateAlpha = LowPassAlpha(1900f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float bodyEnv = Mathf.Exp(-t * 24f);
                float freq = Mathf.Lerp(170f, 55f, Mathf.Clamp01(t * 14f));
                phase += freq / SampleRate;

                float body = Mathf.Sin(phase * TwoPi) * bodyEnv;
                float noise = LowPassFast(ref noiseState, Noise(rng), noiseStateAlpha) * Mathf.Exp(-t * 55f);
                float click = Mathf.Sin(t * TwoPi * 1450f) * Mathf.Exp(-t * 180f) * 0.18f;
                float sub = Mathf.Sin(phase * TwoPi * 0.5f) * bodyEnv * 0.25f;

                buffer[i] = body * 0.9f + noise * 0.55f + click + sub;
            }

            return MakeClip("SFX_Punch", buffer, 0.9f);
        }

        private AudioClip BuildPerfectDodge(float[] scratch, System.Random rng)
        {
            const float duration = 0.85f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            // Bright rising chime: E6 -> B6 -> E7, plus a shimmering octave.
            AddTone(buffer, 0.00f, 0.12f, 1318.51f, 0.40f, WaveKind.Sine, 0.002f, 12f);
            AddTone(buffer, 0.07f, 0.14f, 1975.53f, 0.38f, WaveKind.Sine, 0.002f, 10f);
            AddTone(buffer, 0.15f, 0.22f, 2637.02f, 0.42f, WaveKind.Triangle, 0.002f, 7f);
            AddTone(buffer, 0.15f, 0.28f, 5274.04f, 0.10f, WaveKind.Sine, 0.002f, 9f);

            // Slow-motion "swooosh": a low sine sweeping down while noise washes past.
            float sweepState = 0f;
            float sweepStateAlpha = LowPassAlpha(280f);
            float sweepPhase = 0f;
            float noiseState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                float sweepFreq = Mathf.Lerp(420f, 85f, Mathf.Clamp01(progress * 1.25f));
                sweepPhase += sweepFreq / SampleRate;
                float sweepEnv = Mathf.Clamp01(progress / 0.08f) * Mathf.Exp(-progress * 3.1f);
                float sweep = Mathf.Sin(sweepPhase * TwoPi) * sweepEnv * 0.32f;

                // Airy rush that peaks early and tails off, like time stretching out.
                float rush = LowPass(ref noiseState, Noise(rng), Mathf.Lerp(4200f, 900f, progress)) *
                             Mathf.Clamp01(progress / 0.04f) *
                             Mathf.Exp(-progress * 4.2f) * 0.22f;

                buffer[i] += sweep + rush;

                // Faint sub tail to sell the slow-down.
                LowPassFast(ref sweepState, sweep, sweepStateAlpha);
                buffer[i] += sweepState * 0.35f * (1f - progress);
            }

            return MakeClip("SFX_PerfectDodge", buffer, 0.9f);
        }

        private AudioClip BuildLaser(float[] scratch, System.Random rng)
        {
            const float duration = 0.5f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                float freq = Mathf.Lerp(1650f, 170f, Mathf.Pow(progress, 0.55f));
                freq *= 1f + 0.02f * Mathf.Sin(t * TwoPi * 36f);
                phase += freq / SampleRate;

                float env = Mathf.Clamp01(t * 140f) *
                            Mathf.Exp(-t * 4.2f) *
                            Mathf.Clamp01((duration - t) / 0.03f);

                float tone = Mathf.Sin(phase * TwoPi) +
                             0.35f * Mathf.Sin(phase * TwoPi * 0.5f) +
                             0.12f * Square(phase);
                float zap = Noise(rng) * Mathf.Exp(-t * 10f) * 0.12f;

                buffer[i] = (tone + zap) * env * 0.6f;
            }

            return MakeClip("SFX_Laser", buffer, 0.88f);
        }

        private AudioClip BuildBellySlam(float[] scratch, System.Random rng)
        {
            const float duration = 0.8f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;
            float squishPhase = 0f;
            float rumbleState = 0f;
            float rumbleStateAlpha = LowPassAlpha(420f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                float freq = Mathf.Lerp(110f, 33f, Mathf.Clamp01(t * 3f));
                freq *= 1f + 0.09f * Mathf.Sin(t * TwoPi * 7.5f) *
                        Mathf.Clamp01((t - 0.06f) * 5f);
                phase += freq / SampleRate;

                float boom = Mathf.Sin(phase * TwoPi) * Mathf.Exp(-t * 5.2f);
                float rumble = LowPassFast(ref rumbleState, Noise(rng), rumbleStateAlpha) * Mathf.Exp(-t * 6f);

                float squishFreq = Mathf.Lerp(240f, 110f, Mathf.Clamp01(t * 2.2f));
                squishPhase += squishFreq / SampleRate;
                float squish = Mathf.Sin(squishPhase * TwoPi) * Mathf.Exp(-t * 10f) * 0.28f;

                buffer[i] = boom * 0.95f + rumble * 0.7f + squish;
            }

            return MakeClip("SFX_BellySlam", buffer, 0.95f);
        }

        private AudioClip BuildDodge(float[] scratch, System.Random rng)
        {
            const float duration = 0.36f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float whooshState = 0f;
            float whooshStateAlpha = LowPassAlpha(2800f);
            float boingPhase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                float whoosh = LowPassFast(ref whooshState, Noise(rng), whooshStateAlpha) *
                               Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress / 0.75f)) * 0.35f;

                float freq = Mathf.Lerp(920f, 240f, Mathf.Clamp01(progress * 1.5f));
                freq *= 1f + 0.07f * Mathf.Sin(t * TwoPi * 22f);
                boingPhase += freq / SampleRate;

                float env = Mathf.Exp(-t * 7f) * Mathf.Clamp01(t * 200f);
                float boing = Mathf.Sin(boingPhase * TwoPi) * env * 0.45f;

                buffer[i] = whoosh + boing;
            }

            return MakeClip("SFX_Dodge", buffer, 0.85f);
        }

        private AudioClip BuildHit(float[] scratch, System.Random rng)
        {
            const float duration = 0.32f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float crunchState = 0f;
            float crunchStateAlpha = LowPassAlpha(3200f);
            float squeakPhase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                float crunch = LowPassFast(ref crunchState, Noise(rng), crunchStateAlpha) *
                               Mathf.Exp(-t * 32f) * 0.55f;

                float freq = Mathf.Lerp(1350f, 480f, Mathf.Clamp01(t * 5f));
                freq *= 1f + 0.12f * Mathf.Sin(t * TwoPi * 19f);
                squeakPhase += freq / SampleRate;
                float squeak = Mathf.Sin(squeakPhase * TwoPi) *
                               Mathf.Exp(-t * 8f) * Mathf.Clamp01(t * 120f) * 0.55f;

                float thud = Mathf.Sin(t * TwoPi * 90f) * Mathf.Exp(-t * 20f) * 0.5f;
                buffer[i] = crunch + squeak + thud;
            }

            return MakeClip("SFX_Hit", buffer, 0.9f);
        }

        private AudioClip BuildPickup(float[] scratch, System.Random rng)
        {
            const float duration = 0.42f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            AddTone(buffer, 0.00f, 0.10f, 987.77f, 0.50f, WaveKind.Square, 0.003f, 9f);
            AddTone(buffer, 0.075f, 0.30f, 1318.51f, 0.45f, WaveKind.Square, 0.003f, 8f);
            AddTone(buffer, 0.075f, 0.30f, 2637.02f, 0.14f, WaveKind.Sine, 0.003f, 10f);
            AddTone(buffer, 0.075f, 0.30f, 1975.53f, 0.10f, WaveKind.Sine, 0.003f, 9f);

            float shimmerState = 0f;
            float shimmerStateAlpha = LowPassAlpha(6000f);
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                buffer[i] += LowPassFast(ref shimmerState, Noise(rng), shimmerStateAlpha) *
                             Mathf.Exp(-t * 14f) * 0.07f;
            }

            return MakeClip("SFX_Pickup", buffer, 0.88f);
        }

        private AudioClip BuildHeal(float[] scratch, System.Random rng)
        {
            const float duration = 0.8f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f };

            for (int i = 0; i < notes.Length; i++)
            {
                float start = i * 0.10f;
                AddTone(buffer, start, 0.42f, notes[i], 0.34f, WaveKind.Sine, 0.01f, 3.6f);
                AddTone(buffer, start, 0.35f, notes[i] * 2f, 0.09f, WaveKind.Triangle, 0.01f, 5f);
            }

            AddTone(buffer, 0.34f, 0.45f, 1567.98f, 0.16f, WaveKind.Sine, 0.02f, 3f);

            float airState = 0f;
            float airStateAlpha = LowPassAlpha(3000f);
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float n = Noise(rng);
                float low = LowPassFast(ref airState, n, airStateAlpha);
                float air = (n - low) * Mathf.Clamp01(t * 2f) *
                            Mathf.Clamp01((duration - t) / 0.2f) * 0.06f;
                buffer[i] += air;
            }

            return MakeClip("SFX_Heal", buffer, 0.88f);
        }

        private AudioClip BuildBossRoar(float[] scratch, System.Random rng)
        {
            const float duration = 1.4f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;
            float growlState = 0f;
            float growlStateAlpha = LowPassAlpha(520f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                float env = Mathf.Clamp01(t / 0.16f) *
                            Mathf.Clamp01((duration - t) / 0.35f);

                float freq = Mathf.Lerp(95f, 48f, progress);
                freq *= 1f + 0.09f * Mathf.Sin(t * TwoPi * 8.5f) +
                        0.035f * Mathf.Sin(t * TwoPi * 23f);
                phase += freq / SampleRate;

                float growl = SoftClip(Mathf.Sin(phase * TwoPi) * 2.4f) * 0.75f;
                float sub = Mathf.Sin(phase * TwoPi * 0.5f) * 0.4f;
                float formant = Mathf.Sin(phase * TwoPi * 3.1f) * 0.12f;
                float noise = LowPassFast(ref growlState, Noise(rng), growlStateAlpha) * 0.75f;

                buffer[i] = (growl + sub + formant + noise) * env;
            }

            return MakeClip("SFX_BossRoar", buffer, 0.95f);
        }

        private AudioClip BuildVictory(float[] scratch, System.Random rng)
        {
            const float duration = 1.95f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            AddTone(buffer, 0.00f, 0.16f, 523.25f, 0.36f, WaveKind.Square, 0.005f, 4f);
            AddTone(buffer, 0.15f, 0.16f, 659.25f, 0.36f, WaveKind.Square, 0.005f, 4f);
            AddTone(buffer, 0.30f, 0.16f, 783.99f, 0.36f, WaveKind.Square, 0.005f, 4f);
            AddTone(buffer, 0.45f, 0.34f, 1046.50f, 0.40f, WaveKind.Square, 0.005f, 3f);
            AddTone(buffer, 0.45f, 0.34f, 523.25f, 0.20f, WaveKind.Triangle, 0.01f, 2.5f);

            float[] chord = { 523.25f, 659.25f, 783.99f, 1046.50f };
            for (int i = 0; i < chord.Length; i++)
            {
                AddTone(buffer, 0.72f, 1.15f, chord[i], 0.17f, WaveKind.Triangle, 0.02f, 2.1f);
            }
            AddTone(buffer, 0.72f, 1.15f, 261.63f, 0.22f, WaveKind.Sine, 0.02f, 1.8f);

            float[] sparkle = { 1567.98f, 2093.00f, 2637.02f };
            for (int i = 0; i < sparkle.Length; i++)
            {
                AddTone(buffer, 0.75f + i * 0.07f, 0.4f, sparkle[i], 0.08f,
                        WaveKind.Sine, 0.002f, 5f);
            }

            return MakeClip("SFX_Victory", buffer, 0.9f);
        }

        private AudioClip BuildGameOver(float[] scratch, System.Random rng)
        {
            const float duration = 2.15f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            AddTone(buffer, 0.00f, 0.34f, 311.13f, 0.32f, WaveKind.Saw, 0.03f, 2.2f, 5.5f, 0.012f);
            AddTone(buffer, 0.28f, 0.34f, 293.66f, 0.32f, WaveKind.Saw, 0.02f, 2.2f, 5.5f, 0.012f);
            AddTone(buffer, 0.56f, 0.36f, 277.18f, 0.32f, WaveKind.Saw, 0.02f, 2.1f, 5.5f, 0.014f);

            int start = Mathf.RoundToInt(0.82f * SampleRate);
            int length = Mathf.RoundToInt(1.2f * SampleRate);
            float phase = 0f;
            float smoothState = 0f;
            float smoothStateAlpha = LowPassAlpha(1500f);

            for (int i = 0; i < length; i++)
            {
                int index = start + i;
                if (index >= buffer.Length) break;

                float t = i / (float)SampleRate;
                float progress = Mathf.Clamp01(t / 1.2f);

                float freq = Mathf.Lerp(246.94f, 164.81f, progress);
                freq *= 1f + 0.02f * Mathf.Sin(t * TwoPi * 6.5f);
                phase += freq / SampleRate;

                float env = Mathf.Clamp01(t / 0.05f) *
                            Mathf.Clamp01((1.2f - t) / 0.25f) *
                            Mathf.Exp(-t * 0.4f);

                float tone = Mathf.Sin(phase * TwoPi) * 0.6f + Saw(phase) * 0.25f;
                buffer[index] += LowPassFast(ref smoothState, tone, smoothStateAlpha) * env * 0.45f;
            }

            AddTone(buffer, 0.82f, 1.1f, 130.81f, 0.16f, WaveKind.Sine, 0.05f, 1.5f);

            return MakeClip("SFX_GameOver", buffer, 0.9f);
        }

        private AudioClip BuildShopBuy(float[] scratch, System.Random rng)
        {
            const float duration = 0.52f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            AddTone(buffer, 0.00f, 0.08f, 120f, 0.30f, WaveKind.Sine, 0.002f, 25f);
            AddTone(buffer, 0.02f, 0.09f, 1567.98f, 0.30f, WaveKind.Square, 0.002f, 11f);
            AddTone(buffer, 0.10f, 0.35f, 2093.00f, 0.25f, WaveKind.Square, 0.002f, 7f);
            AddTone(buffer, 0.10f, 0.35f, 3135.96f, 0.08f, WaveKind.Sine, 0.002f, 8f);
            AddTone(buffer, 0.10f, 0.35f, 4186.01f, 0.05f, WaveKind.Sine, 0.002f, 9f);

            float rattleState = 0f;
            float rattleStateAlpha = LowPassAlpha(5000f);
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                buffer[i] += LowPassFast(ref rattleState, Noise(rng), rattleStateAlpha) *
                             Mathf.Exp(-t * 20f) * 0.1f;
            }

            return MakeClip("SFX_ShopBuy", buffer, 0.88f);
        }

        // ------------------------------------------------------------------
        // Shop / UI — alley bell, door latch, hover tick, "can't buy" bonk
        // ------------------------------------------------------------------

        private AudioClip BuildShopOpen(float[] scratch, System.Random rng)
        {
            const float duration = 0.26f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            // 가게 종의 두 음 상승 차임(E5 -> B5). 옥타브 배음으로 밝은 네온 울림을 만든다.
            AddTone(buffer, 0.000f, 0.090f, 659.25f, 0.42f, WaveKind.Sine, 0.002f, 16f);
            AddTone(buffer, 0.000f, 0.090f, 1318.51f, 0.12f, WaveKind.Sine, 0.002f, 20f);
            AddTone(buffer, 0.055f, 0.200f, 987.77f, 0.46f, WaveKind.Sine, 0.002f, 9f);
            AddTone(buffer, 0.055f, 0.200f, 1975.53f, 0.14f, WaveKind.Sine, 0.002f, 12f);
            AddTone(buffer, 0.055f, 0.200f, 2959.30f, 0.05f, WaveKind.Sine, 0.002f, 16f);

            // 종의 잔광: 짧게 흩어지는 고역 셔머.
            float shimmerState = 0f;
            float shimmerStateAlpha = LowPassAlpha(5200f);
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                buffer[i] += LowPassFast(ref shimmerState, Noise(rng), shimmerStateAlpha) *
                             Mathf.Exp(-t * 24f) * 0.08f;
            }

            // t=0의 기계식 걸쇠 '찰칵': 문이 실제로 열리는 질감.
            int clickLength = Mathf.RoundToInt(0.016f * SampleRate);
            float clickState = 0f;
            float clickStateAlpha = LowPassAlpha(7000f);
            for (int i = 0; i < clickLength && i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float band = Noise(rng);
                float low = LowPassFast(ref clickState, band, clickStateAlpha);
                float crack = (band - low) * Mathf.Exp(-t * 380f) * 0.42f;
                float snap = Mathf.Sin(t * TwoPi * 2350f) * Mathf.Exp(-t * 300f) * 0.16f;
                buffer[i] += crack + snap;
            }

            return MakeClip("SFX_ShopOpen", buffer, 0.9f);
        }

        private AudioClip BuildShopClose(float[] scratch, System.Random rng)
        {
            const float duration = 0.16f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float whooshState = 0f;
            float thumpPhase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 3200Hz -> 700Hz로 내려앉는 노이즈 스윕: 부드럽게 닫히는 공기 흐름.
                float sweep = Mathf.Lerp(3200f, 700f, Mathf.Clamp01(progress * 1.15f));
                float whoosh = LowPass(ref whooshState, Noise(rng), sweep) *
                               Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress)) * 0.55f;

                // 낮게 가라앉는 '톡' — 걸쇠가 가볍게 물린다.
                float thumpFreq = Mathf.Lerp(320f, 120f, Mathf.Clamp01(t * 26f));
                thumpPhase += thumpFreq / SampleRate;
                float thump = Mathf.Sin(thumpPhase * TwoPi) * Mathf.Exp(-t * 34f) * 0.45f;

                buffer[i] = whoosh + thump;
            }

            // 걸쇠 탭은 2.6kHz로 눌러 담아 날카롭지 않게 만든다.
            int tapStart = Mathf.RoundToInt(0.028f * SampleRate);
            int tapLength = Mathf.RoundToInt(0.055f * SampleRate);
            float tapState = 0f;
            float tapStateAlpha = LowPassAlpha(2600f);

            for (int i = 0; i < tapLength; i++)
            {
                int index = tapStart + i;
                if (index >= buffer.Length) break;

                float t = i / (float)SampleRate;
                float tap = LowPassFast(ref tapState, Noise(rng), tapStateAlpha) * Mathf.Exp(-t * 85f) * 0.40f;
                float body = Mathf.Sin(t * TwoPi * 430f) * Mathf.Exp(-t * 60f) * 0.22f;
                buffer[index] += tap + body;
            }

            return MakeClip("SFX_ShopClose", buffer, 0.85f);
        }

        private AudioClip BuildUiHover(float[] scratch, System.Random rng)
        {
            const float duration = 0.045f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 920Hz -> 1280Hz로 살짝 튀어 오르는 나무 블록 피치 팝.
                float freq = Mathf.Lerp(920f, 1280f, Mathf.Clamp01(progress * 1.6f));
                phase += freq / SampleRate;

                float env = Mathf.Clamp01(t / 0.0015f) * Mathf.Exp(-t * 95f);
                float body = Mathf.Sin(phase * TwoPi) * 0.70f +
                             Mathf.Sin(phase * TwoPi * 2f) * 0.18f;

                // 첫 순간의 나무 타격감을 주는 아주 짧은 노이즈 틱.
                float tick = i < 20 ? Noise(rng) * (1f - i / 20f) * 0.30f : 0f;

                buffer[i] = (body + tick) * env;
            }

            return MakeClip("SFX_UiHover", buffer, 0.55f);
        }

        private AudioClip BuildUiDeny(float[] scratch, System.Random rng)
        {
            const float duration = 0.20f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            // 첫 음(240Hz)은 살짝 떨리는 트라이앵글로 '삐-' 하는 버즈를 준다.
            AddTone(buffer, 0.000f, 0.085f, 240f, 0.46f, WaveKind.Triangle, 0.004f, 15f, 18f, 0.030f);
            AddTone(buffer, 0.000f, 0.085f, 120f, 0.20f, WaveKind.Sine, 0.004f, 13f);

            // 두 번째 음(165Hz)은 더 낮게 가라앉는 '뽁'.
            AddTone(buffer, 0.072f, 0.120f, 165f, 0.50f, WaveKind.Triangle, 0.004f, 14f, 14f, 0.035f);
            AddTone(buffer, 0.072f, 0.120f, 82.5f, 0.22f, WaveKind.Sine, 0.004f, 12f);

            // 부드러운 저역 통과로 고역을 덜어 귀를 찌르지 않게 다듬는다.
            float smoothState = 0f;
            float smoothStateAlpha = LowPassAlpha(1600f);
            for (int i = 0; i < buffer.Length; i++)
            {
                buffer[i] = LowPassFast(ref smoothState, buffer[i], smoothStateAlpha);
            }

            return MakeClip("SFX_UiDeny", buffer, 0.88f);
        }

        // ------------------------------------------------------------------
        // Kung Fu (냥권) — wind-whip kick, chi palm boom, bronze gong parry
        // ------------------------------------------------------------------

        private AudioClip BuildKungFuKick(float[] scratch, System.Random rng)
        {
            const float duration = 0.24f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float whooshPhase = 0f;
            float noiseState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 발차기 궤적을 그리는 바람 휘슬: 좁은 대역 노이즈가 위로 스윕한다.
                float sweep = Mathf.Lerp(900f, 3400f, Mathf.Clamp01(progress * 1.6f));
                float whistle = LowPass(ref noiseState, Noise(rng), sweep) *
                                Mathf.Clamp01(progress / 0.10f) *
                                Mathf.Exp(-progress * 2.6f) * 0.55f;
                buffer[i] += whistle;

                float whooshFreq = Mathf.Lerp(320f, 120f, Mathf.Clamp01(progress * 1.9f));
                whooshPhase += whooshFreq / SampleRate;
                buffer[i] += Mathf.Sin(whooshPhase * TwoPi) *
                             Mathf.Clamp01(progress / 0.06f) *
                             Mathf.Exp(-progress * 3.4f) * 0.24f;
            }

            // 0.09s 지점의 날카로운 발차기 임팩트.
            int start = Mathf.RoundToInt(0.09f * SampleRate);
            int length = Mathf.RoundToInt(0.14f * SampleRate);
            float thumpPhase = 0f;
            float snapPhase = 0f;
            float crackState = 0f;
            float crackStateAlpha = LowPassAlpha(7200f);
            float clothState = 0f;
            float clothStateAlpha = LowPassAlpha(1500f);

            for (int i = 0; i < length; i++)
            {
                int index = start + i;
                if (index >= buffer.Length) break;

                float t = i / (float)SampleRate;

                float thumpFreq = Mathf.Lerp(210f, 62f, Mathf.Clamp01(t * 26f));
                thumpPhase += thumpFreq / SampleRate;
                float thump = Mathf.Sin(thumpPhase * TwoPi) * Mathf.Exp(-t * 38f) * 0.95f;

                // "짝!" 하는 단단한 크래크: 고역 노이즈 + 금속성 사인.
                float crack = LowPassFast(ref crackState, Noise(rng), crackStateAlpha) * Mathf.Exp(-t * 120f) * 0.85f;
                snapPhase += 2350f / SampleRate;
                float snap = Mathf.Sin(snapPhase * TwoPi) * Mathf.Exp(-t * 130f) * 0.45f;

                float cloth = LowPassFast(ref clothState, Noise(rng), clothStateAlpha) * Mathf.Exp(-t * 55f) * 0.30f;

                buffer[index] += thump + crack + snap + cloth;
            }

            return MakeClip("SFX_KungFuKick", buffer, 0.92f);
        }

        private AudioClip BuildKungFuPalm(float[] scratch, System.Random rng)
        {
            const float duration = 0.42f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            float boomState = 0f;
            float boomStateAlpha = LowPassAlpha(260f);
            float boomPhase = 0f;
            float airState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 장풍의 저역 압력: 95Hz에서 34Hz로 가라앉는 서브 베이스.
                float boomFreq = Mathf.Lerp(95f, 34f, Mathf.Clamp01(t * 5.5f));
                boomPhase += boomFreq / SampleRate;
                float boom = Mathf.Sin(boomPhase * TwoPi) * Mathf.Exp(-t * 7.2f);
                LowPassFast(ref boomState, boom, boomStateAlpha);
                buffer[i] += boom * 0.72f + boomState * 0.55f;

                // 손바닥을 밀어내는 공기 마찰.
                float whoosh = LowPass(ref airState, Noise(rng), Mathf.Lerp(2600f, 900f, progress)) *
                               Mathf.Clamp01(t / 0.05f) *
                               Mathf.Exp(-t * 9f) * 0.34f;
                buffer[i] += whoosh;
            }

            // 중고역 충격파 크래크 (장풍이 명중하는 순간).
            int start = Mathf.RoundToInt(0.055f * SampleRate);
            int length = Mathf.RoundToInt(0.18f * SampleRate);
            float crackState = 0f;
            float crackStateAlpha = LowPassAlpha(900f);

            for (int i = 0; i < length; i++)
            {
                int index = start + i;
                if (index >= buffer.Length) break;

                float t = i / (float)SampleRate;

                float band = Noise(rng);
                float low = LowPassFast(ref crackState, band, crackStateAlpha);
                float high = (band - low) * Mathf.Exp(-t * 42f) * 0.9f;
                buffer[index] += high;

                // 짧은 금속성 스냅으로 "쾅"의 날을 세운다.
                buffer[index] += Mathf.Sin(t * TwoPi * 1840f) * Mathf.Exp(-t * 75f) * 0.32f;
                buffer[index] += Mathf.Sin(t * TwoPi * 2760f) * Mathf.Exp(-t * 95f) * 0.18f;
            }

            // 잔향: 낮게 깔리는 공명.
            AddTone(buffer, 0.06f, 0.32f, 68.5f, 0.22f, WaveKind.Sine, 0.01f, 6.5f);

            return MakeClip("SFX_KungFuPalm", buffer, 0.94f);
        }

        private AudioClip BuildKungFuParry(float[] scratch, System.Random rng)
        {
            const float duration = 0.68f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            // 중국 무술 청동 징("챙~!"): 비화성 배음이 겹쳐 금속 울림을 만든다.
            float[] partials = { 1f, 1.51f, 2.03f, 2.76f, 3.42f, 5.40f, 8.93f };
            float[] gains = { 0.50f, 0.34f, 0.26f, 0.22f, 0.14f, 0.10f, 0.05f };
            float[] decays = { 3.2f, 4.1f, 5.0f, 5.8f, 7.4f, 9.6f, 14f };
            const float fundamental = 523.25f;

            for (int i = 0; i < partials.Length; i++)
            {
                // 비화성 배음을 각기 다른 감쇠로 겹쳐 청동 징의 금속 울림을 만든다.
                AddTone(buffer, 0f, duration, fundamental * partials[i], gains[i],
                    WaveKind.Sine, 0.002f, decays[i]);
            }

            // 지속되는 맥놀이(beating)로 징의 살아있는 떨림을 흉내낸다.
            AddTone(buffer, 0f, duration, fundamental * 1.005f, 0.16f, WaveKind.Sine, 0.002f, 3.0f);
            AddTone(buffer, 0f, duration, fundamental * 2.762f, 0.09f, WaveKind.Triangle, 0.002f, 6.5f);

            // 금속 타격 자체의 어택 트랜지언트.
            float strikeState = 0f;
            float strikeStateAlpha = LowPassAlpha(2400f);
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float band = Noise(rng);
                float low = LowPassFast(ref strikeState, band, strikeStateAlpha);
                float strike = (band - low) * Mathf.Exp(-t * 220f) * 0.55f;
                buffer[i] += strike;
            }

            // 반짝이는 검격 튕김 꼬리: 위로 올라가는 고음 화음.
            AddTone(buffer, 0.035f, 0.34f, 1567.98f, 0.16f, WaveKind.Sine, 0.004f, 6.2f);
            AddTone(buffer, 0.065f, 0.40f, 2093.00f, 0.13f, WaveKind.Sine, 0.004f, 5.6f);
            AddTone(buffer, 0.10f, 0.46f, 3135.96f, 0.10f, WaveKind.Sine, 0.004f, 5.0f);
            AddTone(buffer, 0.14f, 0.42f, 4186.01f, 0.06f, WaveKind.Sine, 0.004f, 6.4f);

            return MakeClip("SFX_KungFuParry", buffer, 0.9f);
        }

        // ------------------------------------------------------------------
        // Movement / wall-run / skill cues
        // ------------------------------------------------------------------

        private AudioClip BuildWallRunStep(float[] scratch, System.Random rng)
        {
            const float duration = 0.16f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float tapPhase = 0f;
            float gritState = 0f;
            float gritStateAlpha = LowPassAlpha(3200f);
            float clickState = 0f;
            float clickStateAlpha = LowPassAlpha(1800f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                // 발바닥이 벽돌을 긁고 지나가는 짧은 마찰.
                float grit = LowPassFast(ref gritState, Noise(rng), gritStateAlpha) * Mathf.Exp(-t * 34f) * 0.40f;

                // "톡" 하고 벽에 박히는 발소리.
                float tapFreq = Mathf.Lerp(420f, 190f, Mathf.Clamp01(t * 30f));
                tapPhase += tapFreq / SampleRate;
                float tap = Mathf.Sin(tapPhase * TwoPi) * Mathf.Exp(-t * 46f) * 0.80f;

                // 아주 짧은 고역 클릭으로 또각거리는 질감을 만든다.
                float band = Noise(rng);
                float low = LowPassFast(ref clickState, band, clickStateAlpha);
                float click = (band - low) * Mathf.Exp(-t * 150f) * 0.34f;

                buffer[i] = grit + tap + click;
            }

            return MakeClip("SFX_WallRunStep", buffer, 0.82f);
        }

        private AudioClip BuildWallJump(float[] scratch, System.Random rng)
        {
            const float duration = 0.5f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float thumpPhase = 0f;
            float whooshState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 벽을 박차고 튀어나가는 스프링 같은 저역.
                float thumpFreq = Mathf.Lerp(210f, 58f, Mathf.Clamp01(t * 12f));
                thumpPhase += thumpFreq / SampleRate;
                float thump = Mathf.Sin(thumpPhase * TwoPi) * Mathf.Exp(-t * 11f) * 0.95f;

                // 위로 솟구치는 공기 소용돌이.
                float sweep = Mathf.Lerp(700f, 4200f, Mathf.Clamp01(progress * 1.4f));
                float whoosh = LowPass(ref whooshState, Noise(rng), sweep) *
                               Mathf.Clamp01(t / 0.04f) *
                               Mathf.Exp(-t * 5.5f) * 0.42f;

                buffer[i] = thump + whoosh;
            }

            // 민첩하게 튀어오르는 고음 차임.
            AddTone(buffer, 0.10f, 0.20f, 1567.98f, 0.26f, WaveKind.Sine, 0.002f, 8f);
            AddTone(buffer, 0.15f, 0.26f, 2093.00f, 0.22f, WaveKind.Sine, 0.002f, 7f);
            AddTone(buffer, 0.20f, 0.30f, 3135.96f, 0.10f, WaveKind.Triangle, 0.002f, 9f);

            return MakeClip("SFX_WallJump", buffer, 0.9f);
        }

        private AudioClip BuildFootstep(float[] scratch, System.Random rng)
        {
            const float duration = 0.13f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float thudPhase = 0f;
            float softState = 0f;
            float softStateAlpha = LowPassAlpha(1200f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                // 바닥을 딛는 낮고 부드러운 쿵.
                float thudFreq = Mathf.Lerp(150f, 68f, Mathf.Clamp01(t * 34f));
                thudPhase += thudFreq / SampleRate;
                float thud = Mathf.Sin(thudPhase * TwoPi) * Mathf.Exp(-t * 52f) * 0.85f;

                // 살짝 깔리는 저역 노이즈로 무게를 준다.
                float soft = LowPassFast(ref softState, Noise(rng), softStateAlpha) * Mathf.Exp(-t * 70f) * 0.40f;

                buffer[i] = thud + soft;
            }

            return MakeClip("SFX_Footstep", buffer, 0.68f);
        }

        private AudioClip BuildSkillCast(float[] scratch, System.Random rng)
        {
            const float duration = 0.55f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float windState = 0f;
            float chiPhase = 0f;
            float subPhase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 아래에서 위로 쓸어 올라가는 바람.
                float sweep = Mathf.Lerp(420f, 5200f, Mathf.Clamp01(progress * 1.25f));
                float wind = LowPass(ref windState, Noise(rng), sweep) *
                             Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress)) * 0.50f;

                // 기(氣)를 끌어모으는 상승음.
                float chiFreq = Mathf.Lerp(220f, 880f, Mathf.Clamp01(progress * 1.1f));
                chiFreq *= 1f + 0.03f * Mathf.Sin(t * TwoPi * 7f);
                chiPhase += chiFreq / SampleRate;
                float chi = Mathf.Sin(chiPhase * TwoPi) *
                            Mathf.Clamp01(t / 0.05f) *
                            Mathf.Exp(-progress * 2.2f) * 0.34f;

                // 배 밑에서 받쳐 주는 저역 펀치.
                float subFreq = Mathf.Lerp(95f, 42f, progress);
                subPhase += subFreq / SampleRate;
                float sub = Mathf.Sin(subPhase * TwoPi) *
                            Mathf.Clamp01(t / 0.03f) *
                            Mathf.Exp(-t * 6.5f) * 0.55f;

                buffer[i] = wind + chi + sub;
            }

            AddTone(buffer, 0.22f, 0.30f, 1567.98f, 0.14f, WaveKind.Sine, 0.004f, 7f);
            AddTone(buffer, 0.28f, 0.26f, 2349.32f, 0.10f, WaveKind.Sine, 0.004f, 8f);

            return MakeClip("SFX_SkillCast", buffer, 0.9f);
        }

        private AudioClip BuildHeavyImpact(float[] scratch, System.Random rng)
        {
            const float duration = 0.85f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float subPhase = 0f;
            float bodyPhase = 0f;
            float crunchState = 0f;
            float crunchStateAlpha = LowPassAlpha(7000f);
            float rumbleState = 0f;
            float rumbleStateAlpha = LowPassAlpha(320f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                // 깊게 가라앉는 서브 베이스 슬램.
                float subFreq = Mathf.Lerp(78f, 26f, Mathf.Clamp01(t * 5.5f));
                subPhase += subFreq / SampleRate;
                float sub = Mathf.Sin(subPhase * TwoPi) * Mathf.Exp(-t * 4.2f) * 1.05f;

                float bodyFreq = Mathf.Lerp(140f, 46f, Mathf.Clamp01(t * 9f));
                bodyPhase += bodyFreq / SampleRate;
                float body = Mathf.Sin(bodyPhase * TwoPi) * Mathf.Exp(-t * 9f) * 0.65f;

                // 뼈가 부러지는 듯한 날카로운 크런치.
                float crunch = LowPassFast(ref crunchState, Noise(rng), crunchStateAlpha) * Mathf.Exp(-t * 46f) * 0.75f;

                // 잔향처럼 남는 낮은 럼블.
                float rumble = LowPassFast(ref rumbleState, Noise(rng), rumbleStateAlpha) * Mathf.Exp(-t * 5f) * 0.50f;

                buffer[i] = sub + body + crunch + rumble;
            }

            // 짧게 남는 금속성 링.
            float[] partials = { 1f, 1.72f, 2.41f, 3.83f };
            float[] gains = { 0.20f, 0.14f, 0.09f, 0.05f };
            float[] decays = { 5.5f, 6.8f, 8.2f, 11f };

            for (int i = 0; i < partials.Length; i++)
            {
                AddTone(buffer, 0.02f, 0.55f, 330f * partials[i], gains[i],
                    WaveKind.Sine, 0.001f, decays[i]);
            }

            return MakeClip("SFX_HeavyImpact", buffer, 0.95f);
        }

        private AudioClip BuildJump(float[] scratch, System.Random rng)
        {
            const float duration = 0.16f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;
            float airState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 가볍게 바닥을 박차는 탄력적인 상승 톤.
                float freq = Mathf.Lerp(180f, 430f, Mathf.Pow(progress, 0.65f));
                phase += freq / SampleRate;
                float body = Mathf.Sin(phase * TwoPi) *
                             Mathf.Clamp01(t / 0.008f) *
                             Mathf.Exp(-t * 22f) * 0.72f;

                float sweep = Mathf.Lerp(900f, 2600f, progress);
                float air = LowPass(ref airState, Noise(rng), sweep) *
                            Mathf.Exp(-t * 26f) * 0.28f;

                buffer[i] = body + air;
            }

            return MakeClip("SFX_Jump", buffer, 0.78f);
        }

        private AudioClip BuildDoubleJump(float[] scratch, System.Random rng)
        {
            const float duration = 0.28f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float kickPhase = 0f;
            float liftPhase = 0f;
            float airState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 공기를 밟고 차오르는 경쾌한 공중 탄성 킥.
                float kickFreq = Mathf.Lerp(260f, 110f, Mathf.Clamp01(t * 16f));
                kickPhase += kickFreq / SampleRate;
                float kick = Mathf.Sin(kickPhase * TwoPi) * Mathf.Exp(-t * 24f) * 0.62f;

                // 날렵하게 치솟는 상승 휘슬 톤.
                float liftFreq = Mathf.Lerp(360f, 920f, Mathf.Pow(Mathf.Clamp01(progress * 1.25f), 0.7f));
                liftPhase += liftFreq / SampleRate;
                float lift = Mathf.Sin(liftPhase * TwoPi) *
                             Mathf.Clamp01(t / 0.012f) *
                             Mathf.Exp(-t * 12f) * 0.45f;

                // 휙 감기는 공중 바람 소리.
                float sweep = Mathf.Lerp(1100f, 4600f, Mathf.Clamp01(progress * 1.3f));
                float air = LowPass(ref airState, Noise(rng), sweep) *
                            Mathf.Clamp01(t / 0.015f) *
                            Mathf.Exp(-t * 11f) * 0.40f;

                buffer[i] = kick + lift + air;
            }

            // 2단 점프만의 경쾌한 공중 반짝임 화음.
            AddTone(buffer, 0.03f, 0.14f, 1046.50f, 0.20f, WaveKind.Sine, 0.002f, 14f);
            AddTone(buffer, 0.065f, 0.17f, 1567.98f, 0.18f, WaveKind.Sine, 0.002f, 12f);

            return MakeClip("SFX_DoubleJump", buffer, 0.88f);
        }

        // ------------------------------------------------------------------
        // Procedural fallback builders — synthesised only when a whole family
        // of Resources clips failed to load. Goofy on purpose, as always.
        // ------------------------------------------------------------------

        private AudioClip BuildPunchHeavy(float[] scratch, System.Random rng)
        {
            const float duration = 0.30f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;
            float noiseState = 0f;
            float noiseStateAlpha = LowPassAlpha(1400f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float bodyEnv = Mathf.Exp(-t * 14f);
                float freq = Mathf.Lerp(120f, 38f, Mathf.Clamp01(t * 9f));
                phase += freq / SampleRate;

                float body = Mathf.Sin(phase * TwoPi) * bodyEnv;
                float noise = LowPassFast(ref noiseState, Noise(rng), noiseStateAlpha) *
                              Mathf.Exp(-t * 34f);
                float sub = Mathf.Sin(phase * TwoPi * 0.5f) * bodyEnv * 0.35f;

                buffer[i] = body * 0.95f + noise * 0.6f + sub;
            }

            return MakeClip("SFX_PunchHeavy", buffer, 0.95f);
        }

        private AudioClip BuildSwish(float[] scratch, System.Random rng)
        {
            const float duration = 0.22f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float state = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 허리케인 필터로 위→아래로 부는 한 번의 바람 스윕.
                float window = Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress));
                float cutoff = Mathf.Lerp(900f, 5200f, window);
                buffer[i] = LowPass(ref state, Noise(rng), cutoff) * window * 0.85f;
            }

            return MakeClip("SFX_Swish", buffer, 0.7f);
        }

        private AudioClip BuildKick(float[] scratch, System.Random rng)
        {
            const float duration = 0.24f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;
            float snapState = 0f;
            float snapStateAlpha = LowPassAlpha(6000f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(180f, 48f, Mathf.Clamp01(t * 16f));
                phase += freq / SampleRate;

                float body = Mathf.Sin(phase * TwoPi) * Mathf.Exp(-t * 18f);
                float snap = LowPassFast(ref snapState, Noise(rng), snapStateAlpha) *
                             Mathf.Exp(-t * 90f) * 0.5f;
                buffer[i] = body * 0.95f + snap;
            }

            return MakeClip("SFX_Kick", buffer, 0.92f);
        }

        private AudioClip BuildHeavyBoom(float[] scratch, System.Random rng)
        {
            const float duration = 0.7f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float phase = 0f;
            float rumbleState = 0f;
            float rumbleStateAlpha = LowPassAlpha(300f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(90f, 30f, Mathf.Clamp01(t * 4f));
                phase += freq / SampleRate;

                float boom = Mathf.Sin(phase * TwoPi) * Mathf.Exp(-t * 5.5f);
                float rumble = LowPassFast(ref rumbleState, Noise(rng), rumbleStateAlpha) *
                               Mathf.Exp(-t * 5.5f) * 0.6f;
                buffer[i] = boom + rumble;
            }

            return MakeClip("SFX_HeavyBoom", buffer, 0.95f);
        }

        private AudioClip BuildHeavyCrunch(float[] scratch, System.Random rng)
        {
            const float duration = 0.4f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float crunchState = 0f;
            float crunchStateAlpha = LowPassAlpha(4200f);
            float thudPhase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float crunch = LowPassFast(ref crunchState, Noise(rng), crunchStateAlpha) *
                               Mathf.Exp(-t * 18f) * 0.85f;

                float thudFreq = Mathf.Lerp(160f, 52f, Mathf.Clamp01(t * 10f));
                thudPhase += thudFreq / SampleRate;
                float thud = Mathf.Sin(thudPhase * TwoPi) * Mathf.Exp(-t * 14f) * 0.6f;

                buffer[i] = crunch + thud;
            }

            return MakeClip("SFX_HeavyCrunch", buffer, 0.9f);
        }

        private AudioClip BuildParryBell(float[] scratch, System.Random rng)
        {
            const float duration = 0.75f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            // 밝은 차임벨: 순수 배음 세 개가 길게 울린다.
            AddTone(buffer, 0f, duration, 1046.50f, 0.42f, WaveKind.Sine, 0.001f, 5.2f);
            AddTone(buffer, 0f, duration, 2093.00f, 0.20f, WaveKind.Sine, 0.001f, 6.8f);
            AddTone(buffer, 0f, duration, 2637.02f, 0.10f, WaveKind.Sine, 0.001f, 8.4f);

            float strikeState = 0f;
            float strikeStateAlpha = LowPassAlpha(6000f);
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                buffer[i] += LowPassFast(ref strikeState, Noise(rng), strikeStateAlpha) *
                             Mathf.Exp(-t * 160f) * 0.35f;
            }

            return MakeClip("SFX_ParryBell", buffer, 0.88f);
        }

        private AudioClip BuildParryMetal(float[] scratch, System.Random rng)
        {
            const float duration = 0.6f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            // 비화성 배음이 겹친 금속 링.
            float[] partials = { 1f, 1.62f, 2.47f, 3.71f, 5.13f };
            float[] gains = { 0.40f, 0.26f, 0.18f, 0.11f, 0.07f };
            float[] decays = { 6f, 7.5f, 9f, 12f, 16f };

            for (int i = 0; i < partials.Length; i++)
            {
                AddTone(buffer, 0f, duration, 740f * partials[i], gains[i],
                    WaveKind.Sine, 0.001f, decays[i]);
            }

            return MakeClip("SFX_ParryMetal", buffer, 0.85f);
        }

        private AudioClip BuildBarricade(float[] scratch, System.Random rng)
        {
            const float duration = 0.55f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            float crackState = 0f;
            float crackStateAlpha = LowPassAlpha(3200f);
            float debrisState = 0f;
            float debrisStateAlpha = LowPassAlpha(1600f);

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                // 나무가 갈라지는 날카로운 크랙.
                float crack = LowPassFast(ref crackState, Noise(rng), crackStateAlpha) *
                              Mathf.Exp(-t * 26f) * 0.8f;
                // 흩어지는 파편 마찰.
                float debris = LowPassFast(ref debrisState, Noise(rng), debrisStateAlpha) *
                               Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / duration)) * 0.35f;
                buffer[i] = crack + debris;
            }

            // 세 번의 나무 갈라짐 톤.
            for (int hit = 0; hit < 3; hit++)
            {
                AddTone(buffer, 0.02f + hit * 0.11f, 0.12f, 150f - hit * 28f, 0.5f,
                    WaveKind.Triangle, 0.002f, 22f);
            }

            return MakeClip("SFX_Barricade", buffer, 0.9f);
        }

        private AudioClip BuildZoneClear(float[] scratch, System.Random rng)
        {
            const float duration = 1.1f;
            SampleBuffer buffer = RentBuffer(scratch, duration);

            // 구역 해제 팡파레: E5 - G5 - B5 - E6 상승 아르페지오.
            AddTone(buffer, 0.00f, 0.14f, 659.25f, 0.34f, WaveKind.Square, 0.004f, 7f);
            AddTone(buffer, 0.12f, 0.14f, 783.99f, 0.34f, WaveKind.Square, 0.004f, 7f);
            AddTone(buffer, 0.24f, 0.14f, 987.77f, 0.36f, WaveKind.Square, 0.004f, 6f);
            AddTone(buffer, 0.36f, 0.60f, 1318.51f, 0.40f, WaveKind.Square, 0.004f, 4.5f);
            AddTone(buffer, 0.36f, 0.60f, 659.25f, 0.18f, WaveKind.Triangle, 0.01f, 3.5f);

            return MakeClip("SFX_ZoneClear", buffer, 0.88f);
        }

        private AudioClip BuildCatMeow(float[] scratch, System.Random rng)
        {
            const float duration = 0.5f;
            SampleBuffer buffer = RentBuffer(scratch, duration);
            AddMeow(buffer, 0f, 0.42f, 520f, 0.85f);
            return MakeClip("SFX_CatMeow", buffer, 0.85f);
        }

        // ------------------------------------------------------------------
        // Synthesis helpers
        // ------------------------------------------------------------------

        private enum WaveKind
        {
            Sine,
            Square,
            Triangle,
            Saw
        }

        /// <summary>
        /// Window over the shared scratch array. Slim struct so every synth loop can keep
        /// writing <c>buffer[i]</c> / reading <c>buffer.Length</c> while allocating nothing.
        /// </summary>
        private readonly struct SampleBuffer
        {
            private readonly float[] _data;

            public SampleBuffer(float[] data, int length)
            {
                _data = data;
                Length = length;
            }

            public int Length { get; }

            public float[] Data => _data;

            public float this[int index]
            {
                get => _data[index];
                set => _data[index] = value;
            }
        }

        private static int BufferLength(float seconds)
        {
            return Mathf.Max(16, Mathf.CeilToInt(seconds * SampleRate));
        }

        /// <summary>
        /// Clears and lends a window of the shared scratch buffer for one clip build.
        /// 요청 길이가 공용 스크래치(최장 폴백 2.25s 분량)보다 크면 조용히 잘라내지 않고
        /// 필요한 크기의 임시 버퍼를 새로 할당해 폴백 음원이 끝까지 합성되도록 한다.
        /// </summary>
        private static SampleBuffer RentBuffer(float[] scratch, float seconds)
        {
            int needed = BufferLength(seconds);
            if (scratch != null && scratch.Length >= needed)
            {
                System.Array.Clear(scratch, 0, needed);
                return new SampleBuffer(scratch, needed);
            }

            Debug.LogWarning($"[SoundManager] Synth scratch buffer too small: needed {needed} samples but scratch holds {(scratch != null ? scratch.Length : 0)}. Allocating a temporary buffer so the fallback clip is not truncated.");
            float[] grown = new float[needed];
            System.Array.Clear(grown, 0, needed);
            return new SampleBuffer(grown, needed);
        }

        private static float Noise(System.Random rng)
        {
            return (float)(rng.NextDouble() * 2.0 - 1.0);
        }

        private static float Square(float phase)
        {
            return Mathf.Sin(phase * TwoPi) >= 0f ? 0.7f : -0.7f;
        }

        private static float Triangle(float phase)
        {
            float p = phase - Mathf.Floor(phase);
            return 4f * Mathf.Abs(p - 0.5f) - 1f;
        }

        private static float Saw(float phase)
        {
            float p = phase - Mathf.Floor(phase);
            return 2f * p - 1f;
        }

        private static float SoftClip(float value)
        {
            return value / (1f + Mathf.Abs(value));
        }

        private void AddMeow(SampleBuffer buffer, float startTime, float duration, float baseFreq,
            float gain)
        {
            int start = Mathf.RoundToInt(startTime * SampleRate);
            int length = Mathf.RoundToInt(duration * SampleRate);
            float phase = 0f;

            for (int i = 0; i < length; i++)
            {
                int index = start + i;
                if (index >= buffer.Length) break;

                float t = i / (float)SampleRate;
                float progress = Mathf.Clamp01(t / duration);

                float contour = 1f + 0.5f * Mathf.Sin(Mathf.PI * Mathf.Pow(progress, 0.8f));
                float vibrato = 1f + 0.04f * Mathf.Sin(t * TwoPi * 6f);
                float freq = baseFreq * contour * vibrato * (1f - 0.1f * progress);
                phase += freq / SampleRate;

                float env = Mathf.Clamp01(t / 0.035f) *
                            Mathf.Clamp01((duration - t) / 0.08f);

                float rough = 0.12f * Mathf.Sin(t * TwoPi * 31f);
                float tone = Mathf.Sin(phase * TwoPi) +
                             0.45f * Mathf.Sin(phase * TwoPi * 2f + 0.4f) +
                             0.20f * Mathf.Sin(phase * TwoPi * 3f);

                buffer[index] += tone * env * gain * (1f + rough);
            }
        }

        private static void AddTone(
            SampleBuffer buffer,
            float startTime,
            float duration,
            float frequency,
            float gain,
            WaveKind kind,
            float attack = 0.005f,
            float decay = 6f,
            float vibratoHz = 0f,
            float vibratoDepth = 0f)
        {
            int start = Mathf.RoundToInt(startTime * SampleRate);
            int length = Mathf.RoundToInt(duration * SampleRate);
            float phase = 0f;

            for (int i = 0; i < length; i++)
            {
                int index = start + i;
                if (index < 0 || index >= buffer.Length) continue;

                float t = i / (float)SampleRate;
                float freq = frequency;
                if (vibratoDepth > 0f && vibratoHz > 0f)
                {
                    freq *= 1f + vibratoDepth * Mathf.Sin(t * TwoPi * vibratoHz);
                }

                phase += freq / SampleRate;

                float env = Mathf.Clamp01(t / Mathf.Max(0.0005f, attack));
                env *= Mathf.Exp(-t * decay);
                env *= Mathf.Clamp01((duration - t) / 0.015f);

                buffer[index] += Osc(phase, kind) * env * gain;
            }
        }

        private static float Osc(float phase, WaveKind kind)
        {
            switch (kind)
            {
                case WaveKind.Sine:
                    return Mathf.Sin(phase * TwoPi);
                case WaveKind.Square:
                    return Square(phase);
                case WaveKind.Triangle:
                    return Triangle(phase);
                case WaveKind.Saw:
                    return Saw(phase);
                default:
                    return 0f;
            }
        }

        /// <summary>One-pole low-pass filter, used to shape noise into body/rumble.</summary>
        private static float LowPass(ref float state, float input, float cutoffHz)
        {
            float alpha = LowPassAlpha(cutoffHz);
            state += alpha * (input - state);
            return state;
        }

        /// <summary>Precomputed one-pole coefficient for a fixed cutoff (no per-sample Exp).</summary>
        private static float LowPassAlpha(float cutoffHz)
        {
            float cutoff = Mathf.Clamp(cutoffHz, 20f, SampleRate * 0.45f);
            return 1f - Mathf.Exp(-TwoPi * cutoff / SampleRate);
        }

        /// <summary>Same filter with the coefficient hoisted out of the sample loop.</summary>
        private static float LowPassFast(ref float state, float input, float alpha)
        {
            state += alpha * (input - state);
            return state;
        }

        private static void Normalize(SampleBuffer samples, int count, float peak)
        {
            float max = 0f;
            for (int i = 0; i < count; i++)
            {
                float abs = Mathf.Abs(samples[i]);
                if (abs > max) max = abs;
            }

            if (max < 0.0001f) return;

            float scale = peak / max;
            for (int i = 0; i < count; i++)
            {
                samples[i] *= scale;
            }
        }

        private static AudioClip MakeClip(string name, SampleBuffer samples, float peak)
        {
            int count = samples.Length;
            Normalize(samples, count, peak);

            // Soft 4 ms edge fades eliminate clicks on start/stop.
            int fade = Mathf.Min(count / 4, Mathf.CeilToInt(0.004f * SampleRate));
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                samples[i] *= k;
                samples[count - 1 - i] *= k;
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            // 공용 스크래치의 앞부분만 ReadOnlySpan으로 넘겨 추가 배열 할당이 없다.
            clip.SetData(new System.ReadOnlySpan<float>(samples.Data, 0, count), 0);
            return clip;
        }
    }
}
