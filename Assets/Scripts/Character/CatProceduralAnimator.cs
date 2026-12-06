using System.Collections;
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

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EyeOpenId = Shader.PropertyToID("_EyeOpen");
        private static readonly int PupilId = Shader.PropertyToID("_Pupil");
        private static readonly int EmberId = Shader.PropertyToID("_Ember");
        private static readonly int CharId = Shader.PropertyToID("_Char");

        private Vector3 _bodyBasePos;
        private Quaternion _bodyBaseRot;
        private Vector3 _bodyBaseScale = Vector3.one;
        private Vector3 _hipsBasePos;
        private Vector3 _torsoBaseScale = Vector3.one;
        private Quaternion _jawBaseRot = Quaternion.identity;
        private Quaternion _earLBaseRot = Quaternion.identity;
        private Quaternion _earRBaseRot = Quaternion.identity;
        private Transform _headMeshRoot;

        // Locomotion & living motion state
        private float _moveSpeed;
        private float _gaitPhase;
        private float _smoothWalk;
        private bool _isGrounded = true;
        private bool _wasGrounded = true;
        private float _landingSquash;
        private float _animTime;
        private float _seed;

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

        // Action state machine
        private CatAnimationAction _currentOneShot = CatAnimationAction.Idle;
        private float _oneShotTimer;
        private float _oneShotDuration;
        private bool _hasOneShot;

        private CatAnimationAction _loopAction = CatAnimationAction.Idle;
        private bool _hasLoopAction;

        // Fur renderers (head SMR + all sculpted bipedal body parts sharing StrayGodHand/CatFur)
        private readonly List<Renderer> _furRenderers = new List<Renderer>();
        private MaterialPropertyBlock _furBlock;
        private readonly List<Renderer> _fallbackRenderers = new List<Renderer>();
        private readonly List<Color> _fallbackColors = new List<Color>();

        private bool _isFuryMode;
        private bool _isFlashingHit;
        private Coroutine _hitFlashCoroutine;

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
            if (head != null) _headMeshRoot = head.Find("Mesh_KittyHead");
        }

        private void CacheRenderers()
        {
            _furRenderers.Clear();
            _fallbackRenderers.Clear();
            _fallbackColors.Clear();
            _furBlock = new MaterialPropertyBlock();

            foreach (var rend in GetComponentsInChildren<Renderer>(true))
            {
                if (rend is LineRenderer || rend is ParticleSystemRenderer || rend is TrailRenderer)
                    continue;
                if (whiteFlagVisual != null && rend.transform.IsChildOf(whiteFlagVisual.transform)) continue;
                if (stunStarsVisual != null && rend.transform.IsChildOf(stunStarsVisual.transform)) continue;
                if (furyAuraVisual != null && rend.transform.IsChildOf(furyAuraVisual.transform)) continue;

                if (rend.sharedMaterial != null && rend.sharedMaterial.shader != null
                    && rend.sharedMaterial.shader.name == "StrayGodHand/CatFur")
                {
                    _furRenderers.Add(rend);
                }
                else
                {
                    _fallbackRenderers.Add(rend);
                    if (rend.sharedMaterial != null && rend.sharedMaterial.HasProperty("_BaseColor"))
                        _fallbackColors.Add(rend.sharedMaterial.GetColor("_BaseColor"));
                    else
                        _fallbackColors.Add(Color.white);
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

        public void ClearLoopAction()
        {
            _hasLoopAction = false;
            _loopAction = CatAnimationAction.Idle;
            if (stunStarsVisual != null) stunStarsVisual.SetActive(false);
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

        public void FlashHit()
        {
            if (!gameObject.activeInHierarchy) return;
            if (_hitFlashCoroutine != null) StopCoroutine(_hitFlashCoroutine);
            _hitFlashCoroutine = StartCoroutine(HitFlashRoutine());
        }

        private IEnumerator HitFlashRoutine()
        {
            _isFlashingHit = true;
            ApplySurfaceTint();
            yield return new WaitForSeconds(0.11f);
            _isFlashingHit = false;
            ApplySurfaceTint();
            _hitFlashCoroutine = null;
        }

        private void ApplySurfaceTint()
        {
            Color tint = Color.white;
            float ember = 0f;
            float scorch = 0f;

            if (_isFlashingHit)
            {
                tint = new Color(1.75f, 0.72f, 0.72f, 1f);
            }
            else if (_isFuryMode)
            {
                tint = new Color(1.28f, 0.58f, 0.44f, 1f);
                ember = 0.90f;
                scorch = 0.25f;
            }

            for (int i = 0; i < _furRenderers.Count; i++)
            {
                Renderer r = _furRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_furBlock);
                _furBlock.SetColor(BaseColorId, tint);
                _furBlock.SetFloat(EmberId, ember);
                _furBlock.SetFloat(CharId, scorch);
                r.SetPropertyBlock(_furBlock);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _animTime += dt;

            if (_landingSquash > 0f)
                _landingSquash = Mathf.MoveTowards(_landingSquash, 0f, dt * 5.5f);

            float curYaw = transform.eulerAngles.y;
            float yawRate = dt > 0.0001f ? Mathf.DeltaAngle(_prevYaw, curYaw) / dt : 0f;
            _prevYaw = curYaw;
            float targetBank = Mathf.Clamp(-yawRate * 0.04f * _moveSpeed, -11f, 11f);
            _bankRoll = Mathf.Lerp(_bankRoll, targetBank, 1f - Mathf.Exp(-10f * dt));

            if (_hasOneShot)
            {
                _oneShotTimer -= dt;
                if (_oneShotTimer <= 0f) _hasOneShot = false;
            }

            CatAnimationAction active = GetActiveAction(out _);

            float targetWalk = (active == CatAnimationAction.Run || active == CatAnimationAction.BossCharge)
                ? (active == CatAnimationAction.BossCharge ? 1.25f : Mathf.Clamp01(_moveSpeed))
                : 0f;
            _smoothWalk = Mathf.Lerp(_smoothWalk, targetWalk, 1f - Mathf.Exp(-12f * dt));

            if (_smoothWalk > 0.02f)
            {
                float freq = active == CatAnimationAction.BossCharge
                    ? (_isFuryMode ? 14.0f : 11.5f)
                    : Mathf.Lerp(6.5f, 11.0f, _moveSpeed) * (_isFuryMode ? 1.22f : 1f);
                _gaitPhase += dt * freq;
            }

            UpdateCatEyes(active, dt);
        }

        private void UpdateCatEyes(CatAnimationAction active, float dt)
        {
            if (_furRenderers.Count == 0 || _furBlock == null) return;

            float targetOpen = 1f;
            float targetPupil = 0.34f;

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
                     || active == CatAnimationAction.KungFuPalm)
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
            }

            for (int i = 0; i < _furRenderers.Count; i++)
            {
                Renderer r = _furRenderers[i];
                if (r == null || !(r is SkinnedMeshRenderer)) continue;
                r.GetPropertyBlock(_furBlock);
                _furBlock.SetFloat(EyeOpenId, targetOpen);
                _furBlock.SetFloat(PupilId, targetPupil);
                r.SetPropertyBlock(_furBlock);
            }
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

        private static float StrikeEnvelope(float t, float windEnd = 0.24f, float peakAt = 0.48f)
        {
            if (t < windEnd)
            {
                float u = t / Mathf.Max(0.01f, windEnd);
                return -Mathf.Sin(u * Mathf.PI) * 0.45f;
            }
            if (t < peakAt)
            {
                float u = (t - windEnd) / Mathf.Max(0.01f, peakAt - windEnd);
                return Mathf.Sin(u * Mathf.PI * 0.5f);
            }
            float r = (t - peakAt) / Mathf.Max(0.01f, 1f - peakAt);
            return Mathf.Cos(r * Mathf.PI * 0.5f);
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

            switch (action)
            {
                case CatAnimationAction.Idle:
                {
                    float sway = Mathf.Sin(time * 2.0f);
                    float breath = Mathf.Sin(time * 3.2f);
                    float glance = Mathf.Sin(time * 0.8f) * 10f;

                    hipsOffset.y = breath * 0.012f;
                    torsoEuler = new Vector3(breath * 2.0f, sway * 2.5f, sway * 1.8f);
                    headEuler = new Vector3(-breath * 1.5f, glance, -sway * 1.5f);

                    armLEuler += new Vector3(breath * 4f, 0f, -breath * 2.5f);
                    armREuler += new Vector3(breath * 4f, 0f, breath * 2.5f);
                    forearmLPitch -= breath * 3f;
                    forearmRPitch -= breath * 3f;
                    break;
                }

                case CatAnimationAction.Run:
                {
                    float stride = Mathf.Clamp01(_moveSpeed);
                    float s = Mathf.Sin(_gaitPhase);
                    float c = Mathf.Cos(_gaitPhase);
                    float liftL = Mathf.Max(0f, c);
                    float liftR = Mathf.Max(0f, -c);

                    // Crisp 10 deg athletic sprint lean + joyful bouncy bipedal stride!
                    hipsOffset.y = Mathf.Abs(c) * 0.055f * stride;
                    bodyEuler.z = _bankRoll + s * 3.5f * stride;
                    torsoEuler = new Vector3(10f * stride, -s * 12f * stride, -s * 3.5f * stride);
                    headEuler = new Vector3(-8f * stride, s * 10f * stride, 0f);

                    // Clean bipedal legs: left swings forward (-pitch) while right pushes back (+pitch), knee bends (+pitch) on lift!
                    legLEuler = new Vector3(-s * 38f * stride, 0f, -3f);
                    shinLPitch = liftL * 54f * stride + Mathf.Max(0f, s) * 12f * stride;

                    legREuler = new Vector3(s * 38f * stride, 0f, 3f);
                    shinRPitch = liftR * 54f * stride + Mathf.Max(0f, -s) * 12f * stride;

                    // Opposite swinging bent arms!
                    armLEuler = new Vector3(s * 42f * stride - 6f * stride, 0f, -18f);
                    forearmLPitch = -48f * stride - Mathf.Max(0f, -s) * 28f * stride;

                    armREuler = new Vector3(-s * 42f * stride - 6f * stride, 0f, 18f);
                    forearmRPitch = -48f * stride - Mathf.Max(0f, s) * 28f * stride;
                    break;
                }

                case CatAnimationAction.Jump:
                {
                    hipsOffset.y = 0.08f;
                    torsoEuler = new Vector3(6f, 0f, 0f);
                    targetSquash = new Vector3(0.94f, 1.08f, 0.96f);

                    armLEuler = new Vector3(-48f, 0f, -42f);
                    forearmLPitch = -45f;
                    armREuler = new Vector3(-48f, 0f, 42f);
                    forearmRPitch = -45f;

                    legLEuler = new Vector3(-34f, 0f, -6f);
                    shinLPitch = 58f;
                    legREuler = new Vector3(-24f, 0f, 6f);
                    shinRPitch = 48f;
                    break;
                }

                case CatAnimationAction.Dodge:
                {
                    float arc = Mathf.Sin(t * Mathf.PI);
                    hipsOffset.y = -0.09f * arc;
                    bodyEuler = new Vector3(18f * arc, 0f, 14f * arc);
                    torsoEuler = new Vector3(14f * arc, 0f, 0f);
                    headEuler = new Vector3(-22f * arc, 0f, 0f);
                    targetSquash = new Vector3(0.92f, 0.90f, 1.14f);

                    armLEuler = new Vector3(36f * arc, 0f, -28f);
                    armREuler = new Vector3(36f * arc, 0f, 28f);
                    forearmLPitch = -40f * arc;
                    forearmRPitch = -40f * arc;

                    legLEuler = new Vector3(-32f * arc, 0f, -6f);
                    shinLPitch = 48f * arc;
                    legREuler = new Vector3(28f * arc, 0f, 6f);
                    shinRPitch = 30f * arc;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.Punch1:
                {
                    // Standing Right-Paw Boxing Hook!
                    float stance = Mathf.Sin(t * Mathf.PI);
                    float strike = StrikeEnvelope(t, 0.22f, 0.46f);

                    hipsOffset.y = -0.05f * stance;
                    bodyOffset.z = 0.14f * Mathf.Max(0f, strike);
                    torsoEuler = new Vector3(10f * stance, -36f * strike, 7f * strike);
                    headEuler = new Vector3(-6f * stance, 32f * strike, -5f * strike);
                    targetSquash = new Vector3(1f + 0.05f * stance, 1f - 0.04f * stance, 1f + 0.05f * Mathf.Max(0f, strike));

                    // Wide planted boxer legs
                    legLEuler = new Vector3(-22f * stance, 0f, -8f * stance);
                    shinLPitch = 28f * stance;
                    legREuler = new Vector3(18f * stance, 0f, 8f * stance);
                    shinRPitch = 22f * stance;

                    // Right paw winds back then whips straight across!
                    armREuler = new Vector3(-28f * stance - 76f * strike, -36f * strike, 26f + 22f * stance);
                    forearmRPitch = strike > 0f ? -12f : -88f * stance;

                    // Left paw tight chin guard
                    armLEuler = new Vector3(-42f * stance, 14f * stance, -20f);
                    forearmLPitch = -96f * stance;

                    jawOpen = 24f * Mathf.Max(0f, strike);
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Punch2:
                {
                    // Standing Left-Paw Cross Hook!
                    float stance = Mathf.Sin(t * Mathf.PI);
                    float strike = StrikeEnvelope(t, 0.20f, 0.45f);

                    hipsOffset.y = -0.05f * stance;
                    bodyOffset.z = 0.16f * Mathf.Max(0f, strike);
                    torsoEuler = new Vector3(12f * stance, 38f * strike, -8f * strike);
                    headEuler = new Vector3(-6f * stance, -34f * strike, 6f * strike);
                    targetSquash = new Vector3(1f + 0.05f * stance, 1f - 0.04f * stance, 1f + 0.05f * Mathf.Max(0f, strike));

                    legREuler = new Vector3(-22f * stance, 0f, 8f * stance);
                    shinRPitch = 28f * stance;
                    legLEuler = new Vector3(18f * stance, 0f, -8f * stance);
                    shinLPitch = 22f * stance;

                    armLEuler = new Vector3(-28f * stance - 78f * strike, 38f * strike, -26f - 22f * stance);
                    forearmLPitch = strike > 0f ? -12f : -88f * stance;

                    armREuler = new Vector3(-42f * stance, -14f * stance, 20f);
                    forearmRPitch = -96f * stance;

                    jawOpen = 26f * Mathf.Max(0f, strike);
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Punch3:
                {
                    // Leaping Double-Paw Overhead Hammer SLAM Finisher!
                    float leap = Mathf.Sin(t * Mathf.PI);
                    float slam = StrikeEnvelope(t, 0.30f, 0.58f);

                    hipsOffset.y = 0.28f * leap;
                    bodyOffset.z = 0.18f * Mathf.Max(0f, slam);
                    torsoEuler = new Vector3(slam < 0f ? -14f * leap : Mathf.Lerp(-14f, 34f, slam), 0f, 0f);
                    headEuler = new Vector3(slam < 0f ? 10f * leap : -18f * slam, 0f, 0f);
                    targetSquash = slam > 0.62f
                        ? new Vector3(1.14f, 0.85f, 1.10f)
                        : new Vector3(0.93f, 1.10f, 0.96f);

                    float armPitch = slam < 0f ? -160f * leap : Mathf.Lerp(-160f, -32f, slam);
                    armLEuler = new Vector3(armPitch, 0f, -24f * leap);
                    armREuler = new Vector3(armPitch, 0f, 24f * leap);
                    forearmLPitch = slam > 0f ? -14f : -36f * leap;
                    forearmRPitch = slam > 0f ? -14f : -36f * leap;

                    legLEuler = new Vector3(-26f * leap, 0f, -8f);
                    shinLPitch = 52f * leap;
                    legREuler = new Vector3(-26f * leap, 0f, 8f);
                    shinRPitch = 52f * leap;

                    jawOpen = 36f * leap;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Flurry:
                {
                    // Q: 냥냥난무 — Standing rapid cartoon boxing barrage!
                    float rapid = Mathf.Sin(_animTime * 48f);
                    float lPunch = Mathf.Max(0f, rapid);
                    float rPunch = Mathf.Max(0f, -rapid);

                    hipsOffset.y = -0.07f + Mathf.Abs(rapid) * 0.025f;
                    bodyOffset.z = 0.10f;
                    torsoEuler = new Vector3(14f, rapid * 28f, rapid * 6f);
                    headEuler = new Vector3(-10f, -rapid * 22f, -rapid * 4f);

                    legLEuler = new Vector3(-20f, 0f, -12f);
                    shinLPitch = 36f;
                    legREuler = new Vector3(-20f, 0f, 12f);
                    shinRPitch = 36f;

                    armLEuler = new Vector3(-34f - lPunch * 72f, lPunch * 28f, -22f - lPunch * 10f);
                    forearmLPitch = -84f + lPunch * 72f;

                    armREuler = new Vector3(-34f - rPunch * 72f, -rPunch * 28f, 22f + rPunch * 10f);
                    forearmRPitch = -84f + rPunch * 72f;

                    jawOpen = 34f;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Laser:
                {
                    // E: 레이저 하악질 — Wide-legged beam roar!
                    float tremor = Mathf.Sin(_animTime * 58f) * 2.5f;
                    hipsOffset.y = -0.05f;
                    bodyOffset.z = -0.06f;
                    torsoEuler = new Vector3(-10f + tremor * 0.4f, tremor * 0.6f, 0f);
                    headEuler = new Vector3(8f + tremor, 0f, 0f);
                    targetSquash = new Vector3(1.07f, 1.03f, 0.96f);

                    armLEuler = new Vector3(24f, 0f, -52f);
                    forearmLPitch = -28f;
                    armREuler = new Vector3(24f, 0f, 52f);
                    forearmRPitch = -28f;

                    legLEuler = new Vector3(-16f, 0f, -14f);
                    shinLPitch = 28f;
                    legREuler = new Vector3(-16f, 0f, 14f);
                    shinRPitch = 28f;

                    jawOpen = 56f + Mathf.Sin(_animTime * 42f) * 6f;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.BellySlam:
                {
                    // R: 배치기 — Mid-air puffed-belly sumo torpedo bump!
                    hipsOffset.y = 0.24f;
                    bodyOffset.z = 0.16f;
                    bodyEuler = new Vector3(-24f, 0f, Mathf.Sin(_animTime * 22f) * 6f);
                    torsoEuler = new Vector3(-14f, 0f, 0f);
                    headEuler = new Vector3(22f, 0f, 0f);
                    targetSquash = new Vector3(1.20f, 0.94f, 1.18f);

                    armLEuler = new Vector3(20f, 0f, -68f);
                    armREuler = new Vector3(20f, 0f, 68f);
                    forearmLPitch = -20f;
                    forearmRPitch = -20f;

                    legLEuler = new Vector3(22f, 0f, -16f);
                    shinLPitch = 28f;
                    legREuler = new Vector3(22f, 0f, 16f);
                    shinRPitch = 28f;

                    jawOpen = 38f;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.Hit:
                {
                    float recoil = Mathf.Sin(t * Mathf.PI);
                    bodyOffset.z = -0.14f * recoil;
                    torsoEuler = new Vector3(-24f * recoil, 0f, 16f * recoil);
                    headEuler = new Vector3(-18f * recoil, 0f, 10f * recoil);
                    targetSquash = new Vector3(1.10f, 0.90f, 0.94f);

                    armLEuler = new Vector3(-36f * recoil, 0f, -44f * recoil);
                    armREuler = new Vector3(-36f * recoil, 0f, 44f * recoil);
                    jawOpen = 30f * recoil;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.Stunned:
                {
                    float wobble = Mathf.Sin(_animTime * 7.5f);
                    hipsOffset.y = -0.05f;
                    torsoEuler = new Vector3(16f, wobble * 12f, wobble * 14f);
                    headEuler = new Vector3(18f, Mathf.Sin(_animTime * 10.5f) * 28f, wobble * 12f);

                    armLEuler = new Vector3(10f + wobble * 14f, 0f, -20f);
                    armREuler = new Vector3(10f - wobble * 14f, 0f, 20f);
                    forearmLPitch = -10f;
                    forearmRPitch = -10f;
                    jawOpen = 14f;
                    break;
                }

                case CatAnimationAction.BossWindup:
                {
                    float tremor = Mathf.Sin(_animTime * 36f) * 3.5f;
                    hipsOffset.y = -0.06f;
                    torsoEuler = new Vector3(-12f, -34f + tremor, 8f);
                    headEuler = new Vector3(6f, 28f, -6f);
                    targetSquash = new Vector3(1.10f, 1.06f, 1.04f);

                    armREuler = new Vector3(-148f, 20f, 38f);
                    forearmRPitch = -42f;
                    armLEuler = new Vector3(-42f, -15f, -30f);
                    forearmLPitch = -72f;

                    legLEuler = new Vector3(-18f, 0f, -12f);
                    shinLPitch = 30f;
                    legREuler = new Vector3(14f, 0f, 12f);
                    shinRPitch = 24f;

                    jawOpen = 50f;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.BossCharge:
                {
                    float s = Mathf.Sin(_gaitPhase);
                    float c = Mathf.Cos(_gaitPhase);
                    float liftL = Mathf.Max(0f, c);
                    float liftR = Mathf.Max(0f, -c);

                    hipsOffset.y = Mathf.Abs(c) * 0.08f;
                    torsoEuler = new Vector3(18f, -s * 16f, s * 6f);
                    headEuler = new Vector3(-14f, s * 12f, 0f);
                    targetSquash = new Vector3(1.10f, 0.94f, 1.08f);

                    legLEuler = new Vector3(-s * 44f, 0f, -8f);
                    shinLPitch = liftL * 58f;
                    legREuler = new Vector3(s * 44f, 0f, 8f);
                    shinRPitch = liftR * 58f;

                    armLEuler = new Vector3(-28f + s * 32f, 0f, -46f);
                    forearmLPitch = -58f;
                    armREuler = new Vector3(-28f - s * 32f, 0f, 46f);
                    forearmRPitch = -58f;

                    jawOpen = 44f;
                    aggressive = true;
                    break;
                }

                case CatAnimationAction.Surrender:
                {
                    // Belly-up comedic surrender with paws curled in the air!
                    bodyOffset = new Vector3(0f, 0.24f, 0f);
                    bodyEuler = new Vector3(-86f, 0f, 0f);
                    armLEuler = new Vector3(-55f, 0f, -40f);
                    forearmLPitch = -75f;
                    armREuler = new Vector3(-55f, 0f, 40f);
                    forearmRPitch = -75f;
                    legLEuler = new Vector3(-35f, 0f, -20f);
                    shinLPitch = 65f;
                    legREuler = new Vector3(-35f, 0f, 20f);
                    shinRPitch = 65f;
                    headEuler = new Vector3(32f, 0f, 0f);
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
                    break;
                }

                case CatAnimationAction.KungFuSpinKick:
                {
                    // 360° 선풍각 돌려차기 — crisp spinning roundhouse kick!
                    float arc = Mathf.Sin(t * Mathf.PI);
                    float kick = StrikeEnvelope(t, 0.20f, 0.50f);
                    float spin = Mathf.SmoothStep(0f, 360f, t);

                    hipsOffset.y = 0.10f * arc;
                    bodyOffset.z = 0.12f * Mathf.Max(0f, kick);
                    bodyEuler = new Vector3(-10f * arc, spin, -18f * arc);
                    torsoEuler = new Vector3(-14f * arc, 12f * kick, -16f * arc);
                    headEuler = new Vector3(8f * arc, -18f * arc, 10f * arc);

                    // Right leg whips out high and straight horizontally
                    legREuler = new Vector3(-86f * Mathf.Max(0f, kick) - 24f * arc, 16f * arc, 34f * arc);
                    shinRPitch = Mathf.Lerp(56f, 6f, Mathf.Max(0f, kick));

                    // Left leg pivots cleanly under the spin
                    legLEuler = new Vector3(10f * arc, 0f, -10f);
                    shinLPitch = 24f * arc;

                    // Kung Fu balance guard: left arm tucked across chest, right arm swept back for torque
                    armLEuler = new Vector3(-64f * arc, 32f * arc, -44f);
                    forearmLPitch = -102f * arc - 14f;
                    armREuler = new Vector3(34f * arc + 6f, -28f * arc, 44f);
                    forearmRPitch = -22f - 24f * arc;

                    jawOpen = 28f * Mathf.Max(0f, kick);
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuPalm:
                {
                    // 마보 촌경 발경장 — deep Horse Stance then explosive palm thrust!
                    float stance = Mathf.Sin(t * Mathf.PI);
                    float strike = StrikeEnvelope(t, 0.28f, 0.54f);
                    float thrust = Mathf.Max(0f, strike);

                    hipsOffset.y = -0.14f * stance;
                    bodyOffset.z = 0.24f * thrust;
                    torsoEuler = new Vector3(12f * stance, strike < 0f ? 32f * stance : -42f * thrust, 6f * thrust);
                    headEuler = new Vector3(-8f * stance, strike < 0f ? -26f * stance : 36f * thrust, 0f);
                    targetSquash = thrust > 0.45f
                        ? new Vector3(1.12f, 0.88f, 1.14f)
                        : new Vector3(1.06f, 0.94f, 1.0f);

                    // Wide planted Horse Stance (馬步) legs
                    legLEuler = new Vector3(-34f * stance, -18f * stance, -24f * stance);
                    shinLPitch = 58f * stance;
                    legREuler = new Vector3(-34f * stance, 18f * stance, 24f * stance);
                    shinRPitch = 58f * stance;

                    // Right palm winds tight to the hip then shoots straight forward
                    armREuler = strike < 0f
                        ? new Vector3(36f * stance, 18f * stance, 24f)
                        : new Vector3(-92f * thrust, -14f * thrust, 10f);
                    forearmRPitch = strike < 0f ? -108f * stance : -6f;

                    // Left arm guards forward during windup, then chambers sharply to the hip (hikite)
                    armLEuler = strike < 0f
                        ? new Vector3(-52f * stance, 0f, -22f)
                        : new Vector3(44f * thrust, -12f * thrust, -26f);
                    forearmLPitch = strike < 0f ? -84f * stance : -112f;

                    jawOpen = 40f * thrust;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuCraneKick:
                {
                    // 학권 도약 이단 비각 — iconic flying crane side kick!
                    float leap = Mathf.Sin(t * Mathf.PI);
                    float kick = StrikeEnvelope(t, 0.24f, 0.52f);
                    float ext = Mathf.Max(0f, kick);

                    hipsOffset.y = 0.34f * leap;
                    bodyOffset.z = 0.22f * ext;
                    bodyEuler = new Vector3(-12f * leap, -52f * ext, 18f * ext);
                    torsoEuler = new Vector3(-10f * leap, 18f * ext, -14f * ext);
                    headEuler = new Vector3(6f * leap, 34f * ext, -8f * ext);
                    targetSquash = new Vector3(0.94f, 1.08f, 1.06f);

                    // Arms spread wide like Crane wings
                    armLEuler = new Vector3(-26f * leap, 0f, -86f * leap);
                    forearmLPitch = -24f * leap;
                    armREuler = new Vector3(-26f * leap, 0f, 86f * leap);
                    forearmRPitch = -24f * leap;

                    // Right leg shoots straight out, left leg tucks tight underneath
                    legREuler = new Vector3(-88f * ext - 20f * leap, 0f, 20f * ext);
                    shinRPitch = Mathf.Lerp(68f, 6f, ext);
                    legLEuler = new Vector3(-56f * leap, 0f, -12f);
                    shinLPitch = 98f * leap;

                    jawOpen = 32f * ext;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuSweepKick:
                {
                    // 지당권 하단 360도 쓸어차기 — super low crouching dragon sweep!
                    float low = Mathf.Sin(t * Mathf.PI);
                    float spin = Mathf.SmoothStep(0f, -360f, t);

                    hipsOffset.y = -0.26f * low;
                    bodyEuler = new Vector3(26f * low, spin, 16f * low);
                    torsoEuler = new Vector3(22f * low, -16f * low, 10f * low);
                    headEuler = new Vector3(-28f * low, 14f * low, -10f * low);
                    targetSquash = new Vector3(1.12f, 0.84f, 1.08f);

                    // Left hand braces near the ground, right arm out for balance
                    armLEuler = new Vector3(-48f * low, 0f, -36f);
                    forearmLPitch = -12f;
                    armREuler = new Vector3(-24f * low, 0f, 74f * low);
                    forearmRPitch = -32f;

                    // Left leg deeply crouched, right leg extended low sweeping the floor
                    legLEuler = new Vector3(-58f * low, 0f, -16f);
                    shinLPitch = 104f * low;
                    legREuler = new Vector3(-68f * low, 16f * low, 56f * low);
                    shinRPitch = 6f;

                    jawOpen = 24f * low;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuAirDiveKick:
                {
                    // 천강 공중 급강하 발차기 — dynamic 45° diagonal aerial dive kick!
                    float pulse = Mathf.Sin(_animTime * 28f);

                    hipsOffset.y = 0.08f;
                    bodyEuler = new Vector3(36f, -24f, 12f + pulse * 2f);
                    torsoEuler = new Vector3(14f, 12f, -8f);
                    headEuler = new Vector3(-30f, 16f, 0f);
                    targetSquash = new Vector3(0.90f, 1.14f, 0.96f);

                    // Arms swept back aerodynamically
                    armLEuler = new Vector3(50f, 0f, -46f);
                    forearmLPitch = -20f;
                    armREuler = new Vector3(50f, 0f, 46f);
                    forearmRPitch = -20f;

                    // Right leg thrusts straight down-forward, left knee tucks tight
                    legREuler = new Vector3(-58f, 0f, 6f);
                    shinRPitch = 5f;
                    legLEuler = new Vector3(-66f, 0f, -12f);
                    shinLPitch = 96f;

                    jawOpen = 36f;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }

                case CatAnimationAction.KungFuParryStance:
                {
                    // 태극·학권 외다리 반격 자세 — serene yet tense Crane / Tai Chi one-legged deflection stance
                    float flow = Mathf.Sin(_animTime * 5.5f);

                    hipsOffset.y = -0.05f + flow * 0.015f;
                    bodyEuler = new Vector3(0f, -24f, flow * 3f);
                    torsoEuler = new Vector3(-6f, -16f + flow * 4f, flow * 3f);
                    headEuler = new Vector3(4f, 34f, -flow * 2f);

                    // Left leg grounded firmly, right knee lifted high in Crane stance
                    legLEuler = new Vector3(-14f, 0f, -10f);
                    shinLPitch = 26f;
                    legREuler = new Vector3(-64f, 0f, 18f);
                    shinRPitch = 90f;

                    // Left arm sweeps overhead in a Tai Chi arc, right palm poised before the chest
                    armLEuler = new Vector3(-118f + flow * 8f, 18f, -38f);
                    forearmLPitch = -58f;
                    armREuler = new Vector3(-64f - flow * 6f, -26f, 16f);
                    forearmRPitch = -48f;

                    jawOpen = 4f;
                    aggressive = true;
                    smoothRoot = true;
                    break;
                }

                case CatAnimationAction.KungFuHurricaneKick:
                {
                    // 소림 용권 선풍각 연속 회전 발차기 — continuous high-speed Shaolin tornado kick!
                    float spinYaw = (_animTime * 1080f) % 360f;
                    float bob = Mathf.Sin(_animTime * 18f);

                    hipsOffset.y = 0.24f + bob * 0.05f;
                    bodyEuler = new Vector3(-8f, spinYaw, 14f);
                    torsoEuler = new Vector3(-10f, 18f, -12f);
                    headEuler = new Vector3(8f, -12f, 0f);
                    targetSquash = new Vector3(1.06f, 0.96f, 1.06f);

                    // Right leg extended horizontally at full 88°, left leg bent tight midair
                    legREuler = new Vector3(-88f, 0f, 30f);
                    shinRPitch = 8f;
                    legLEuler = new Vector3(-44f, 0f, -14f);
                    shinLPitch = 80f;

                    // Arms held in a tight spinning martial guard
                    armLEuler = new Vector3(-36f, 24f, -52f);
                    forearmLPitch = -72f;
                    armREuler = new Vector3(-36f, -24f, 52f);
                    forearmRPitch = -72f;

                    jawOpen = 34f;
                    aggressive = true;
                    smoothRoot = false;
                    break;
                }
            }

            // Landing squash-and-stretch
            if (_landingSquash > 0.001f)
            {
                float sq = Mathf.Sin(_landingSquash * Mathf.PI) * 0.15f;
                targetSquash = new Vector3(targetSquash.x + sq, targetSquash.y - sq * 1.15f, targetSquash.z + sq * 0.7f);
            }

            float lerpRate = smoothRoot ? 1f - Mathf.Exp(-14f * dt) : 1f - Mathf.Exp(-30f * dt);
            _curBodyOffset = Vector3.Lerp(_curBodyOffset, bodyOffset, lerpRate);
            _curSquash = Vector3.Lerp(_curSquash, targetSquash, 1f - Mathf.Exp(-18f * dt));

            bool spinning = action == CatAnimationAction.KungFuSpinKick
                            || action == CatAnimationAction.KungFuSweepKick
                            || action == CatAnimationAction.KungFuHurricaneKick;

            if (spinning)
            {
                // Assign spin yaw directly: Vector3.Lerp would take the numeric short path
                // (e.g. 359 -> 0) and visibly snap the body backward across the 360° wrap.
                _curBodyEuler.x = Mathf.Lerp(_curBodyEuler.x, bodyEuler.x, lerpRate);
                _curBodyEuler.y = bodyEuler.y;
                _curBodyEuler.z = Mathf.Lerp(_curBodyEuler.z, bodyEuler.z, lerpRate);
            }
            else
            {
                // LerpAngle for yaw so leaving a spin (where yaw rests at ±360) never unwinds backward.
                _curBodyEuler.x = Mathf.Lerp(_curBodyEuler.x, bodyEuler.x, lerpRate);
                _curBodyEuler.y = Mathf.LerpAngle(_curBodyEuler.y, bodyEuler.y, lerpRate);
                _curBodyEuler.z = Mathf.Lerp(_curBodyEuler.z, bodyEuler.z, lerpRate);
            }

            if (bodyRoot != null)
            {
                bodyRoot.localPosition = _bodyBasePos + _curBodyOffset;
                bodyRoot.localRotation = _bodyBaseRot * Quaternion.Euler(_curBodyEuler);
                bodyRoot.localScale = Vector3.Scale(_bodyBaseScale, _curSquash);
            }

            if (hips != null)
                hips.localPosition = _hipsBasePos + hipsOffset;

            if (torso != null)
            {
                torso.localRotation = Quaternion.Euler(torsoEuler);
                float breathRate = aggressive ? 6.5f : 3.0f;
                float breathAmp = aggressive ? 0.032f : 0.018f;
                float b = 1f + Mathf.Sin(time * breathRate) * breathAmp;
                torso.localScale = new Vector3(_torsoBaseScale.x * b, _torsoBaseScale.y, _torsoBaseScale.z * b);
            }

            if (head != null) head.localRotation = Quaternion.Euler(headEuler);
            if (leftArm != null) leftArm.localRotation = Quaternion.Euler(armLEuler);
            if (leftForearm != null) leftForearm.localRotation = Quaternion.Euler(forearmLPitch, 0f, 0f);
            if (rightArm != null) rightArm.localRotation = Quaternion.Euler(armREuler);
            if (rightForearm != null) rightForearm.localRotation = Quaternion.Euler(forearmRPitch, 0f, 0f);

            if (leftLeg != null) leftLeg.localRotation = Quaternion.Euler(legLEuler);
            if (leftShin != null) leftShin.localRotation = Quaternion.Euler(shinLPitch, 0f, 0f);
            if (rightLeg != null) rightLeg.localRotation = Quaternion.Euler(legREuler);
            if (rightShin != null) rightShin.localRotation = Quaternion.Euler(shinRPitch, 0f, 0f);

            // Apply skinned Kitty_001 facial bones (jaw & ears) in head mesh space
            ApplyFacialBones(jawOpen, aggressive, action, dt);

            // Apply 5-segment fluid tail wave!
            ApplyTail(aggressive, action, time, dt);
        }

        private void ApplyFacialBones(float jawOpen, bool aggressive, CatAnimationAction action, float dt)
        {
            Transform refFrame = _headMeshRoot != null ? _headMeshRoot : head;
            if (refFrame == null) return;

            if (jaw != null)
            {
                jaw.localRotation = _jawBaseRot;
                if (jawOpen > 0.01f)
                    jaw.rotation = Quaternion.AngleAxis(jawOpen, refFrame.TransformDirection(Vector3.right)) * jaw.rotation;
            }

            bool flat = aggressive || action == CatAnimationAction.Hit || action == CatAnimationAction.Stunned;
            _earFlatWeight = Mathf.MoveTowards(_earFlatWeight, flat ? 1f : 0f, dt * 8f);

            float twitch = 0f;
            if (!flat && action != CatAnimationAction.Dead && action != CatAnimationAction.Surrender)
            {
                _earTwitchTimer -= dt;
                if (_earTwitchTimer <= 0f)
                {
                    _earTwitchTimer = Random.Range(2.4f, 6.2f);
                    _earTwitchElapsed = 0f;
                    _earTwitchSide = Random.value < 0.5f ? 0 : 1;
                }
                _earTwitchElapsed += dt;
                if (_earTwitchElapsed < 0.16f)
                    twitch = Mathf.Sin(_earTwitchElapsed / 0.16f * Mathf.PI) * 24f;
            }

            if (earLeft != null)
            {
                earLeft.localRotation = _earLBaseRot;
                earLeft.rotation = Quaternion.AngleAxis(_earFlatWeight * 38f + (_earTwitchSide == 0 ? twitch : 0f), refFrame.TransformDirection(Vector3.forward)) * earLeft.rotation;
                earLeft.rotation = Quaternion.AngleAxis(-_earFlatWeight * 38f, refFrame.TransformDirection(Vector3.right)) * earLeft.rotation;
            }
            if (earRight != null)
            {
                earRight.localRotation = _earRBaseRot;
                earRight.rotation = Quaternion.AngleAxis(-_earFlatWeight * 38f - (_earTwitchSide == 1 ? twitch : 0f), refFrame.TransformDirection(Vector3.forward)) * earRight.rotation;
                earRight.rotation = Quaternion.AngleAxis(-_earFlatWeight * 38f, refFrame.TransformDirection(Vector3.right)) * earRight.rotation;
            }
        }

        private void ApplyTail(bool aggressive, CatAnimationAction action, float time, float dt)
        {
            if (tailSegments == null || tailSegments.Length == 0 || action == CatAnimationAction.Dead)
                return;

            bool lash = aggressive
                        || action == CatAnimationAction.Laser
                        || action == CatAnimationAction.BossWindup
                        || action == CatAnimationAction.KungFuHurricaneKick
                        || action == CatAnimationAction.KungFuParryStance
                        || action == CatAnimationAction.KungFuPalm;
            _tailLashWeight = Mathf.MoveTowards(_tailLashWeight, lash ? 1f : 0f, dt * 5f);

            float freq = Mathf.Lerp(2.3f, 9.5f, _tailLashWeight);
            float amp = Mathf.Lerp(10f, 26f, _tailLashWeight);

            for (int i = 0; i < tailSegments.Length; i++)
            {
                Transform seg = tailSegments[i];
                if (seg == null) continue;
                float sway = Mathf.Sin(time * freq - i * 0.65f) * amp * (0.45f + i * 0.18f);
                // Graceful upward cat-tail S-curve behind upright hips!
                float pitch = i == 0 ? 18f : (i == 1 ? 16f : (i == 2 ? 12f : (i == 3 ? 6f : -4f)));
                seg.localRotation = Quaternion.Euler(pitch, sway, 0f);
            }
        }
    }
}
