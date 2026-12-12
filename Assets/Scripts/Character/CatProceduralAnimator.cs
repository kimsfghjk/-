using System.Collections.Generic;
using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// Native anthropomorphic bipedal cat animator (3-head-tall Palico / Puss-in-Boots rig).
    /// Drives Hips, Torso, Head (with skinned Kitty_001 jaw & ears), Upper/Lower Arms,
    /// Thighs/Shins, and a 5-segment tail with smooth walking/sprinting, boxing combos,
    /// rapid flurry, laser hiss, belly slam, boss patterns, blinking, and full-body fur tinting.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class CatProceduralAnimator : MonoBehaviour
    {
        [Header("Bipedal Rig Parts")]
        public Transform bodyRoot;
        public Transform hips;
        public Transform torso;
        public Transform head;          // HeadPivot
        public Transform jaw;           // Kitty_001 jaw bone
        public Transform earLeft;       // Kitty_001 ear.L bone
        public Transform earRight;      // Kitty_001 ear.R bone
        public Transform leftArm;       // ArmL_Upper
        public Transform leftForearm;   // ArmL_Forearm
        public Transform rightArm;      // ArmR_Upper
        public Transform rightForearm;  // ArmR_Forearm
        public Transform leftLeg;       // LegL_Thigh
        public Transform leftShin;      // LegL_ShinFoot
        public Transform rightLeg;      // LegR_Thigh
        public Transform rightShin;     // LegR_ShinFoot
        public Transform tail;          // Tail_0
        public Transform[] tailSegments;
        public Transform mouthPoint;

        [Header("Special Visuals")]
        public GameObject pollockWeaponVisual;
        public GameObject whiteFlagVisual;
        public GameObject stunStarsVisual;
        public GameObject furyAuraVisual;

        [Header("Legacy / Optional Animator")]
        public Animator unityAnimator;
        public bool isSkinnedKittyRig = true;

        private const float EyeMpbEpsilon = 0.001f;

        [Header("Hit Reaction Feel (피격 연출)")]
        [Tooltip("피격 플래시 전체 지속시간(초). 타격 강도에 따라 0.85~1.25배로 스케일된다.")]
        [SerializeField] private float hitFlashDuration = 0.13f;
        [Tooltip("백열 코어 플래시 지속시간(초). 첫 ~3프레임은 순백 발광, 이후 적열 틴트로 전환된다.")]
        [SerializeField] private float hitWhiteCoreDuration = 0.045f;
        [Tooltip("백열 플래시 색상. HDR 값(>1)으로 강한 발광을 낸다.")]
        [SerializeField] private Color hitWhiteFlashColor = new Color(2.45f, 2.40f, 2.30f, 1f);
        [Tooltip("적열 플래시 색상. 백열 이후 잔열로 식는 구간의 틴트.")]
        [SerializeField] private Color hitRedFlashColor = new Color(1.80f, 0.62f, 0.56f, 1f);
        [Tooltip("백열 구간에서 강제로 올리는 최소 엠버(발광) 값.")]
        [SerializeField] private float hitWhiteFlashEmber = 0.72f;
        [Tooltip("히트스톱 중에도 흔들리는 피격 진동 지속시간(초).")]
        [SerializeField] private float hitVibrationDuration = 0.13f;
        [Tooltip("피격 진동 진폭(로컬 단위). HitStop 중에도 언스케일드로 떨린다.")]
        [SerializeField] private float hitVibrationAmplitude = 0.105f;
        [Tooltip("피격 진동 주파수(Hz). 언스케일드 시간 기준.")]
        [SerializeField] private float hitVibrationFrequency = 95f;
        [Tooltip("피격 임팩트 스퀘시(눌림 → 탄성 반동) 전체 지속시간(초).")]
        [SerializeField] private float hitSquashDuration = 0.22f;
        [Tooltip("피격 임팩트 스퀘시 강도. 타격 축으로 눌리고 수직 축으로 퍼진다.")]
        [SerializeField] private float hitSquashStrength = 0.22f;
        [Tooltip("피격 방향성 리코일(상체 꺾임) 지속시간(초).")]
        [SerializeField] private float hitRecoilDuration = 0.18f;
        [Tooltip("피격 리코일 최대 각도(도). 머리/상체가 타격 반대 방향으로 꺾인다.")]
        [SerializeField] private float hitRecoilAngle = 22f;

        private Vector3 _bodyBasePos;
        private Quaternion _bodyBaseRot;
        private Vector3 _bodyBaseScale = Vector3.one;
        private Vector3 _hipsBasePos;
        private Vector3 _torsoBaseScale = Vector3.one;
        private Quaternion _jawBaseRot = Quaternion.identity;
        private Quaternion _earLBaseRot = Quaternion.identity;
        private Quaternion _earRBaseRot = Quaternion.identity;
        private Transform _headMeshRoot;
        private bool _headMeshRootWarned;

        // Locomotion & living motion state
        private float _moveSpeed;
        private float _gaitPhase;
        private float _smoothWalk;
        private bool _isGrounded = true;
        private bool _wasGrounded = true;
        private float _landingSquash;
        private float _animTime;
        private float _seed;
        private float _tailPhase;
        private float _tailWavePhase;
        private float _breathPhase;
        private float _hurricaneYaw;

        private float _prevYaw;
        private float _bankRoll;

        // Expressions
        private float _earFlatWeight;
        private float _tailLashWeight;
        private float _blinkTimer;
        private float _blinkElapsed = 1f;
        private float _earTwitchTimer;
        private float _earTwitchElapsed = 1f;
        private int _earTwitchSide;

        // Smooth root overlay
        private Vector3 _curBodyOffset;
        private Vector3 _curBodyEuler;
        private Vector3 _curSquash = Vector3.one;

        // Per-part damped pose smoothing (adaptive: explosive snap on hits, weighty flow on locomotion)
        private Vector3 _curHipsOffset;
        private Vector3 _curTorsoEuler;
        private Vector3 _curHeadEuler;
        private Vector3 _curArmLEuler = new Vector3(-6f, 0f, -14f);
        private Vector3 _curArmREuler = new Vector3(-6f, 0f, 14f);
        private float _curForearmLPitch = -18f;
        private float _curForearmRPitch = -18f;
        private Vector3 _curLegLEuler = new Vector3(0f, 0f, -3f);
        private Vector3 _curLegREuler = new Vector3(0f, 0f, 3f);
        private float _curShinLPitch;
        private float _curShinRPitch;
        private float _curJawOpen;

        // Elastic squash & stretch impulses (damped cosine rings)
        private float _landingPhase;
        private float _launchStretch;
        private float _launchPhase;
        private float _impactSquash;
        private float _impactPhase;
        private float _lastImpactDrive;

        // Secondary motion drivers
        private float _yawRate;
        private float _bodySpinRate;
        private float _prevBodyYaw;
        private float _tailWhip;
        private float _tailDeadWeight;
        private float _tailWildWeight;
        private float _tailStreamWeight;
        private float _tailProudWeight;
        private float _earSweepWeight;

        private static readonly float[] TailCurlPitches = { 22f, 19f, 15f, 8f, -2f };
        private static readonly float[] TailStreamPitches = { 4f, -1f, -6f, -10f, -13f };

        // Action state machine
        private CatAnimationAction _currentOneShot = CatAnimationAction.Idle;
        private float _oneShotTimer;
        private float _oneShotDuration;
        private bool _hasOneShot;

        private CatAnimationAction _loopAction = CatAnimationAction.Idle;
        private bool _hasLoopAction;
        private CatAnimationAction _lastAction = CatAnimationAction.Idle;

        // Fur renderers (head SMR + all sculpted bipedal body parts sharing StrayGodHand/CatFur)
        private readonly List<Renderer> _furRenderers = new List<Renderer>();
        private MaterialPropertyBlock _furBlock;
        private Renderer _headFurRenderer;

        private bool _isFuryMode;
        private bool _isFlashingHit;
        private float _hitFlashTimer;
        private float _hitFlashTotal;
        private int _hitFlashStage; // 0 = 꺼짐, 1 = 백열 코어, 2 = 적열
        private float _hitVibTimer;
        private float _hitVibDuration;
        private float _hitVibAmp;
        private float _hitVibPhase;
        private float _hitVibElapsed;
        private Vector3 _hitVibLocalDir = new Vector3(0f, 0f, -1f);
        private float _hitImpactSquash;
        private float _hitImpactPhase;
        private float _hitRecoilTimer;
        private float _hitRecoilDuration;
        private float _hitRecoilStrength;
        private Vector3 _hitRecoilLocalDir = new Vector3(0f, 0f, -1f);
        private float _bigRoarWeight;

        // Last values pushed into the fur MPB, so per-frame eye writes only happen on change
        private float _lastEyeOpen = -1f;
        private float _lastPupilValue = -1f;

        private void Awake()
        {
            if (unityAnimator == null) unityAnimator = GetComponentInChildren<Animator>();
            if (unityAnimator != null)
            {
                // Disable quadruped walk/run clip playback; we drive jaw & ears directly cleanly
                unityAnimator.applyRootMotion = false;
                unityAnimator.enabled = false;
            }

            _seed = Random.value * 100f;
            _gaitPhase = Random.value * Mathf.PI * 2f;
            _blinkTimer = Random.Range(2.0f, 4.8f);
            _earTwitchTimer = Random.Range(2.2f, 5.5f);
            _prevYaw = transform.eulerAngles.y;
            _tailPhase = _seed;
            _tailWavePhase = _seed;
            _breathPhase = _seed;

            CacheBasePose();
            CacheRenderers();

            if (pollockWeaponVisual != null) pollockWeaponVisual.SetActive(false);
            if (whiteFlagVisual != null) whiteFlagVisual.SetActive(false);
            if (stunStarsVisual != null) stunStarsVisual.SetActive(false);
            if (furyAuraVisual != null) furyAuraVisual.SetActive(false);
        }

        public void CacheBasePose()
        {
            if (bodyRoot != null)
            {
                _bodyBasePos = bodyRoot.localPosition;
                _bodyBaseRot = bodyRoot.localRotation;
                _bodyBaseScale = bodyRoot.localScale;
            }
            if (hips != null) _hipsBasePos = hips.localPosition;
            if (torso != null) _torsoBaseScale = torso.localScale;
            if (jaw != null) _jawBaseRot = jaw.localRotation;
            if (earLeft != null) _earLBaseRot = earLeft.localRotation;
            if (earRight != null) _earRBaseRot = earRight.localRotation;
            if (head != null)
            {
                _headMeshRoot = head.Find(NyangrakRigNames.HeadMeshRoot);
                if (isSkinnedKittyRig && _headMeshRoot == null && !_headMeshRootWarned)
                {
                    // 스키닝 리그인데 헤드 메시 루트가 없으면 얼굴 본 기준 프레임이 head 피벗으로 폴백되어
                    // 표정/털이 어긋난다. 누락을 즉시 알 수 있도록 1회만 경고를 남긴다.
                    _headMeshRootWarned = true;
                    Debug.LogWarning(
                        $"[{nameof(CatProceduralAnimator)}] isSkinnedKittyRig=true인데 '{NyangrakRigNames.HeadMeshRoot}'를 '{head.name}' 하위에서 찾지 못했습니다. 얼굴 본 기준 프레임이 head 피벗으로 폴백됩니다.",
                        this);
                }
            }
        }

        private void CacheRenderers()
        {
            _furRenderers.Clear();
            _headFurRenderer = null;
            _lastEyeOpen = -1f;
            _lastPupilValue = -1f;
            _furBlock = new MaterialPropertyBlock();

            foreach (var rend in GetComponentsInChildren<Renderer>(true))
            {
                if (rend is LineRenderer || rend is ParticleSystemRenderer || rend is TrailRenderer)
                    continue;
                if (whiteFlagVisual != null && rend.transform.IsChildOf(whiteFlagVisual.transform)) continue;
                if (stunStarsVisual != null && rend.transform.IsChildOf(stunStarsVisual.transform)) continue;
                if (furyAuraVisual != null && rend.transform.IsChildOf(furyAuraVisual.transform)) continue;

                if (rend.sharedMaterial != null && rend.sharedMaterial.shader != null
                    && rend.sharedMaterial.shader.name == NyangrakShaders.CatFurShaderName)
                {
                    _furRenderers.Add(rend);
                    if (_headFurRenderer == null && rend is SkinnedMeshRenderer)
                        _headFurRenderer = rend;
                }
            }
        }

        public void SetMoveSpeed(float normalizedSpeed)
        {
            _moveSpeed = Mathf.Clamp01(normalizedSpeed);
        }

        public void SetGrounded(bool grounded)
        {
            if (grounded && !_wasGrounded)
            {
                _landingSquash = 1f;
                _landingPhase = 0f;

                // Early landing (e.g. wall-jump clipped by geometry) must not leave the cat
                // stuck holding an airborne one-shot pose until its timer runs out.
                if (_hasOneShot && (_currentOneShot == CatAnimationAction.Jump
                    || _currentOneShot == CatAnimationAction.WallJump
                    || _currentOneShot == CatAnimationAction.DoubleJump))
                    _hasOneShot = false;
            }
            else if (!grounded && _wasGrounded)
            {
                // Leaving the ground: explosive upward stretch impulse
                _launchStretch = 1f;
                _launchPhase = 0f;
            }
            _wasGrounded = grounded;
            _isGrounded = grounded;
        }

        public void PlayAction(CatAnimationAction action, float duration = 0.35f)
        {
            _currentOneShot = action;
            _oneShotDuration = Mathf.Max(0.10f, duration);
            _oneShotTimer = _oneShotDuration;
            _hasOneShot = true;

            if (action == CatAnimationAction.DoubleJump || action == CatAnimationAction.WallJump)
            {
                _launchStretch = 1f;
                _launchPhase = 0f;
            }
        }

        public void SetLoopAction(CatAnimationAction action)
        {
            _loopAction = action;
            _hasLoopAction = true;

            if (stunStarsVisual != null)
                stunStarsVisual.SetActive(action == CatAnimationAction.Stunned);
            if (whiteFlagVisual != null)
                whiteFlagVisual.SetActive(action == CatAnimationAction.Surrender);
        }

        /// <summary>
        /// Clears the looping action. Unless <paramref name="force"/> is true, a Death or Surrender loop is
        /// sticky: generic cleanup paths (stun expiry, ability end) must never resurrect a defeated cat.
        /// </summary>
        public void ClearLoopAction(bool force = false)
        {
            if (!force && _hasLoopAction
                && (_loopAction == CatAnimationAction.Dead || _loopAction == CatAnimationAction.Surrender))
                return;

            _hasLoopAction = false;
            _loopAction = CatAnimationAction.Idle;
            if (stunStarsVisual != null) stunStarsVisual.SetActive(false);
            if (whiteFlagVisual != null) whiteFlagVisual.SetActive(false);
        }

        public void SetPollockEquipped(bool equipped)
        {
            if (pollockWeaponVisual != null)
                pollockWeaponVisual.SetActive(equipped);
        }

        public void SetFuryMode(bool active)
        {
            _isFuryMode = active;
            if (furyAuraVisual != null)
                furyAuraVisual.SetActive(active);
            ApplySurfaceTint();
        }

        /// <summary>
        /// 기존 호환 경로. 플레이어(PlayerController)처럼 플래시만 필요한 호출자를 위해 유지되며,
        /// 내부적으로 가벼운 임팩트(0.65)로 TriggerHitImpact를 호출해 2단계 플래시 + 가벼운 진동 손맛을 함께 얻는다.
        /// </summary>
        public void FlashHit()
        {
            TriggerHitImpact(-transform.forward, 0.65f);
        }

        /// <summary>
        /// 적/보스/플레이어 공용 피격 임팩트. 2단계 플래시(백열 코어 → 적열), HitStop 중에도 떨리는
        /// 언스케일드 진동, 타격 축 탄성 스퀘시, Hit 포즈와 무관한 방향성 리코일을 시작한다.
        /// 모든 타이머는 unscaled 시간으로 진행되므로 timeScale ≈ 0.025 히트스톱 중에도 그대로 읽힌다.
        /// </summary>
        public void TriggerHitImpact(Vector3 worldImpactDir, float intensity = 1f)
        {
            if (!gameObject.activeInHierarchy) return;

            float power = Mathf.Clamp(intensity, 0.35f, 2.0f);

            // 타격 방향을 로컬 수평 방향으로 변환한다. 거의 0이면 정면에서 맞은 것(뒤로 밀림)으로 간주한다.
            Vector3 localDir = transform.InverseTransformDirection(worldImpactDir);
            localDir.y = 0f;
            localDir = localDir.sqrMagnitude > 0.0001f ? localDir.normalized : new Vector3(0f, 0f, -1f);

            // 1) 2단계 플래시: 백열 코어(hitWhiteCoreDuration) → 적열. 강할수록 플래시가 살짝 길게 유지된다.
            _isFlashingHit = true;
            _hitFlashTimer = hitFlashDuration * Mathf.Lerp(0.85f, 1.25f, Mathf.Clamp01((power - 0.4f) / 1.2f));
            _hitFlashTotal = _hitFlashTimer;
            _hitFlashStage = 1;
            ApplySurfaceTint();

            // 2) 언스케일드 HitStop 진동: 히트스톱 동안에도 타격 방향축 + 수직축으로 부르르 떤다.
            _hitVibTimer = hitVibrationDuration * Mathf.Clamp(power, 0.7f, 1.45f);
            _hitVibDuration = _hitVibTimer;
            _hitVibAmp = hitVibrationAmplitude * Mathf.Clamp(power, 0.55f, 1.55f);
            _hitVibPhase = Random.value * Mathf.PI * 2f;
            _hitVibElapsed = 0f;
            _hitVibLocalDir = localDir;

            // 3) 탄성 임팩트 스퀘시: 1프레임째부터 타격 축으로 눌렸다가 감쇠 코사인으로 튕겨 돌아온다.
            _hitImpactSquash = Mathf.Clamp(power, 0.55f, 1.5f);
            _hitImpactPhase = 0f;

            // 4) 방향성 리코일: Hit 포즈가 아니어도(경미한 펀치, 보스 슈퍼아머) 상체/머리가 타격 반대편으로 꺾인다.
            _hitRecoilTimer = hitRecoilDuration * Mathf.Clamp(power, 0.75f, 1.3f);
            _hitRecoilDuration = _hitRecoilTimer;
            _hitRecoilStrength = Mathf.Clamp(power, 0.55f, 1.45f);
            _hitRecoilLocalDir = localDir;
        }

        /// <summary>
        /// 피격 연출 타이머들을 unscaled 시간으로 진행한다. HitStop 중에도 플래시가 식고 진동이 잦아들며,
        /// 일시정지 중에는 그대로 얼어 붙는다. 플래시 단계 전환(백열 → 적열 → 소등)에만 틴트를 다시 쓴다.
        /// </summary>
        private void TickHitFeelUnscaled()
        {
            if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused) return;

            float udt = Time.unscaledDeltaTime;

            // 2단계 플래시 타이머
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer -= udt;
                if (_hitFlashTimer <= 0f)
                {
                    _hitFlashTimer = 0f;
                    _isFlashingHit = false;
                    _hitFlashStage = 0;
                    ApplySurfaceTint();
                }
                else
                {
                    int stage = (_hitFlashTotal - _hitFlashTimer) < hitWhiteCoreDuration ? 1 : 2;
                    if (stage != _hitFlashStage)
                    {
                        _hitFlashStage = stage;
                        ApplySurfaceTint();
                    }
                }
            }

            // 언스케일드 진동 타이머
            if (_hitVibTimer > 0f)
            {
                _hitVibTimer -= udt;
                _hitVibElapsed += udt;
                if (_hitVibTimer <= 0f)
                {
                    _hitVibTimer = 0f;
                    _hitVibAmp = 0f;
                }
            }

            // 임팩트 스퀘시 진행(언스케일드)
            if (_hitImpactSquash > 0.001f)
            {
                _hitImpactPhase += udt;
                if (_hitImpactPhase >= hitSquashDuration)
                {
                    _hitImpactSquash = 0f;
                    _hitImpactPhase = 0f;
                }
            }

            // 리코일 타이머
            if (_hitRecoilTimer > 0f)
            {
                _hitRecoilTimer -= udt;
                if (_hitRecoilTimer <= 0f) _hitRecoilTimer = 0f;
            }
        }

        private void OnDisable()
        {
            _isFlashingHit = false;
            _hitFlashTimer = 0f;
            _hitFlashStage = 0;
            _hitVibTimer = 0f;
            _hitVibAmp = 0f;
            _hitImpactSquash = 0f;
            _hitImpactPhase = 0f;
            _hitRecoilTimer = 0f;
            ApplySurfaceTint();
        }

        private void ApplySurfaceTint()
        {
            if (_furBlock == null) return;

            Color tint = Color.white;
            float ember = 0f;
            float scorch = 0f;

            if (_isFuryMode)
            {
                tint = new Color(1.28f, 0.58f, 0.44f, 1f);
                ember = 0.90f;
                // CatFur clips shells when _Char >= 0.20: stay below so Fury keeps its fur silhouette.
                scorch = NyangrakShaders.FuryScorchSafeMax;
            }

            if (_isFlashingHit)
            {
                // 플래시는 Fury 틴트를 대체하지 않고 위에 섞는다. Phase 2에서도 털 셸과 엠버가 튀지 않는다.
                if (_hitFlashStage == 1)
                {
                    // 백열 코어: 순백 발광으로 덮고 엠버를 최소치까지 끌어올린다.
                    tint = _isFuryMode ? Color.Lerp(tint, hitWhiteFlashColor, 0.85f) : hitWhiteFlashColor;
                    ember = Mathf.Max(ember, hitWhiteFlashEmber);
                }
                else
                {
                    // 적열: 붉은 잔열. Fury 틴트 위로 자연스럽게 블렌딩되어 식는다.
                    tint = _isFuryMode ? Color.Lerp(tint, hitRedFlashColor, 0.75f) : hitRedFlashColor;
                }
            }

            for (int i = 0; i < _furRenderers.Count; i++)
            {
                Renderer r = _furRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_furBlock);
                _furBlock.SetColor(NyangrakShaders.PropBaseColor, tint);
                _furBlock.SetFloat(NyangrakShaders.PropEmber, ember);
                _furBlock.SetFloat(NyangrakShaders.PropChar, scorch);
                r.SetPropertyBlock(_furBlock);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _animTime += dt;

            TickHitFeelUnscaled();

            // Elastic impulse decay (phases drive damped cosine rings in LateUpdate)
            if (_landingSquash > 0f)
            {
                _landingSquash = Mathf.MoveTowards(_landingSquash, 0f, dt * 3.6f);
                _landingPhase += dt;
            }

            if (_launchStretch > 0f)
            {
                _launchStretch = Mathf.MoveTowards(_launchStretch, 0f, dt * 4.5f);
                _launchPhase += dt;
            }

            if (_impactSquash > 0f)
            {
                _impactSquash = Mathf.MoveTowards(_impactSquash, 0f, dt * 6.5f);
                _impactPhase += dt;
            }

            float curYaw = transform.eulerAngles.y;
            _yawRate = dt > 0.0001f ? Mathf.Clamp(Mathf.DeltaAngle(_prevYaw, curYaw) / dt, -720f, 720f) : 0f;
            _prevYaw = curYaw;
            float targetBank = Mathf.Clamp(-_yawRate * 0.045f * _moveSpeed, -14f, 14f);
            _bankRoll = Mathf.Lerp(_bankRoll, targetBank, 1f - Mathf.Exp(-10f * dt));

            if (_hasOneShot)
            {
                _oneShotTimer -= dt;
                if (_oneShotTimer <= 0f) _hasOneShot = false;
            }

            CatAnimationAction active = GetActiveAction(out _);
            bool wallRunning = active == CatAnimationAction.WallRunLeft || active == CatAnimationAction.WallRunRight;

            float targetWalk = (active == CatAnimationAction.Run || active == CatAnimationAction.BossCharge)
                ? (active == CatAnimationAction.BossCharge ? 1.25f : Mathf.Clamp01(_moveSpeed))
                : 0f;
            if (wallRunning) targetWalk = 1.25f;
            _smoothWalk = Mathf.Lerp(_smoothWalk, targetWalk, 1f - Mathf.Exp(-12f * dt));

            if (_smoothWalk > 0.02f)
            {
                float freq;
                if (active == CatAnimationAction.BossCharge) freq = _isFuryMode ? 14.0f : 11.5f;
                else if (wallRunning) freq = 18.0f; // frantic ninja wall-scramble cadence
                else freq = Mathf.Lerp(6.5f, 12.5f, _moveSpeed) * (_isFuryMode ? 1.22f : 1f);
                _gaitPhase += dt * freq;
            }

            UpdateCatEyes(active, dt);
        }

        private void UpdateCatEyes(CatAnimationAction active, float dt)
        {
            if (_furRenderers.Count == 0 || _furBlock == null) return;

            float targetOpen = 1f;
            float targetPupil = 0.34f;
            bool blinkSuppressed = true;

            if (active == CatAnimationAction.Dead || active == CatAnimationAction.Surrender)
            {
                targetOpen = 0f;
            }
            else if (active == CatAnimationAction.Hit || active == CatAnimationAction.Stunned)
            {
                targetOpen = 0.32f;
                targetPupil = 0.82f;
            }
            else if (active == CatAnimationAction.Laser || active == CatAnimationAction.Flurry
                     || active == CatAnimationAction.BossWindup || active == CatAnimationAction.BossCharge || _isFuryMode)
            {
                targetOpen = 0.82f;
                targetPupil = 0.16f;
            }
            else if (active == CatAnimationAction.KungFuHurricaneKick
                     || active == CatAnimationAction.KungFuAirDiveKick
                     || active == CatAnimationAction.KungFuPalm
                     || active == CatAnimationAction.BellySlam
                     || active == CatAnimationAction.Dodge)
            {
                // Focused / fierce killer intent
                targetOpen = 0.82f;
                targetPupil = 0.16f;
            }
            else if (active == CatAnimationAction.KungFuSpinKick
                     || active == CatAnimationAction.KungFuCraneKick
                     || active == CatAnimationAction.KungFuSweepKick
                     || active == CatAnimationAction.KungFuParryStance)
            {
                // Sharp combat gaze tracking the opponent
                targetOpen = 0.88f;
                targetPupil = 0.22f;
            }
            else if (active == CatAnimationAction.WallRunLeft
                     || active == CatAnimationAction.WallRunRight
                     || active == CatAnimationAction.WallJump
                     || active == CatAnimationAction.DoubleJump)
            {
                // Sharp focused parkour gaze — pupils pinned on the line ahead
                targetOpen = 0.88f;
                targetPupil = 0.20f;
            }
            else if (active == CatAnimationAction.Punch1 || active == CatAnimationAction.Punch2 || active == CatAnimationAction.Punch3)
            {
                targetOpen = 0.88f;
                targetPupil = 0.24f;
            }
            else
            {
                _blinkTimer -= dt;
                if (_blinkTimer <= 0f)
                {
                    _blinkTimer = Random.Range(2.4f, 5.8f);
                    _blinkElapsed = 0f;
                }
                _blinkElapsed += dt;
                float blink = _blinkElapsed < 0.15f ? Mathf.Sin(_blinkElapsed / 0.15f * Mathf.PI) : 0f;
                targetOpen *= (1f - blink);
                blinkSuppressed = false;
            }

            // Non-idle actions suppress blinking for their whole duration; parking the timer past
            // the blink window keeps returning to Idle from resuming a half-finished blink.
            if (blinkSuppressed)
                _blinkElapsed = 1f;

            // Dirty-checked MPB writes: the eye values only change a few times per second.
            if (Mathf.Abs(targetOpen - _lastEyeOpen) < EyeMpbEpsilon
                && Mathf.Abs(targetPupil - _lastPupilValue) < EyeMpbEpsilon)
                return;

            _lastEyeOpen = targetOpen;
            _lastPupilValue = targetPupil;

            Renderer headRend = _headFurRenderer;
            if (headRend == null) return;
            headRend.GetPropertyBlock(_furBlock);
            _furBlock.SetFloat(NyangrakShaders.PropEyeOpen, targetOpen);
            _furBlock.SetFloat(NyangrakShaders.PropPupil, targetPupil);
            headRend.SetPropertyBlock(_furBlock);
        }

        private CatAnimationAction GetActiveAction(out float progress)
        {
            progress = 0f;
            if (_hasLoopAction && (_loopAction == CatAnimationAction.Dead || _loopAction == CatAnimationAction.Surrender))
                return _loopAction;

            if (_hasOneShot)
            {
                progress = Mathf.Clamp01(1f - (_oneShotTimer / Mathf.Max(0.01f, _oneShotDuration)));
                return _currentOneShot;
            }

            if (_hasLoopAction)
                return _loopAction;

            if (!_isGrounded)
                return CatAnimationAction.Jump;

            if (_moveSpeed > 0.08f)
                return CatAnimationAction.Run;

            return CatAnimationAction.Idle;
        }

        /// <summary>
        /// Anticipation → explosive snap → elastic follow-through.
        /// Deep coil (-0.65), whip-crack overshoot (1.12) and a springy damped-cosine settle.
        /// </summary>
        private static float SnapStrikeEnvelope(float t, float windEnd = 0.22f, float peakAt = 0.46f)
        {
            // 1) Coil back: deep anticipation recoil that pulls taut right before release
            if (t < windEnd)
            {
                float u = t / Mathf.Max(0.01f, windEnd);
                return -0.65f * Mathf.Sin(u * Mathf.PI);
            }

            // 2) Explosive snap: cubic ease-out = fastest on frame one (whip crack) with overshoot
            if (t < peakAt)
            {
                float u = (t - windEnd) / Mathf.Max(0.01f, peakAt - windEnd);
                // Clamp before Pow: at u == 1 float32 can round 1-u to a tiny negative, and Pow(negative, frac) = NaN.
                float e = 1f - Mathf.Pow(Mathf.Max(0f, 1f - u), 3.4f);
                return Mathf.Lerp(0f, 1.12f, e);
            }

            // 3) Elastic follow-through: damped cosine ring settles springily back to rest
            float r = (t - peakAt) / Mathf.Max(0.01f, 1f - peakAt);
            if (r >= 1f) return 0f;
            float decay = 1f - r;
            return Mathf.Cos(r * Mathf.PI * 1.7f) * 1.12f * decay * decay;
        }

        private static bool IsStrikeAction(CatAnimationAction action)
        {
            return action == CatAnimationAction.Punch1
                   || action == CatAnimationAction.Punch2
                   || action == CatAnimationAction.Punch3
                   || action == CatAnimationAction.KungFuSpinKick
                   || action == CatAnimationAction.KungFuPalm
                   || action == CatAnimationAction.KungFuCraneKick
                   || action == CatAnimationAction.KungFuSweepKick;
        }

        /// <summary>
        /// 스트라이크 계열 액션의 (전조 종료, 타격 피크) 타이밍을 반환한다.
        /// 포즈 스위치와 StrikeImpactDrive가 이 헬퍼 하나만 참조하므로
        /// 포즈 최고점과 임팩트 스퀘시 트리거가 어긋날 수 없다.
        /// </summary>
        private static bool TryGetStrikeTimings(CatAnimationAction action, out float windupEnd, out float strikeEnd)
        {
            switch (action)
            {
                case CatAnimationAction.Punch1: windupEnd = 0.22f; strikeEnd = 0.44f; return true;
                case CatAnimationAction.Punch2: windupEnd = 0.20f; strikeEnd = 0.43f; return true;
                case CatAnimationAction.Punch3: windupEnd = 0.28f; strikeEnd = 0.56f; return true;
                case CatAnimationAction.KungFuSpinKick: windupEnd = 0.20f; strikeEnd = 0.48f; return true;
                case CatAnimationAction.KungFuPalm: windupEnd = 0.28f; strikeEnd = 0.52f; return true;
                case CatAnimationAction.KungFuCraneKick: windupEnd = 0.24f; strikeEnd = 0.50f; return true;
                default:
                    windupEnd = 0f;
                    strikeEnd = 0f;
                    return false;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            float time = _animTime + _seed;

            if (stunStarsVisual != null && stunStarsVisual.activeSelf)
                stunStarsVisual.transform.Rotate(Vector3.up, 260f * dt, Space.Self);

            if (whiteFlagVisual != null && whiteFlagVisual.activeSelf)
                whiteFlagVisual.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(_animTime * 7.5f) * 18f);

            CatAnimationAction action = GetActiveAction(out float t);

            // Hurricane entry: seed the accumulated spin from the body's current yaw so taking the
            // ability never teleports the cat to a fresh 0-degree heading.
            if (action == CatAnimationAction.KungFuHurricaneKick && _lastAction != CatAnimationAction.KungFuHurricaneKick)
            {
                _hurricaneYaw = _curBodyEuler.y;
            }
            else if (_lastAction == CatAnimationAction.KungFuHurricaneKick && action != CatAnimationAction.KungFuHurricaneKick)
            {
                // Fold the accumulated spin back into [-180, 180] on exit: same orientation, so no jump,
                // but the yaw cannot grow without bound across repeated casts. The previous-yaw tracker is
                // folded too, otherwise the wrap would read as a one-frame spin spike in the tail drag.
                _curBodyEuler.y = Mathf.Repeat(_curBodyEuler.y + 180f, 360f) - 180f;
                _prevBodyYaw = Mathf.Repeat(_prevBodyYaw + 180f, 360f) - 180f;
                _hurricaneYaw = _curBodyEuler.y;
            }
            _lastAction = action;

            // ==================== CLEAN BIPEDAL POSE TARGETS ====================
            Vector3 bodyOffset = Vector3.zero;
            Vector3 bodyEuler = Vector3.zero;
            Vector3 targetSquash = Vector3.one;

            Vector3 hipsOffset = Vector3.zero;
            Vector3 torsoEuler = Vector3.zero;
            Vector3 headEuler = Vector3.zero;

            // Natural relaxed upright arms at sides (-Roll = left outward, +Roll = right outward, -Pitch = forward)
            Vector3 armLEuler = new Vector3(-6f, 0f, -14f);
            float forearmLPitch = -18f;
            Vector3 armREuler = new Vector3(-6f, 0f, 14f);
            float forearmRPitch = -18f;

            // Straight comfortable upright stance legs (-Roll = left outward, +Roll = right outward)
            Vector3 legLEuler = new Vector3(0f, 0f, -3f);
            float shinLPitch = 0f;
            Vector3 legREuler = new Vector3(0f, 0f, 3f);
            float shinRPitch = 0f;

            float jawOpen = 0f;
            bool aggressive = _isFuryMode;
            bool smoothRoot = true;
            // Set by flips whose pitch sweeps through Euler gimbal lock (x = 90°/270°): the body rotation
            // is then composed around world X instead of through Quaternion.Euler.
            bool flipComposed = false;

            switch (action)
            {
                case CatAnimationAction.Idle:
                {
                    // Lively martial-arts ready bounce: rhythmic knee-spring, cat-boxer guard, S-wave tail.
                    float sway = Mathf.Sin(time * 2.0f);
                    float breath = Mathf.Sin(time * 3.2f);
                    float spring = Mathf.Sin(time * 2.0f + 1.1f);
                    float glance = Mathf.Sin(time * 0.63f) * 16f;
                    float glanceSnap = Mathf.Sin(time * 0.63f);
                    float quickPeek = Mathf.Sin(time * 0.63f + 0.4f) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(time * 0.22f)), 3f) * 13f;

                    float crouch = (0.5f + 0.5f * spring) * 0.028f;
                    hipsOffset.y = breath * 0.012f - crouch;
                    torsoEuler = new Vector3(breath * 2.2f + crouch * 40f, sway * 3.5f, sway * 2.2f);

                    // Curious glancing head with an anticipatory lean into the look
                    headEuler = new Vector3(-breath * 1.8f - 2f, glance + quickPeek, -sway * 2.0f - glanceSnap * 2.5f);

                    // Cute cat-boxer ready guard: paws up, elbows in, forearms cocked
                    armLEuler = new Vector3(-52f + breath * 4.5f, 12f, -26f - breath * 2.5f);
                    forearmLPitch = -88f - breath * 4f;
                    armREuler = new Vector3(-52f + breath * 4.5f, -12f, 26f + breath * 2.5f);
                    forearmRPitch = -88f - breath * 4f;

                    // Soft knee spring in a light ready stance
                    legLEuler = new Vector3(-8f - crouch * 120f, 0f, -7f);
                    shinLPitch = 13f + crouch * 150f;
                    legREuler = new Vector3(-8f - crouch * 120f, 0f, 7f);
                    shinRPitch = 13f + crouch * 150f;

                    targetSquash = new Vector3(1f + crouch * 0.5f, 1f - crouch * 0.9f, 1f + crouch * 0.5f);
                    break;
                }

                case CatAnimationAction.Run:
                {
                    float stride = Mathf.Clamp01(_moveSpeed);
                    float s = Mathf.Sin(_gaitPhase);
                    float c = Mathf.Cos(_gaitPhase);
                    float liftL = Mathf.Max(0f, c);
                    float liftR = Mathf.Max(0f, -c);

                    // Energetic 20° sprint lean, 18° turning bank, bouncy high-knee stride!
                    hipsOffset.y = Mathf.Abs(c) * 0.095f * stride;
                    bodyEuler.z = Mathf.Clamp(_bankRoll * 1.3f, -18f, 18f) + s * 4f * stride;
                    torsoEuler = new Vector3(20f * stride, -s * 20f * stride, -s * 5f * stride);
                    headEuler = new Vector3(-15f * stride, s * 14f * stride, s * 2f * stride);

                    // High-knee leg drive: ±54° thigh, 78° shin fold
                    legLEuler = new Vector3(-s * 54f * stride, 0f, -4f);
                    shinLPitch = liftL * 78f * stride + Mathf.Max(0f, s) * 16f * stride;

                    legREuler = new Vector3(s * 54f * stride, 0f, 4f);
                    shinRPitch = liftR * 78f * stride + Mathf.Max(0f, -s) * 16f * stride;

                    // Vigorous counter-pumping bent arms (±62°)
                    armLEuler = new Vector3(s * 62f * stride - 8f * stride, -s * 8f * stride, -22f);
                    forearmLPitch = -62f * stride - Mathf.Max(0f, -s) * 34f * stride;

                    armREuler = new Vector3(-s * 62f * stride - 8f * stride, -s * 8f * stride, 22f);
                    forearmRPitch = -62f * stride - Mathf.Max(0f, s) * 34f * stride;

                    // Sprint stretch on push-off, squash on each foot plant
                    float plant = 1f - Mathf.Abs(c);
                    targetSquash = new Vector3(1f + plant * 0.055f * stride, 1f - plant * 0.05f * stride, 1f + Mathf.Abs(s) * 0.06f * stride);
                    break;
                }

                case CatAnimationAction.Jump:
                {
                    // Heroic athletic launch: stretched silhouette, lead knee high, trailing leg extended.
                    float flutter = Mathf.Sin(_animTime * 9f);
                    float flutter2 = Mathf.Sin(_animTime * 6.5f + 0.8f);

                    hipsOffset.y = 0.10f;
                    torsoEuler = new Vector3(8f + flutter * 2.5f, flutter2 * 4f, 0f);
                    headEuler = new Vector3(-12f - flutter * 2f, flutter2 * 5f, flutter * 1.5f);
                    targetSquash = new Vector3(0.84f, 1.22f, 0.88f);

                    // Arms flung wide & upward for balance
                    armLEuler = new Vector3(-96f + flutter * 6f, 0f, -74f - flutter2 * 5f);
                    forearmLPitch = -28f + flutter * 8f;
                    armREuler = new Vector3(-96f - flutter * 6f, 0f, 74f + flutter2 * 5f);
                    forearmRPitch = -28f - flutter * 8f;

                    // Front knee driven high, trailing leg extended back
                    legLEuler = new Vector3(-52f + flutter * 4f, 0f, -8f);
                    shinLPitch = 82f - flutter * 5f;
                    legREuler = new Vector3(24f - flutter * 4f, 0f, 8f);
                    shinRPitch = 22f + flutter2 * 6f;
                    break;
                }

                case CatAnimationAction.WallRunLeft:
                case CatAnimationAction.WallRunRight:
                {
                    // side = +1 → wall on the RIGHT. Local +Z roll tilts the top LEFT (away from the wall),
                    // so the sign is side * 42f: right wall → +42 (lean left), left wall → -42 (lean right).
                    float side = action == CatAnimationAction.WallRunRight ? 1f : -1f;

                    float s = Mathf.Sin(_gaitPhase);
                    float c = Mathf.Cos(_gaitPhase);
                    float liftL = Mathf.Max(0f, c);
                    float liftR = Mathf.Max(0f, -c);

                    // Intense ninja wall-lean sprint: crouched aero torso, head locked upright on the alley
                    hipsOffset.y = 0.02f + Mathf.Abs(c) * 0.05f;
                    bodyEuler = new Vector3(22f, 0f, side * 48f);
                    torsoEuler = new Vector3(14f, -s * 10f, side * 8f + s * 3f);
                    headEuler = new Vector3(-26f, s * 8f, -side * 42f);
                    targetSquash = new Vector3(0.94f, 1.10f, 0.92f);

                    // Rapid frantic bipedal paw scramble
                    legLEuler = new Vector3(-s * 58f, 0f, -4f);
                    shinLPitch = liftL * 84f + Mathf.Max(0f, s) * 18f;
                    legREuler = new Vector3(s * 58f, 0f, 4f);
                    shinRPitch = liftR * 84f + Mathf.Max(0f, -s) * 18f;

                    // Outer arm swept out dramatically for balance, wall-side arm clawing along the bricks
                    float pump = s * 34f;
                    float claw = Mathf.Sin(_animTime * 18f);
                    if (side > 0f)
                    {
                        armLEuler = new Vector3(54f + claw * 6f, 0f, -78f - claw * 8f);
                        forearmLPitch = -18f + claw * 10f;
                        armREuler = new Vector3(-46f + pump, 0f, 26f);
                        forearmRPitch = -70f - Mathf.Max(0f, -pump) * 0.7f;
                    }
                    else
                    {
                        armREuler = new Vector3(54f + claw * 6f, 0f, 78f + claw * 8f);
                        forearmRPitch = -18f + claw * 10f;
                        armLEuler = new Vector3(-46f - pump, 0f, -26f);
                        forearmLPitch = -70f - Mathf.Max(0f, pump) * 0.7f;
                    }

                    jawOpen = 22f + Mathf.Abs(s) * 10f;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.WallJump:
                {
                    // High-energy tucked front somersault: 360° pitch + corkscrew roll, paws snap out on exit.
                    float spinPitch = Mathf.SmoothStep(0f, 360f, t);
                    float tuck = Mathf.Sin(t * Mathf.PI);
                    float extend = Mathf.Clamp01((t - 0.58f) / 0.42f);

                    float corkscrew = Mathf.Sin(t * Mathf.PI) * 26f;
                    hipsOffset.y = 0.14f * tuck + 0.04f;
                    // A 360° pitch passes straight through x = 90°/270°, where Euler composition gimbal-locks
                    // and the corkscrew terms spin the whole body wildly. Compose the flip around world X
                    // with the corkscrew layered on cleanly instead.
                    bodyEuler = new Vector3(spinPitch, corkscrew * 0.6f, corkscrew);
                    flipComposed = true;
                    torsoEuler = new Vector3(14f + 18f * tuck, 0f, -corkscrew * 0.35f);
                    headEuler = new Vector3(-26f * tuck, 0f, 0f);

                    // Upward launch stretch at the vault peak, tight ball at the tuck
                    float stretch = Mathf.Clamp01(1f - Mathf.Abs(tuck - 0.85f) * 2.2f);
                    targetSquash = new Vector3(
                        Mathf.Lerp(1.04f, 0.84f, stretch),
                        Mathf.Lerp(0.96f, 1.22f, stretch),
                        Mathf.Lerp(1.02f, 0.88f, stretch));

                    // Paws tucked tight at the peak, then snapping out cleanly into a landing reach
                    armLEuler = new Vector3(Mathf.Lerp(-108f, -16f, extend), 0f, Mathf.Lerp(-14f, -40f, extend));
                    forearmLPitch = Mathf.Lerp(-118f, -14f, extend);
                    armREuler = new Vector3(Mathf.Lerp(-108f, -16f, extend), 0f, Mathf.Lerp(14f, 40f, extend));
                    forearmRPitch = Mathf.Lerp(-118f, -14f, extend);

                    legLEuler = new Vector3(Mathf.Lerp(-96f, -14f, extend), 0f, -6f);
                    shinLPitch = Mathf.Lerp(122f, 20f, extend);
                    legREuler = new Vector3(Mathf.Lerp(-92f, -8f, extend), 0f, 6f);
                    shinRPitch = Mathf.Lerp(118f, 16f, extend);

                    jawOpen = 34f;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.DoubleJump:
                {
                    // Nimble mid-air 360° twist-vault: tuck tight at launch, whip a crisp spin, then flare paws wide!
                    float spinYaw = Mathf.SmoothStep(0f, 360f, t);
                    float arc = Mathf.Sin(t * Mathf.PI);
                    float flare = Mathf.Clamp01((t - 0.48f) / 0.52f);

                    hipsOffset.y = 0.22f * arc + 0.06f;
                    bodyEuler = new Vector3(-14f * arc, spinYaw, -18f * arc);
                    torsoEuler = new Vector3(12f * (1f - flare) - 8f * flare, 16f * arc, -10f * arc);
                    headEuler = new Vector3(-16f * arc, -14f * arc, 6f * arc);
                    targetSquash = new Vector3(
                        Mathf.Lerp(0.84f, 0.98f, flare),
                        Mathf.Lerp(1.24f, 1.04f, flare),
                        Mathf.Lerp(0.88f, 0.98f, flare));

                    // Arms tuck in to accelerate the spin, then snap wide & high at the apex
                    armLEuler = new Vector3(Mathf.Lerp(-74f, -106f, flare), 22f * (1f - flare), Mathf.Lerp(-26f, -82f, flare));
                    forearmLPitch = Mathf.Lerp(-104f, -24f, flare);
                    armREuler = new Vector3(Mathf.Lerp(-74f, -106f, flare), -22f * (1f - flare), Mathf.Lerp(26f, 82f, flare));
                    forearmRPitch = Mathf.Lerp(-104f, -24f, flare);

                    // Air-kick split: right leg pushes down off the air while left knee drives skyward
                    legLEuler = new Vector3(Mathf.Lerp(-78f, -54f, flare), 0f, -10f);
                    shinLPitch = Mathf.Lerp(110f, 76f, flare);
                    legREuler = new Vector3(Mathf.Lerp(32f, 16f, flare), 0f, 10f);
                    shinRPitch = Mathf.Lerp(18f, 28f, flare);

                    jawOpen = 24f * arc;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Dodge:
                {
                    // Sleek low ninja dash-roll: steep forward dive, stretched speed silhouette.
                    float arc = Mathf.Sin(t * Mathf.PI);
                    float sharp = Mathf.Pow(Mathf.Max(0f, arc), 0.7f);
                    float whip = Mathf.Cos(t * Mathf.PI);

                    hipsOffset.y = -0.16f * arc;
                    bodyOffset.z = 0.18f * arc;
                    bodyEuler = new Vector3(32f * sharp, 0f, 26f * arc + whip * 4f);
                    torsoEuler = new Vector3(22f * arc, -12f * arc, -8f * arc);
                    headEuler = new Vector3(-30f * arc, 10f * arc, -6f * arc);
                    targetSquash = new Vector3(0.84f, 0.80f, 1.32f);

                    // Arms swept sharp back
                    armLEuler = new Vector3(76f * arc, -18f * arc, -34f);
                    forearmLPitch = -26f - 18f * arc;
                    armREuler = new Vector3(76f * arc, 18f * arc, 34f);
                    forearmRPitch = -26f - 18f * arc;

                    // Legs trailing dynamically behind the dive
                    legLEuler = new Vector3(-44f * arc, 0f, -8f);
                    shinLPitch = 62f * arc;
                    legREuler = new Vector3(38f * arc, 0f, 8f);
                    shinRPitch = 40f * arc;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Punch1:
                {
                    // Heavy Right-Paw Boxing Whip-Hook!
                    float stance = Mathf.Sin(t * Mathf.PI);
                    TryGetStrikeTimings(action, out float windupEnd, out float strikeEnd);
                    float strike = SnapStrikeEnvelope(t, windupEnd, strikeEnd);
                    float hit = Mathf.Max(0f, strike);
                    float coil = Mathf.Max(0f, -strike);

                    hipsOffset.y = -0.11f * stance;
                    bodyOffset.z = 0.28f * hit - 0.06f * coil;
                    bodyEuler.z = -8f * hit;
                    torsoEuler = new Vector3(10f * stance + 6f * hit, -54f * strike, 9f * hit);
                    headEuler = new Vector3(-8f * stance - 4f * hit, 44f * hit - 8f * coil, -6f * hit);
                    targetSquash = new Vector3(1f + 0.07f * hit, 1f - 0.07f * hit, 1f + 0.12f * hit);

                    // Wide planted boxer legs with deep coiled hip drop
                    legLEuler = new Vector3(-26f * stance, 0f, -10f * stance);
                    shinLPitch = 34f * stance;
                    legREuler = new Vector3(20f * stance, 0f, 10f * stance);
                    shinRPitch = 26f * stance;

                    // Right paw winds far back then whips straight across with a snapped forearm
                    armREuler = new Vector3(
                        Mathf.Lerp(-24f + 74f * coil, -108f, Mathf.Clamp01(hit)),
                        -44f * hit + 24f * coil,
                        30f + 26f * stance);
                    forearmRPitch = Mathf.Lerp(-96f, -4f, Mathf.Clamp01(hit * 1.6f)) - 20f * coil;

                    // Left paw tight at the chin
                    armLEuler = new Vector3(-52f * stance - 14f, 18f * stance, -24f);
                    forearmLPitch = -104f * stance - 16f;

                    jawOpen = 30f * hit;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Punch2:
                {
                    // Heavy Left-Paw Cross Whip-Hook!
                    float stance = Mathf.Sin(t * Mathf.PI);
                    TryGetStrikeTimings(action, out float windupEnd, out float strikeEnd);
                    float strike = SnapStrikeEnvelope(t, windupEnd, strikeEnd);
                    float hit = Mathf.Max(0f, strike);
                    float coil = Mathf.Max(0f, -strike);

                    hipsOffset.y = -0.11f * stance;
                    bodyOffset.z = 0.30f * hit - 0.07f * coil;
                    bodyEuler.z = 9f * hit;
                    torsoEuler = new Vector3(12f * stance + 7f * hit, 56f * strike, -10f * hit);
                    headEuler = new Vector3(-8f * stance - 4f * hit, -46f * hit + 8f * coil, 7f * hit);
                    targetSquash = new Vector3(1f + 0.07f * hit, 1f - 0.07f * hit, 1f + 0.12f * hit);

                    legREuler = new Vector3(-26f * stance, 0f, 10f * stance);
                    shinRPitch = 34f * stance;
                    legLEuler = new Vector3(20f * stance, 0f, -10f * stance);
                    shinLPitch = 26f * stance;

                    armLEuler = new Vector3(
                        Mathf.Lerp(-24f + 76f * coil, -110f, Mathf.Clamp01(hit)),
                        44f * hit - 24f * coil,
                        -30f - 26f * stance);
                    forearmLPitch = Mathf.Lerp(-96f, -4f, Mathf.Clamp01(hit * 1.6f)) - 20f * coil;

                    armREuler = new Vector3(-52f * stance - 14f, -18f * stance, 24f);
                    forearmRPitch = -104f * stance - 16f;

                    jawOpen = 32f * hit;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Punch3:
                {
                    // Soaring Double-Paw Overhead Hammer SLAM Finisher!
                    // Leap arc peaks early (~t=0.31) so the cat is already streaking down as the smash lands.
                    float leap = Mathf.Sin(Mathf.Clamp01(t / 0.62f) * Mathf.PI);
                    TryGetStrikeTimings(action, out float windupEnd, out float strikeEnd);
                    float slam = SnapStrikeEnvelope(t, windupEnd, strikeEnd);
                    float smash = Mathf.Max(0f, slam);
                    float windup = Mathf.Max(0f, -slam);

                    hipsOffset.y = 0.42f * leap - 0.16f * smash;
                    bodyOffset.z = 0.24f * smash;
                    torsoEuler = new Vector3(-26f * leap + 46f * smash, 0f, 0f);
                    headEuler = new Vector3(14f * leap - 26f * smash, 0f, 0f);

                    // Volumetric stretch at the apex, deep pancake squash on impact
                    targetSquash = new Vector3(
                        1f + 0.24f * smash - 0.10f * windup,
                        1f - 0.24f * smash + 0.18f * windup,
                        1f + 0.18f * smash - 0.04f * windup);

                    // Arms rack overhead through the leap, then hammer down through the smash
                    float armPitch = Mathf.Lerp(Mathf.Lerp(-6f, -172f, leap), -26f, Mathf.Clamp01(smash * 1.45f));
                    armLEuler = new Vector3(armPitch, 0f, -30f * leap - 10f * smash);
                    armREuler = new Vector3(armPitch, 0f, 30f * leap + 10f * smash);
                    forearmLPitch = Mathf.Lerp(-34f, -8f, Mathf.Clamp01(smash * 1.4f));
                    forearmRPitch = Mathf.Lerp(-34f, -8f, Mathf.Clamp01(smash * 1.4f));

                    legLEuler = new Vector3(-30f * leap - 24f * smash, 0f, -10f - 6f * smash);
                    shinLPitch = 58f * leap + 44f * smash;
                    legREuler = new Vector3(-30f * leap - 24f * smash, 0f, 10f + 6f * smash);
                    shinRPitch = 58f * leap + 44f * smash;

                    jawOpen = 42f * Mathf.Max(leap, smash);
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Flurry:
                {
                    // Q: 냥냥난무 — Hyper-speed cartoon boxing barrage (62 rad/s)!
                    float rapid = Mathf.Sin(_animTime * 62f);
                    float rapid2 = Mathf.Sin(_animTime * 62f + 1.7f);
                    float lPunch = Mathf.Max(0f, rapid);
                    float rPunch = Mathf.Max(0f, -rapid);
                    float vibrate = Mathf.Sin(_animTime * 96f);

                    hipsOffset.y = -0.14f + Mathf.Abs(rapid) * 0.04f;
                    bodyOffset.z = 0.14f + Mathf.Abs(rapid) * 0.05f;
                    bodyEuler.z = vibrate * 1.6f;
                    torsoEuler = new Vector3(16f + vibrate * 2f, rapid * 38f, rapid * 8f);
                    headEuler = new Vector3(-12f - Mathf.Abs(rapid2) * 6f, -rapid * 26f, -rapid * 5f);
                    targetSquash = new Vector3(
                        1f + Mathf.Abs(rapid) * 0.05f + vibrate * 0.012f,
                        1f - Mathf.Abs(rapid) * 0.045f,
                        1f + Mathf.Abs(rapid) * 0.06f);

                    // Wide crouched power stance
                    legLEuler = new Vector3(-26f, 0f, -16f);
                    shinLPitch = 46f;
                    legREuler = new Vector3(-26f, 0f, 16f);
                    shinRPitch = 46f;

                    armLEuler = new Vector3(-40f - lPunch * 96f, lPunch * 34f, -26f - lPunch * 14f);
                    forearmLPitch = -96f + lPunch * 88f;

                    armREuler = new Vector3(-40f - rPunch * 96f, -rPunch * 34f, 26f + rPunch * 14f);
                    forearmRPitch = -96f + rPunch * 88f;

                    jawOpen = 40f + Mathf.Abs(rapid2) * 8f;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Laser:
                {
                    // E: 레이저 하악질 — High-recoil beam roar with a deep planted brace!
                    float tremor = Mathf.Sin(_animTime * 58f);
                    float surge = Mathf.Sin(_animTime * 17f);
                    float power = 0.5f + 0.5f * surge;

                    hipsOffset.y = -0.16f;
                    bodyOffset.z = -0.18f;
                    bodyEuler.x = -6f;
                    torsoEuler = new Vector3(-18f + tremor * 1.6f, tremor * 1.2f, 0f);
                    headEuler = new Vector3(10f + tremor * 2.2f - power * 4f, 0f, tremor * 1.5f);
                    targetSquash = new Vector3(1.10f + power * 0.05f, 0.95f - power * 0.03f, 1.02f + tremor * 0.02f);

                    // Arms thrown wide back, bracing the recoil
                    armLEuler = new Vector3(46f + tremor * 3f, 0f, -68f - power * 8f);
                    forearmLPitch = -20f - power * 10f;
                    armREuler = new Vector3(46f - tremor * 3f, 0f, 68f + power * 8f);
                    forearmRPitch = -20f - power * 10f;

                    // Deep planted wide brace
                    legLEuler = new Vector3(-22f, 0f, -18f);
                    shinLPitch = 38f;
                    legREuler = new Vector3(-22f, 0f, 18f);
                    shinRPitch = 38f;

                    jawOpen = 68f + Mathf.Sin(_animTime * 42f) * 8f;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.BellySlam:
                {
                    // R: 배치기 — Comedic flying sumo torpedo belly-first!
                    float wobble = Mathf.Sin(_animTime * 18f);
                    float wobble2 = Mathf.Sin(_animTime * 23f + 1.1f);
                    float propulsion = Mathf.Sin(_animTime * 26f);

                    hipsOffset.y = 0.34f + wobble * 0.03f;
                    bodyOffset.z = 0.26f;
                    bodyEuler = new Vector3(-34f + wobble * 3f, 0f, wobble2 * 8f);
                    torsoEuler = new Vector3(-20f, 0f, wobble * 3f);
                    headEuler = new Vector3(28f + wobble2 * 4f, 0f, 0f);
                    targetSquash = new Vector3(1.34f + wobble * 0.04f, 0.88f, 1.30f);

                    // Flailing balance paws out wide
                    armLEuler = new Vector3(34f + wobble * 12f, 0f, -84f - wobble2 * 8f);
                    armREuler = new Vector3(34f - wobble * 12f, 0f, 84f + wobble2 * 8f);
                    forearmLPitch = -16f + wobble2 * 14f;
                    forearmRPitch = -16f - wobble2 * 14f;

                    // Wobbling propulsion kick
                    legLEuler = new Vector3(28f + propulsion * 16f, 0f, -18f);
                    shinLPitch = 30f + propulsion * 20f;
                    legREuler = new Vector3(28f - propulsion * 16f, 0f, 18f);
                    shinRPitch = 30f - propulsion * 20f;

                    jawOpen = 42f;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.Hit:
                {
                    // Punchy whip-back recoil: snaps back hard then wobbles forward
                    float recoil = Mathf.Sin(t * Mathf.PI);
                    // Mathf.Sin(Mathf.PI) in float32 is ~-8.7e-8, and Pow(negative, 0.55) = NaN, which would
                    // permanently poison every IIR-smoothed bone. Clamp the base to keep Pow valid.
                    float snap = Mathf.Pow(Mathf.Max(0f, recoil), 0.55f);
                    float overshoot = Mathf.Sin(t * Mathf.PI * 1.6f);

                    hipsOffset.y = -0.06f * recoil;
                    bodyOffset.z = -0.22f * snap;
                    bodyEuler.z = -10f * recoil;
                    torsoEuler = new Vector3(-32f * snap, -8f * snap, 22f * snap + overshoot * 5f);
                    headEuler = new Vector3(-26f * snap, -10f * snap, 14f * snap);
                    targetSquash = Vector3.Lerp(Vector3.one, new Vector3(1.12f, 0.88f, 0.92f), snap);

                    armLEuler = new Vector3(-52f * snap, 0f, -56f * snap - 10f);
                    forearmLPitch = -18f - 22f * snap;
                    armREuler = new Vector3(-52f * snap, 0f, 56f * snap + 10f);
                    forearmRPitch = -18f - 22f * snap;

                    legLEuler = new Vector3(16f * snap, 0f, -8f);
                    shinLPitch = 20f * snap;
                    legREuler = new Vector3(-12f * snap, 0f, 10f);
                    shinRPitch = 26f * snap;

                    jawOpen = 38f * snap;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Stunned:
                {
                    // Exaggerated dizzy sway: heavy wobbling loops with drooping head
                    float wobble = Mathf.Sin(_animTime * 7.5f);
                    float wobble2 = Mathf.Sin(_animTime * 5.1f + 2.1f);
                    float stagger = Mathf.Sin(_animTime * 3.7f);

                    hipsOffset.y = -0.07f + wobble * 0.015f;
                    bodyEuler.z = wobble2 * 6f;
                    torsoEuler = new Vector3(20f + wobble2 * 6f, wobble * 18f, wobble * 22f);
                    headEuler = new Vector3(24f + wobble * 8f, Mathf.Sin(_animTime * 10.5f) * 38f, wobble * 20f);

                    armLEuler = new Vector3(14f + wobble * 22f, 0f, -30f + wobble2 * 8f);
                    armREuler = new Vector3(14f - wobble * 22f, 0f, 30f - wobble2 * 8f);
                    forearmLPitch = -8f - wobble * 10f;
                    forearmRPitch = -8f + wobble * 10f;

                    legLEuler = new Vector3(-6f + stagger * 8f, 0f, -10f);
                    legREuler = new Vector3(-6f - stagger * 8f, 0f, 10f);
                    shinLPitch = 16f;
                    shinRPitch = 16f;

                    jawOpen = 18f + wobble2 * 5f;
                    break;
                }

                case CatAnimationAction.BossWindup:
                {
                    // Menacing towering roar-coil: hunched forward, paw raised, whole body trembling
                    float tremor = Mathf.Sin(_animTime * 36f);
                    float coil = Mathf.Sin(_animTime * 4.2f) * 0.5f + 0.5f;

                    hipsOffset.y = -0.10f - coil * 0.03f;
                    bodyOffset.z = -0.05f;
                    torsoEuler = new Vector3(-16f + tremor * 2.5f, -44f + tremor * 2f, 12f);
                    headEuler = new Vector3(10f - tremor * 2f, 36f, -9f);
                    targetSquash = new Vector3(1.14f + tremor * 0.008f, 1.02f, 1.08f);

                    // Right claw raised high, left claw poised
                    armREuler = new Vector3(-162f - tremor * 2f, 24f, 42f);
                    forearmRPitch = -38f;
                    armLEuler = new Vector3(-52f, -18f, -36f);
                    forearmLPitch = -82f;

                    legLEuler = new Vector3(-24f, 0f, -16f);
                    shinLPitch = 40f;
                    legREuler = new Vector3(18f, 0f, 16f);
                    shinRPitch = 30f;

                    jawOpen = 60f + tremor * 4f;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.BossCharge:
                {
                    // Thunderous stomping bull-rush with a wide low head-down bulldoze
                    float s = Mathf.Sin(_gaitPhase);
                    float c = Mathf.Cos(_gaitPhase);
                    float liftL = Mathf.Max(0f, c);
                    float liftR = Mathf.Max(0f, -c);
                    float stomp = 1f - Mathf.Abs(c);

                    hipsOffset.y = Mathf.Abs(c) * 0.11f - stomp * 0.04f;
                    bodyEuler.z = s * 5f;
                    torsoEuler = new Vector3(24f + stomp * 5f, -s * 22f, s * 9f);
                    headEuler = new Vector3(-20f, s * 16f, -s * 4f);
                    targetSquash = new Vector3(1.13f - stomp * 0.03f, 0.90f + stomp * 0.02f, 1.10f + stomp * 0.04f);

                    legLEuler = new Vector3(-s * 52f, 0f, -10f);
                    shinLPitch = liftL * 68f;
                    legREuler = new Vector3(s * 52f, 0f, 10f);
                    shinRPitch = liftR * 68f;

                    armLEuler = new Vector3(-38f + s * 42f, 0f, -54f);
                    forearmLPitch = -62f;
                    armREuler = new Vector3(-38f - s * 42f, 0f, 54f);
                    forearmRPitch = -62f;

                    jawOpen = 52f;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.Surrender:
                {
                    // Belly-up comedic surrender with wildly flailing curled paws!
                    float flail = Mathf.Sin(_animTime * 9.5f);
                    float flail2 = Mathf.Sin(_animTime * 7.2f + 1.4f);

                    bodyOffset = new Vector3(0f, 0.24f + flail * 0.015f, 0f);
                    // Keep the pelvis tilt well away from x = -90°: the flail roll would gimbal-lock there
                    // and let the smallest wobble flip the whole body around.
                    bodyEuler = new Vector3(-76f + flail2 * 2f, 0f, flail * 3f);
                    armLEuler = new Vector3(-62f + flail * 18f, 0f, -46f - flail2 * 12f);
                    forearmLPitch = -82f + flail2 * 22f;
                    armREuler = new Vector3(-62f - flail * 18f, 0f, 46f + flail2 * 12f);
                    forearmRPitch = -82f - flail2 * 22f;
                    legLEuler = new Vector3(-40f + flail2 * 14f, 0f, -24f);
                    shinLPitch = 70f - flail * 18f;
                    legREuler = new Vector3(-40f - flail2 * 14f, 0f, 24f);
                    shinRPitch = 70f + flail * 18f;
                    headEuler = new Vector3(34f + flail * 5f, flail2 * 8f, 0f);
                    aggressive = false;
                    break;
                }

                case CatAnimationAction.Dead:
                {
                    bodyOffset = new Vector3(0f, 0.18f, 0f);
                    bodyEuler = new Vector3(0f, 0f, 88f);
                    armLEuler = new Vector3(-18f, 0f, -24f);
                    armREuler = new Vector3(18f, 0f, 24f);
                    legLEuler = new Vector3(-14f, 0f, -8f);
                    legREuler = new Vector3(14f, 0f, 8f);
                    aggressive = false;
                    break;
                }

                case CatAnimationAction.KungFuSpinKick:
                {
                    // 360° 선풍각 돌려차기 — explosive jumping spinning roundhouse kick!
                    float arc = Mathf.Sin(t * Mathf.PI);
                    TryGetStrikeTimings(action, out float windupEnd, out float strikeEnd);
                    float kick = SnapStrikeEnvelope(t, windupEnd, strikeEnd);
                    float ext = Mathf.Max(0f, kick);
                    float coil = Mathf.Max(0f, -kick);
                    float spin = Mathf.SmoothStep(0f, 360f, t);

                    hipsOffset.y = 0.22f * arc - 0.10f * coil;
                    bodyOffset.z = 0.20f * ext;
                    bodyEuler = new Vector3(-12f * arc, spin, -28f * arc - 6f * ext);
                    torsoEuler = new Vector3(-16f * arc, 18f * kick, -20f * arc);
                    headEuler = new Vector3(10f * arc, -24f * arc, 12f * arc);
                    targetSquash = new Vector3(0.94f + 0.14f * ext, 1.08f - 0.16f * ext, 0.96f + 0.12f * ext);

                    // Right leg razor-straight high roundhouse
                    legREuler = new Vector3(-102f * ext - 26f * arc, 20f * arc, 40f * arc);
                    shinRPitch = Mathf.Lerp(62f, 2f, ext);

                    // Left leg pivots cleanly under the spin
                    legLEuler = new Vector3(12f * arc, 0f, -12f);
                    shinLPitch = Mathf.Lerp(6f, 58f, arc);

                    // Counterweight arm sweep: left arm tucked, right arm flung back for torque
                    armLEuler = new Vector3(-72f * arc, 36f * arc, -50f);
                    forearmLPitch = -108f * arc - 14f;
                    armREuler = new Vector3(40f * arc + 6f, -34f * arc, 54f);
                    forearmRPitch = -20f - 30f * arc;

                    jawOpen = 34f * ext;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuPalm:
                {
                    // 마보 촌경 발경장 — deep Horse Stance, then explosive one-inch palm thrust!
                    float stance = Mathf.Sin(t * Mathf.PI);
                    TryGetStrikeTimings(action, out float windupEnd, out float strikeEnd);
                    float strike = SnapStrikeEnvelope(t, windupEnd, strikeEnd);
                    float thrust = Mathf.Max(0f, strike);
                    float coil = Mathf.Max(0f, -strike);

                    hipsOffset.y = -0.22f * stance - 0.04f * coil;
                    bodyOffset.z = 0.38f * thrust;
                    torsoEuler = new Vector3(14f * stance + 4f * thrust, -56f * strike, 8f * thrust);
                    headEuler = new Vector3(-10f * stance, 46f * thrust, 0f);
                    targetSquash = Vector3.Lerp(
                        new Vector3(1.06f, 0.94f, 1.00f),
                        new Vector3(1.18f, 0.80f, 1.24f),
                        Mathf.Clamp01(thrust * 1.4f));

                    // Deep wide Horse Stance (馬步) legs
                    legLEuler = new Vector3(-42f * stance, -22f * stance, -30f * stance);
                    shinLPitch = 70f * stance;
                    legREuler = new Vector3(-42f * stance, 22f * stance, 30f * stance);
                    shinRPitch = 70f * stance;

                    // Right palm winds tight to the hip then shoots straight forward.
                    // Branching on `strike < 0f` would re-trigger the windup whenever the elastic
                    // follow-through envelope dips negative in the tail of the clip (t ~= 0.66-0.94),
                    // snapping both arms back. Drive the pose from a monotonic release window instead so
                    // the follow-through stays extended and simply relaxes as `thrust` decays.
                    float palmThrust = Mathf.Clamp01(thrust);
                    float release = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.22f) / 0.10f));

                    Vector3 palmWindupR = new Vector3(40f * stance, 22f * stance, 26f);
                    Vector3 palmThrustR = new Vector3(-102f * palmThrust, -16f * palmThrust, 8f);
                    armREuler = Vector3.Lerp(palmWindupR, palmThrustR, release);
                    forearmRPitch = Mathf.Lerp(-112f * stance, Mathf.Lerp(-112f * stance, -2f, palmThrust), release);

                    // Left arm guards forward during windup, then chambers sharply to the hip (hikite)
                    Vector3 palmWindupL = new Vector3(-58f * stance, 0f, -24f);
                    Vector3 palmChamberL = new Vector3(50f * palmThrust, -16f * palmThrust, -30f);
                    armLEuler = Vector3.Lerp(palmWindupL, palmChamberL, release);
                    forearmLPitch = Mathf.Lerp(-88f * stance, Mathf.Lerp(-88f * stance, -118f, palmThrust), release);

                    jawOpen = 48f * thrust;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuCraneKick:
                {
                    // 학권 도약 이단 비각 — soaring flying crane side kick!
                    float leap = Mathf.Sin(t * Mathf.PI);
                    TryGetStrikeTimings(action, out float windupEnd, out float strikeEnd);
                    float kick = SnapStrikeEnvelope(t, windupEnd, strikeEnd);
                    float ext = Mathf.Max(0f, kick);
                    float wing = Mathf.Sin(_animTime * 7.5f);

                    hipsOffset.y = 0.48f * leap;
                    bodyOffset.z = 0.26f * ext;
                    bodyEuler = new Vector3(-16f * leap, -58f * ext, 24f * ext + wing * 3f);
                    torsoEuler = new Vector3(-14f * leap, 22f * ext, -20f * ext);
                    headEuler = new Vector3(8f * leap, 40f * ext, -10f * ext);
                    targetSquash = new Vector3(0.90f + 0.05f * ext, 1.14f - 0.06f * ext, 1.04f);

                    // Huge spread crane-wing arms
                    armLEuler = new Vector3(-32f * leap, 0f, -102f * leap - 14f * ext);
                    forearmLPitch = -22f * leap - 10f;
                    armREuler = new Vector3(-32f * leap, 0f, 102f * leap + 14f * ext);
                    forearmRPitch = -22f * leap - 10f;

                    // Right leg pierces straight out, left leg tucked tight underneath
                    legREuler = new Vector3(-100f * ext - 22f * leap, 0f, 24f * ext);
                    shinRPitch = Mathf.Lerp(74f, 2f, ext);
                    legLEuler = new Vector3(-62f * leap, 0f, -14f);
                    shinLPitch = 104f * leap;

                    jawOpen = 38f * ext;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuSweepKick:
                {
                    // 지당권 하단 360도 쓸어차기 — ultra-low crouching dragon ground sweep!
                    float low = Mathf.Sin(t * Mathf.PI);
                    float whip = Mathf.Cos(t * Mathf.PI);
                    float spin = Mathf.SmoothStep(0f, -360f, t);

                    hipsOffset.y = -0.34f * low;
                    bodyOffset.y = -0.06f * low;
                    bodyEuler = new Vector3(30f * low, spin, 20f * low + whip * 3f);
                    torsoEuler = new Vector3(26f * low, -20f * low, 12f * low);
                    headEuler = new Vector3(-34f * low, 18f * low, -12f * low);
                    targetSquash = new Vector3(1.16f, 0.80f, 1.12f);

                    // Left paw braced toward the asphalt, right arm whipping out for balance
                    armLEuler = new Vector3(-64f * low, 0f, -42f);
                    forearmLPitch = -8f;
                    armREuler = new Vector3(-30f * low, 0f, 86f * low);
                    forearmRPitch = -30f;

                    // Left leg deeply crouched, right leg fully extended sweeping the floor
                    legLEuler = new Vector3(-68f * low, 0f, -18f);
                    shinLPitch = 118f * low;
                    legREuler = new Vector3(-78f * low, 18f * low, 64f * low);
                    shinRPitch = 2f;

                    jawOpen = 28f * low;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuAirDiveKick:
                {
                    // 천강 공중 급강하 발차기 — screaming meteor-kick dive!
                    float pulse = Mathf.Sin(_animTime * 28f);
                    float rush = Mathf.Sin(_animTime * 44f);

                    hipsOffset.y = 0.10f + pulse * 0.02f;
                    bodyOffset.z = 0.12f;
                    bodyEuler = new Vector3(48f + rush * 1.8f, -26f, 14f + pulse * 3f);
                    torsoEuler = new Vector3(18f, 14f, -10f + rush * 1.5f);
                    headEuler = new Vector3(-38f - pulse * 3f, 20f, 0f);
                    targetSquash = new Vector3(0.84f + rush * 0.012f, 1.24f, 0.90f);

                    // Arms swept tightly back like re-entry fins
                    armLEuler = new Vector3(64f + rush * 3f, 0f, -52f);
                    forearmLPitch = -16f;
                    armREuler = new Vector3(64f - rush * 3f, 0f, 52f);
                    forearmRPitch = -16f;

                    // Right leg thrusts straight down like a spear, left knee tucks tight
                    legREuler = new Vector3(-70f, 0f, 6f);
                    shinRPitch = 2f;
                    legLEuler = new Vector3(-76f, 0f, -14f);
                    shinLPitch = 106f;

                    jawOpen = 46f;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuParryStance:
                {
                    // 태극·학권 외다리 반격 — fluid Tai Chi yin-yang figure-8 sweeping palm flow!
                    float flow = Mathf.Sin(_animTime * 5.5f);
                    float flow2 = Mathf.Cos(_animTime * 5.5f);
                    float breathe = Mathf.Sin(_animTime * 3.1f);

                    hipsOffset.y = -0.09f + breathe * 0.016f;
                    bodyEuler = new Vector3(0f, -26f + flow2 * 5f, flow * 5f);
                    torsoEuler = new Vector3(-8f + breathe * 2f, -18f + flow * 7f, flow * 5f);
                    headEuler = new Vector3(5f, 40f + flow2 * 6f, -flow * 3f);
                    targetSquash = new Vector3(1f - breathe * 0.012f, 1f + breathe * 0.014f, 1f);

                    // Left leg grounded firmly, right knee lifted high in Crane stance
                    legLEuler = new Vector3(-18f, 0f, -12f);
                    shinLPitch = 32f;
                    legREuler = new Vector3(-70f + flow * 3f, 0f, 22f);
                    shinRPitch = 98f;

                    // Both arms trace counter-phase yin-yang arcs
                    armLEuler = new Vector3(-128f + flow * 24f, 22f + flow2 * 10f, -44f + flow2 * 10f);
                    forearmLPitch = -62f + flow * 16f;
                    armREuler = new Vector3(-58f - flow * 24f, -30f - flow2 * 12f, 22f - flow2 * 12f);
                    forearmRPitch = -52f - flow * 18f;

                    jawOpen = 6f + (0.5f + 0.5f * breathe) * 4f;
                    aggressive = true;
                    smoothRoot = true;
                    break;
                }

                case CatAnimationAction.KungFuHurricaneKick:
                {
                    // 소림 용권 선풍각 — blazing 1440°/s hovering Shaolin tornado!
                    // Continuous accumulation (seeded from the current body yaw on entry) instead of
                    // (_animTime * 1440) % 360, which jumped the body to an arbitrary yaw each frame.
                    _hurricaneYaw += 1440f * dt;
                    float spinYaw = _hurricaneYaw;
                    float bob = Mathf.Sin(_animTime * 20f);
                    float vortex = Mathf.Sin(_animTime * 26f);
                    float whip = Mathf.Cos(_animTime * 12f);

                    hipsOffset.y = 0.34f + bob * 0.06f;
                    bodyEuler = new Vector3(-10f + vortex * 2f, spinYaw, 22f + whip * 4f);
                    torsoEuler = new Vector3(-12f, 22f + whip * 6f, -16f);
                    headEuler = new Vector3(10f, -16f - whip * 5f, 4f);
                    targetSquash = new Vector3(
                        1.08f + vortex * 0.04f,
                        0.92f - vortex * 0.03f,
                        1.08f + vortex * 0.04f);

                    // Right leg extended horizontally, whipping at full stretch
                    legREuler = new Vector3(-94f - whip * 5f, 0f, 34f);
                    shinRPitch = 3f;
                    legLEuler = new Vector3(-50f, 0f, -16f);
                    shinLPitch = 88f;

                    // Tight spinning martial guard
                    armLEuler = new Vector3(-42f + whip * 5f, 28f, -58f);
                    forearmLPitch = -78f;
                    armREuler = new Vector3(-42f - whip * 5f, -28f, 58f);
                    forearmRPitch = -78f;

                    jawOpen = 40f + Mathf.Abs(bob) * 6f;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }
            }

            // ---------- 피격 방향성 리코일 (Hit 포즈가 아니어도 상체가 타격 반대편으로 꺾인다) ----------
            if (_hitRecoilTimer > 0f)
            {
                float remaining = Mathf.Clamp01(_hitRecoilTimer / Mathf.Max(0.0001f, _hitRecoilDuration));
                // 빠른 스냅백: remaining^0.55. 분수 지수 Pow 앞의 0 하한 클램프는 NaN 방지 필수 조건.
                float snap = Mathf.Pow(Mathf.Max(0f, remaining), 0.55f);
                float recoilAmt = hitRecoilAngle * _hitRecoilStrength * snap;
                float pitch = recoilAmt * _hitRecoilLocalDir.z;  // 정면 타격(로컬 -Z) → 뒤로 젖힘(음수 X)
                float roll = -recoilAmt * _hitRecoilLocalDir.x;  // 측면 타격 → 밀린 쪽으로 기울임
                torsoEuler += new Vector3(pitch * 0.72f, roll * 0.35f, roll * 0.55f);
                headEuler += new Vector3(pitch, roll * 0.4f, roll * 0.7f);
            }

            // ---------- Elastic squash & stretch rings (landing / takeoff / strike impact) ----------
            // Landing: boosted 0.24 elastic bounce with a damped-cosine ring so the cat visibly pancakes then rebounds.
            if (_landingSquash > 0.001f)
            {
                float ring = Mathf.Cos(_landingPhase * 24f) * _landingSquash;
                float sq = 0.24f * ring;
                targetSquash = new Vector3(targetSquash.x + sq * 0.85f, targetSquash.y - sq * 1.2f, targetSquash.z + sq * 0.6f);
            }

            // Takeoff: instant vertical stretch that springs back, thinning the silhouette as it launches.
            if (_launchStretch > 0.001f)
            {
                float ring = Mathf.Cos(_launchPhase * 20f) * Mathf.Exp(-_launchPhase * 7f) * _launchStretch;
                targetSquash = new Vector3(
                    targetSquash.x - ring * 0.10f,
                    targetSquash.y + ring * 0.16f,
                    targetSquash.z - ring * 0.08f);
            }

            // Peak strike moment: vivo-elastic body pop that snaps outward on the hit frame.
            float impactDrive = StrikeImpactDrive(action, t);
            if (impactDrive > 0.72f && _lastImpactDrive <= 0.72f)
            {
                _impactSquash = 1f;
                _impactPhase = 0f;
            }
            _lastImpactDrive = impactDrive;

            if (_impactSquash > 0.001f)
            {
                float ring = Mathf.Cos(_impactPhase * 30f) * Mathf.Exp(-_impactPhase * 8f) * _impactSquash;
                targetSquash = new Vector3(
                    targetSquash.x + ring * 0.14f,
                    targetSquash.y - ring * 0.18f,
                    targetSquash.z + ring * 0.16f);
            }

            // ---------- 피격 임팩트 스퀘시 (언스케일드, 타격 축 눌림 → 탄성 반동) ----------
            // HitStop 중에도 1프레임째부터 몸이 타격 축으로 눌리고, 감쇠 코사인 링으로 탄성 있게 되돌아온다.
            if (_hitImpactSquash > 0.001f)
            {
                float u = Mathf.Clamp01(_hitImpactPhase / Mathf.Max(0.01f, hitSquashDuration));
                float decay = (1f - u) * (1f - u);
                // u=0에서 최대 눌림 → 반동 스트레치 → 잔진동 후 진정.
                float ring = Mathf.Cos(u * Mathf.PI * 2.5f) * decay;
                float amp = _hitImpactSquash * hitSquashStrength * ring;
                float fwd = Mathf.Abs(_hitVibLocalDir.z);
                float side = Mathf.Abs(_hitVibLocalDir.x);
                // 타격 축으로 눌리고 수직 축으로 퍼지며(와이드), 살짝 납작해진다.
                Vector3 hitSquashDelta = new Vector3(
                    amp * (0.65f * fwd - side),
                    -amp * 0.35f,
                    amp * (0.65f * side - fwd));
                targetSquash = new Vector3(
                    Mathf.Max(0.45f, targetSquash.x + hitSquashDelta.x),
                    Mathf.Max(0.45f, targetSquash.y + hitSquashDelta.y),
                    Mathf.Max(0.45f, targetSquash.z + hitSquashDelta.z));
            }

            // ---------- Adaptive blend speeds: explosive on hits, weighty on locomotion ----------
            float poseRate = PoseBlendRate(action);

            // Combat actions get an extra surge whenever the target pose jumps hard in one frame
            // (whip-crack strikes, flurry oscillation) so the snap reads instead of being smeared.
            // Locomotion / idle deliberately skip this so their cycles stay fluid and weighty.
            if (poseRate >= 30f)
            {
                float maxDelta = Mathf.Abs(torsoEuler.y - _curTorsoEuler.y) + Mathf.Abs(torsoEuler.x - _curTorsoEuler.x);
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(headEuler.y - _curHeadEuler.y));
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(armLEuler.x - _curArmLEuler.x));
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(armREuler.x - _curArmREuler.x));
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(legLEuler.x - _curLegLEuler.x));
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(legREuler.x - _curLegREuler.x));
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(shinLPitch - _curShinLPitch));
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(shinRPitch - _curShinRPitch));
                poseRate = Mathf.Min(78f, poseRate + maxDelta * 0.55f);
            }

            // 피격 레이어가 살아 있는 동안에는 HitStop(timeScale ≈ 0) 중에도 포즈/스퀘시 블렌딩이
            // unscaled 속도로 따라온다(일시정지 중에는 완전 동결). 피격 프레임 1부터 연출이 즉시 읽히게 하는 핵심 분기.
            bool isPaused = GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Paused;
            float feelDt = !isPaused && (_hitRecoilTimer > 0f || _hitImpactSquash > 0.001f)
                ? Mathf.Max(dt, Time.unscaledDeltaTime)
                : dt;
            float poseLerp = 1f - Mathf.Exp(-poseRate * feelDt);

            float rootRate = smoothRoot ? 16f : 30f;
            if (IsStrikeAction(action) || impactDrive > 0.02f) rootRate = 36f;
            float rootLerp = 1f - Mathf.Exp(-rootRate * feelDt);

            _curBodyOffset = Vector3.Lerp(_curBodyOffset, bodyOffset, rootLerp);
            _curSquash = Vector3.Lerp(_curSquash, targetSquash, 1f - Mathf.Exp(-30f * feelDt));

            _curHipsOffset = Vector3.Lerp(_curHipsOffset, hipsOffset, poseLerp);
            _curTorsoEuler = Vector3.Lerp(_curTorsoEuler, torsoEuler, poseLerp);
            _curHeadEuler = Vector3.Lerp(_curHeadEuler, headEuler, poseLerp);
            _curArmLEuler = Vector3.Lerp(_curArmLEuler, armLEuler, poseLerp);
            _curArmREuler = Vector3.Lerp(_curArmREuler, armREuler, poseLerp);
            _curForearmLPitch = Mathf.Lerp(_curForearmLPitch, forearmLPitch, poseLerp);
            _curForearmRPitch = Mathf.Lerp(_curForearmRPitch, forearmRPitch, poseLerp);
            _curLegLEuler = Vector3.Lerp(_curLegLEuler, legLEuler, poseLerp);
            _curLegREuler = Vector3.Lerp(_curLegREuler, legREuler, poseLerp);
            _curShinLPitch = Mathf.Lerp(_curShinLPitch, shinLPitch, poseLerp);
            _curShinRPitch = Mathf.Lerp(_curShinRPitch, shinRPitch, poseLerp);

            bool spinning = action == CatAnimationAction.KungFuSpinKick
                            || action == CatAnimationAction.KungFuSweepKick
                            || action == CatAnimationAction.KungFuHurricaneKick
                            || action == CatAnimationAction.DoubleJump;
            bool pitchSpinning = action == CatAnimationAction.WallJump;

            // Assign a spinning axis directly: a numeric lerp would take the short path
            // (e.g. 359 -> 0) and visibly snap the body backward across the 360° wrap.
            // Outside the spin, LerpAngle keeps the resting ±360 from unwinding backwards.
            _curBodyEuler.x = pitchSpinning ? bodyEuler.x : Mathf.LerpAngle(_curBodyEuler.x, bodyEuler.x, rootLerp);
            _curBodyEuler.y = spinning ? bodyEuler.y : Mathf.LerpAngle(_curBodyEuler.y, bodyEuler.y, rootLerp);
            _curBodyEuler.z = Mathf.Lerp(_curBodyEuler.z, bodyEuler.z, rootLerp);

            // Track how fast the whole body is spinning so the tail can counter-whip with real drag
            if (dt > 0.0001f)
            {
                float rawSpin = Mathf.Clamp(Mathf.DeltaAngle(_prevBodyYaw, _curBodyEuler.y) / dt, -1600f, 1600f);
                _bodySpinRate = Mathf.Lerp(_bodySpinRate, rawSpin, 1f - Mathf.Exp(-14f * dt));
                _prevBodyYaw = _curBodyEuler.y;
            }

            // Flips composed around world X (see flipComposed) avoid the Euler singularity at 90°/270°,
            // where the corkscrew yaw/roll would otherwise whip the body around. Smoothed Euler values are
            // still used for the corkscrew components so the flip keeps its damping.
            Quaternion bodyRot;
            if (flipComposed)
            {
                bodyRot = Quaternion.AngleAxis(_curBodyEuler.x, Vector3.right)
                          * Quaternion.Euler(0f, _curBodyEuler.y, _curBodyEuler.z);
            }
            else
            {
                bodyRot = Quaternion.Euler(_curBodyEuler);
            }

            // ---------- HitStop 중에도 떨리는 피격 진동(언스케일드, 2차 감쇠) ----------
            // bodyRoot 위치에 직접 합성하고 _curBodyOffset에는 절대 섞지 않는다 → 진동 종료 시 드리프트 0.
            Vector3 vibOffset = Vector3.zero;
            if (_hitVibTimer > 0f && _hitVibAmp > 0f)
            {
                float rem = Mathf.Clamp01(_hitVibTimer / Mathf.Max(0.0001f, _hitVibDuration));
                float decay = rem * rem; // 2차 감쇠: 끝으로 갈수록 빠르게 잦아든다
                float angle = _hitVibPhase + _hitVibElapsed * hitVibrationFrequency * Mathf.PI * 2f;
                Vector3 perpDir = new Vector3(-_hitVibLocalDir.z, 0f, _hitVibLocalDir.x);
                vibOffset = (_hitVibLocalDir * Mathf.Sin(angle)
                             + perpDir * Mathf.Sin(angle * 1.13f + 1.7f)) * (_hitVibAmp * decay);
            }

            if (bodyRoot != null)
            {
                bodyRoot.localPosition = _bodyBasePos + _curBodyOffset + vibOffset;
                bodyRoot.localRotation = _bodyBaseRot * bodyRot;
                bodyRoot.localScale = Vector3.Scale(_bodyBaseScale, _curSquash);
            }

            if (hips != null)
                hips.localPosition = _hipsBasePos + _curHipsOffset;

            if (torso != null)
            {
                torso.localRotation = Quaternion.Euler(_curTorsoEuler);
                if (action == CatAnimationAction.Dead)
                {
                    torso.localScale = _torsoBaseScale;
                }
                else
                {
                    float breathRate = aggressive ? 6.5f : 3.0f;
                    float breathAmp = aggressive ? 0.032f : 0.018f;
                    // Integrate the phase so aggressive<->calm rate changes glide instead of
                    // jumping the sine argument (which popped the chest scale mid-breath).
                    _breathPhase += dt * breathRate;
                    float b = 1f + Mathf.Sin(_breathPhase) * breathAmp;
                    torso.localScale = new Vector3(_torsoBaseScale.x * b, _torsoBaseScale.y, _torsoBaseScale.z * b);
                }
            }

            if (head != null) head.localRotation = Quaternion.Euler(_curHeadEuler);
            if (leftArm != null) leftArm.localRotation = Quaternion.Euler(_curArmLEuler);
            if (leftForearm != null) leftForearm.localRotation = Quaternion.Euler(_curForearmLPitch, 0f, 0f);
            if (rightArm != null) rightArm.localRotation = Quaternion.Euler(_curArmREuler);
            if (rightForearm != null) rightForearm.localRotation = Quaternion.Euler(_curForearmRPitch, 0f, 0f);

            if (leftLeg != null) leftLeg.localRotation = Quaternion.Euler(_curLegLEuler);
            if (leftShin != null) leftShin.localRotation = Quaternion.Euler(_curShinLPitch, 0f, 0f);
            if (rightLeg != null) rightLeg.localRotation = Quaternion.Euler(_curLegREuler);
            if (rightShin != null) rightShin.localRotation = Quaternion.Euler(_curShinRPitch, 0f, 0f);

            // Apply skinned Kitty_001 facial bones (jaw & ears) in head mesh space
            ApplyFacialBones(jawOpen, aggressive, action, dt);

            // Apply 5-segment fluid tail wave!
            ApplyTail(aggressive, action, time, dt);
        }

        /// <summary>
        /// Adaptive pose blend rate per action: 38-45 = explosive strike snap, 16-22 = weighty flow.
        /// </summary>
        private static float PoseBlendRate(CatAnimationAction action)
        {
            switch (action)
            {
                case CatAnimationAction.Punch1:
                case CatAnimationAction.Punch2:
                case CatAnimationAction.KungFuPalm:
                    return 42f;

                case CatAnimationAction.Punch3:
                case CatAnimationAction.KungFuSpinKick:
                case CatAnimationAction.KungFuCraneKick:
                case CatAnimationAction.BellySlam:
                    return 44f;

                case CatAnimationAction.KungFuHurricaneKick:
                case CatAnimationAction.KungFuSweepKick:
                case CatAnimationAction.WallJump:
                case CatAnimationAction.DoubleJump:
                case CatAnimationAction.Jump:
                case CatAnimationAction.Hit:
                    return 40f;

                case CatAnimationAction.Flurry:
                case CatAnimationAction.Laser:
                case CatAnimationAction.BossWindup:
                case CatAnimationAction.BossCharge:
                case CatAnimationAction.KungFuAirDiveKick:
                case CatAnimationAction.Dodge:
                    return 38f;

                case CatAnimationAction.Run:
                case CatAnimationAction.WallRunLeft:
                case CatAnimationAction.WallRunRight:
                    return 22f;

                case CatAnimationAction.Idle:
                    return 19f;

                case CatAnimationAction.KungFuParryStance:
                    return 16f;

                case CatAnimationAction.Stunned:
                    return 12f;

                case CatAnimationAction.Dead:
                case CatAnimationAction.Surrender:
                    return 10f;

                default:
                    return 26f;
            }
        }

        /// <summary>Sharp near-peak window used to fire the body's impact squash impulse.</summary>
        private static float StrikeImpactDrive(CatAnimationAction action, float t)
        {
            // 포즈 스위치와 동일한 TryGetStrikeTimings 타이밍을 공유해 임팩트 스퀘시가
            // 포즈 최고점과 반드시 같은 프레임에 맞물리게 한다.
            return TryGetStrikeTimings(action, out float windupEnd, out float strikeEnd)
                ? Mathf.Max(0f, SnapStrikeEnvelope(t, windupEnd, strikeEnd))
                : 0f;
        }

        private void ApplyFacialBones(float jawOpen, bool aggressive, CatAnimationAction action, float dt)
        {
            Transform refFrame = _headMeshRoot != null ? _headMeshRoot : head;
            if (refFrame == null) return;

            // Jaw: smooth toward the target so roars swell and snap rather than popping.
            float jawRate = jawOpen > _curJawOpen ? 30f : 20f;
            _curJawOpen = Mathf.Lerp(_curJawOpen, jawOpen, 1f - Mathf.Exp(-jawRate * dt));

            if (jaw != null)
            {
                jaw.localRotation = _jawBaseRot;
                if (_curJawOpen > 0.01f)
                    jaw.rotation = Quaternion.AngleAxis(_curJawOpen, refFrame.TransformDirection(Vector3.right)) * jaw.rotation;
            }

            bool flat = aggressive || action == CatAnimationAction.Hit || action == CatAnimationAction.Stunned;
            _earFlatWeight = Mathf.MoveTowards(_earFlatWeight, flat ? 1f : 0f, dt * 9f);

            // Wind/sprint ear-sweep: parkour & dive actions plaster the ears flat with extra sting
            bool earSwept = action == CatAnimationAction.WallRunLeft
                            || action == CatAnimationAction.WallRunRight
                            || action == CatAnimationAction.KungFuAirDiveKick
                            || action == CatAnimationAction.Jump
                            || action == CatAnimationAction.DoubleJump
                            || (action == CatAnimationAction.Run && _moveSpeed > 0.75f)
                            || action == CatAnimationAction.KungFuHurricaneKick;
            _earSweepWeight = Mathf.MoveTowards(_earSweepWeight, earSwept ? 1f : 0f, dt * 6f);

            float twitch = 0f;
            bool earTwitchSuppressed = flat || action == CatAnimationAction.Dead || action == CatAnimationAction.Surrender;
            if (earTwitchSuppressed)
            {
                // Park the elapsed timer past the twitch window so relaxing out of combat doesn't
                // immediately replay the tail of a twitch that was suppressed mid-animation.
                _earTwitchElapsed = 1f;
            }
            else
            {
                _earTwitchTimer -= dt;
                if (_earTwitchTimer <= 0f)
                {
                    _earTwitchTimer = Random.Range(1.8f, 4.6f);
                    _earTwitchElapsed = 0f;
                    _earTwitchSide = Random.value < 0.5f ? 0 : 1;
                }
                _earTwitchElapsed += dt;
                if (_earTwitchElapsed < 0.16f)
                    twitch = Mathf.Sin(_earTwitchElapsed / 0.16f * Mathf.PI) * 28f;
            }

            // Heroic / ferocious finishers fold the ears hardest; smooth so the fold swells instead of popping.
            bool bigRoar = action == CatAnimationAction.BossWindup
                           || action == CatAnimationAction.Laser
                           || action == CatAnimationAction.BossCharge
                           || action == CatAnimationAction.KungFuPalm
                           || action == CatAnimationAction.Flurry;
            _bigRoarWeight = Mathf.MoveTowards(_bigRoarWeight, bigRoar ? 1f : 0f, dt * 5f);
            float foldAngle = Mathf.Lerp(38f, 62f, _bigRoarWeight) + _earSweepWeight * 14f;
            float backSweep = _earSweepWeight * 26f;

            // One composed world rotation per ear instead of two sequential AngleAxis writes.
            // Composition order matches the old chained writes (right-fold applied outermost).
            if (earLeft != null)
            {
                earLeft.localRotation = _earLBaseRot;
                float leftTwist = _earFlatWeight * foldAngle + (_earTwitchSide == 0 ? twitch : 0f);
                Quaternion leftFold = Quaternion.AngleAxis(-_earFlatWeight * foldAngle - backSweep, refFrame.TransformDirection(Vector3.right))
                                      * Quaternion.AngleAxis(leftTwist, refFrame.TransformDirection(Vector3.forward));
                earLeft.rotation = leftFold * earLeft.rotation;
            }
            if (earRight != null)
            {
                earRight.localRotation = _earRBaseRot;
                float rightTwist = -_earFlatWeight * foldAngle - (_earTwitchSide == 1 ? twitch : 0f);
                Quaternion rightFold = Quaternion.AngleAxis(-_earFlatWeight * foldAngle - backSweep, refFrame.TransformDirection(Vector3.right))
                                       * Quaternion.AngleAxis(rightTwist, refFrame.TransformDirection(Vector3.forward));
                earRight.rotation = rightFold * earRight.rotation;
            }
        }

        private void ApplyTail(bool aggressive, CatAnimationAction action, float time, float dt)
        {
            if (tailSegments == null || tailSegments.Length == 0)
                return;

            // Death: smoothly settle the tail into a neutral droop instead of freezing it mid-lash.
            _tailDeadWeight = Mathf.MoveTowards(_tailDeadWeight, action == CatAnimationAction.Dead ? 1f : 0f, dt * 3.5f);

            bool wild = action == CatAnimationAction.Flurry
                        || action == CatAnimationAction.Laser
                        || action == CatAnimationAction.BossWindup
                        || action == CatAnimationAction.BossCharge
                        || action == CatAnimationAction.KungFuHurricaneKick
                        || action == CatAnimationAction.Punch3
                        || action == CatAnimationAction.Hit;

            bool stream = action == CatAnimationAction.Run
                          || action == CatAnimationAction.WallRunLeft
                          || action == CatAnimationAction.WallRunRight
                          || action == CatAnimationAction.KungFuAirDiveKick
                          || action == CatAnimationAction.KungFuHurricaneKick
                          || action == CatAnimationAction.BellySlam
                          || action == CatAnimationAction.Dodge
                          || action == CatAnimationAction.BossCharge;

            bool proud = action == CatAnimationAction.Idle
                         || action == CatAnimationAction.KungFuParryStance;

            bool lash = aggressive
                        || action == CatAnimationAction.Laser
                        || action == CatAnimationAction.BossWindup
                        || action == CatAnimationAction.KungFuPalm
                        || action == CatAnimationAction.WallJump
                        || action == CatAnimationAction.DoubleJump;

            _tailLashWeight = Mathf.MoveTowards(_tailLashWeight, lash ? 1f : 0f, dt * 5f);
            _tailWildWeight = Mathf.MoveTowards(_tailWildWeight, wild ? 1f : 0f, dt * 7f);
            _tailStreamWeight = Mathf.MoveTowards(_tailStreamWeight, stream ? 1f : 0f, dt * 4.5f);
            _tailProudWeight = Mathf.MoveTowards(_tailProudWeight, proud ? 1f : 0f, dt * 3.5f);

            // Torso yaw drives a lagging counter-whip; body spin pushes the tail wide behind.
            // Clamp: an instant 180° turn can otherwise coil the whip right through the torso.
            float torsoYawDrive = _curTorsoEuler.y * 0.55f;
            float spinDrive = Mathf.Clamp(_bodySpinRate * 0.045f, -70f, 70f);
            float targetWhip = Mathf.Clamp(torsoYawDrive + spinDrive + _yawRate * 0.05f, -65f, 65f);
            _tailWhip = Mathf.Lerp(_tailWhip, targetWhip, 1f - Mathf.Exp(-12f * dt));

            float freq = Mathf.Lerp(2.3f, 11.5f, _tailLashWeight) + _tailWildWeight * 14f + _tailStreamWeight * 5f;
            float amp = Mathf.Lerp(10f, 26f, _tailLashWeight) + _tailWildWeight * 26f;

            // Integrate the wave phase rather than evaluating sin(time * freq): freq blends with the
            // action weights, and multiplying a growing time by a changing frequency would spin the
            // sine argument into violent high-frequency jitter the longer the game runs.
            _tailPhase += dt * freq;
            // The wild wave runs at 1.35x the sway frequency: integrate it too, otherwise its phase
            // (phase * 1.35) would drift against the sway and the two layers would beat against each other.
            _tailWavePhase += dt * freq * 1.35f;

            for (int i = 0; i < tailSegments.Length; i++)
            {
                Transform seg = tailSegments[i];
                if (seg == null) continue;

                int idx = Mathf.Min(i, TailCurlPitches.Length - 1);
                float curlPitch = TailCurlPitches[idx];
                float streamPitch = TailStreamPitches[idx];

                // Idle/parry curl proudly upward, Run/Dive stream sleekly back
                float pitch = curlPitch;
                pitch = Mathf.Lerp(pitch, streamPitch, _tailStreamWeight);
                pitch = Mathf.Lerp(pitch, curlPitch + 12f, _tailProudWeight);
                pitch += _tailWildWeight * Mathf.Sin(_tailWavePhase - i * 0.9f) * 10f;

                // Lag along the chain: each segment trails the one before it
                float lag = Mathf.Sin(_tailPhase - i * 0.72f);
                float sway = lag * amp * (0.45f + i * 0.18f);
                sway += _tailWhip * (0.35f + i * 0.22f);
                sway += _tailStreamWeight * Mathf.Sin(time * 3.1f - i * 0.4f) * 6f;

                // Dead: relax the whole chain into a limp, slightly drooping neutral pose.
                if (_tailDeadWeight > 0.001f)
                {
                    pitch = Mathf.Lerp(pitch, streamPitch - 6f, _tailDeadWeight);
                    sway = Mathf.Lerp(sway, 0f, _tailDeadWeight);
                }

                seg.localRotation = Quaternion.Euler(pitch, sway, 0f);
            }
        }
    }
}
