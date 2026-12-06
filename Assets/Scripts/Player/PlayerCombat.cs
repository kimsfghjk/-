using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Nyangrak
{
    [RequireComponent(typeof(PlayerController))]
    public class PlayerCombat : MonoBehaviour
    {
        [Header("Basic Attack (냥냥펀치)")]
        [SerializeField] private float basePunchDamage = 18f;
        [SerializeField] private float basePunchRange = 2.2f;
        [SerializeField] private float pollockDamageMult = 1.5f;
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

        [Header("Combo & Buffs")]
        [SerializeField] private float comboDecayDuration = 3.6f;
        [SerializeField] private float punchInputBufferWindow = 0.22f;
        [SerializeField] private float counterBuffDuration = 2.8f;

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
        public float MaxFGauge => 100f;
        public bool IsFReady => FGauge >= 100f;
        public bool HasPollockWeapon { get; private set; }

        // ---- HUD가 읽는 실시간 콤보/버프 상태 ----
        public int ComboCount { get; private set; }
        public float ComboTimerNormalized => _comboDecayTimer > 0f
            ? Mathf.Clamp01(_comboDecayTimer / Mathf.Max(0.01f, comboDecayDuration))
            : 0f;
        public bool HasCounterBuff => _counterBuffTimer > 0f;
        public float PerfectDodgeBannerTimer { get; private set; }

        private PlayerController _player;
        private CatProceduralAnimator _animator;
        private LineRenderer _laserLine;
        private LineRenderer _laserCoreLine;

        private float _attackTimer;
        private int _comboIndex;
        private float _comboResetTimer;
        private bool _isExecutingSkill;
        private Coroutine _hitStopCoroutine;

        private float _comboDecayTimer;
        private float _bufferedPunchTimer;
        private float _counterBuffTimer;
        private bool _parryCounterTriggered;
        private Coroutine _parryStanceCoroutine;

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
        }

        private void OnDestroy()
        {
            if (_player != null) _player.OnPerfectDodge -= HandlePerfectDodge;
            if (_player != null) _player.OnParrySuccess -= HandleParrySuccess;
        }

        private void HandlePerfectDodge()
        {
            // 반격 자세 중 회피가 나가면 자세 코루틴과 판정 창이 겹치지 않도록 정리한다.
            if (_parryStanceCoroutine != null)
            {
                StopCoroutine(_parryStanceCoroutine);
                _parryStanceCoroutine = null;
                _animator?.ClearLoopAction();
            }
            _parryCounterTriggered = false;
            _player?.ClearParryWindow();

            AddFGauge(18f);
            _counterBuffTimer = counterBuffDuration;
            PerfectDodgeBannerTimer = 1.4f;
            _isExecutingSkill = false;
        }

        private void SetupLaserRenderer()
        {
            GameObject laserObj = new GameObject("LaserHissBeam");
            laserObj.transform.SetParent(transform, false);
            _laserLine = laserObj.AddComponent<LineRenderer>();
            _laserLine.positionCount = 2;
            _laserLine.startWidth = 0.36f;
            _laserLine.endWidth = 0.55f;
            _laserLine.useWorldSpace = true;
            _laserLine.material = VFXHelper.CreateUrpUnlitMaterial(new Color(1f, 0.12f, 0.08f, 1f));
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
            _laserCoreLine.material = VFXHelper.CreateUrpUnlitMaterial(Color.white);
            _laserCoreLine.startColor = Color.white;
            _laserCoreLine.endColor = new Color(1f, 0.96f, 0.82f, 1f);
            _laserCoreLine.enabled = false;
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

            if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing)
                return;
            if (!_player.IsAlive || _isExecutingSkill)
                return;

            // F: 냥떼 습격 (can cast anytime while idle/moving)
            if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame && IsFReady)
            {
                CastSwarmUltimate();
                return;
            }

            if (_player.CurrentState == PlayerState.Dodge || _player.CurrentState == PlayerState.Hit)
                return;

            // Q: 냥냥난무
            if (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame && QRemaining <= 0f)
            {
                StartCoroutine(ExecuteFlurrySkill());
                return;
            }

            // E: 레이저 하악질
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && ERemaining <= 0f)
            {
                StartCoroutine(ExecuteLaserSkill());
                return;
            }

            // R: 배치기
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && RRemaining <= 0f)
            {
                StartCoroutine(ExecuteBellySlamSkill());
                return;
            }

            // C: 태극 반격 자세
            if (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame && ParryRemaining <= 0f)
            {
                _parryStanceCoroutine = StartCoroutine(ExecuteTaiChiParry());
                return;
            }

            // V: 용권 선풍각
            if (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame && HurricaneRemaining <= 0f)
            {
                StartCoroutine(ExecuteHurricaneKick());
                return;
            }

            // 공중 좌/우 클릭: 천강 급강하 (지상 공격 판정보다 먼저 검사)
            if (!_player.IsGrounded
                && Mouse.current != null
                && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame))
            {
                if (!(EventSystem.current != null && EventSystem.current.IsPointerOverGameObject() && Cursor.visible))
                {
                    StartCoroutine(ExecuteAirDiveKick());
                    return;
                }
            }

            // Right Click: 학권 비각 / 하단 쓸어차기
            if (_player.IsGrounded
                && Mouse.current != null
                && Mouse.current.rightButton.wasPressedThisFrame
                && HeavyKickRemaining <= 0f)
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject() && Cursor.visible)
                    return;

                if (_comboIndex >= 1 && _comboResetTimer > 0f)
                {
                    StartCoroutine(ExecuteSweepKick());
                    return;
                }
                StartCoroutine(ExecuteCraneKick());
                return;
            }

            // Left Click: 냥냥펀치 4-hit Kung Fu combo (0.22s input buffering)
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject() && Cursor.visible)
                    return;

                if (_attackTimer <= 0f) StartCoroutine(PerformBasicPunchRoutine());
                else _bufferedPunchTimer = punchInputBufferWindow;
            }

            // Buffered click fires the next combo hit the instant the cooldown expires.
            if (_bufferedPunchTimer > 0f && _attackTimer <= 0f)
            {
                _bufferedPunchTimer = 0f;
                StartCoroutine(PerformBasicPunchRoutine());
            }
        }

        private void TriggerHitStop(float durationSeconds)
        {
            if (Time.timeScale < 0.5f) return; // Don't interfere with victory slow-mo
            if (_hitStopCoroutine != null) StopCoroutine(_hitStopCoroutine);
            _hitStopCoroutine = StartCoroutine(HitStopRoutine(durationSeconds));
        }

        private IEnumerator HitStopRoutine(float durationSeconds)
        {
            Time.timeScale = 0.08f;
            yield return new WaitForSecondsRealtime(durationSeconds);
            if (GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Victory)
            {
                Time.timeScale = 1f;
            }
            _hitStopCoroutine = null;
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
            FGauge = Mathf.Clamp(FGauge + amount, 0f, 100f);
            if (!wasReady && IsFReady)
            {
                GameManager.Instance?.ShowBanner("필살기 충전 완료!! [F] 냥떼 습격 발동 가능!", 2.5f);
                SoundManager.Instance?.PlayPickup();
            }
        }

        private IEnumerator PerformBasicPunchRoutine()
        {
            TryFaceNearestEnemy();
            _comboIndex = (_comboIndex % 4) + 1;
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
            yield return new WaitForSeconds(windup);
            if (!_player.IsAlive) yield break;

            // Dodge-cancel: if the player rolled out of the attack, drop the hit cleanly.
            if (_player.CurrentState == PlayerState.Dodge) yield break;

            if (step == 3)
            {
                // ---- 3타: 선풍각 360° 돌려차기 ----
                SoundManager.Instance?.PlayKungFuKick();

                Vector3 spinCenter = transform.position + Vector3.up * 1.0f + transform.forward * 0.55f;
                float spinRadius = HasPollockWeapon ? 2.5f : 2.25f;
                VFXHelper.SpawnSlashArc(spinCenter, transform.rotation, new Color(0.32f, 1f, 0.80f), 1.65f, 0f, 2);
                VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(0.32f, 1f, 0.80f), 2.3f);

                int spinHits = HitEnemiesInSphere(spinCenter, spinRadius, basePunchDamage * 1.35f * (HasPollockWeapon ? pollockDamageMult : 1f),
                    transform.forward * 4.8f, 0f, true, 10f);

                if (spinHits > 0)
                {
                    TriggerHitStop(0.035f);
                    VFXHelper.SpawnHitRing(spinCenter, new Color(0.32f, 1f, 0.80f), 2.3f);
                    VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, HasPollockWeapon ? "북어 선풍각!" : "선풍각!", new Color(0.4f, 1f, 0.82f), 1.2f);
                    GameManager.Instance?.cameraController?.AddKick(-transform.forward * 0.22f);
                    GameManager.Instance?.cameraController?.Shake(0.18f, 0.20f);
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

                VFXHelper.SpawnChiWave(palmCenter, transform.forward, new Color(1f, 0.82f, 0.24f), 4.6f);
                VFXHelper.SpawnShockwaveRing(transform.position + transform.forward * 1.3f, new Color(1f, 0.78f, 0.22f), 2.9f);
                VFXHelper.SpawnDustPuff(transform.position + transform.forward * 1.35f);
                VFXHelper.SpawnSlashArc(palmCenter, transform.rotation, new Color(1f, 0.82f, 0.24f), 1.45f, 0f, 2);

                int palmHits = HitEnemiesInTwoSpheres(palmCenter, 2.05f, palmCenter + transform.forward * 1.35f, 1.7f,
                    dmg, transform.forward * 9.5f, 0.6f, true, 16f);

                if (palmHits > 0)
                {
                    TriggerHitStop(0.065f);
                    VFXHelper.SpawnHitRing(palmCenter, new Color(1f, 0.82f, 0.24f), 2.7f);
                    GameManager.Instance?.cameraController?.PulseFov(-6f, 0.26f);
                    GameManager.Instance?.cameraController?.AddKick(-transform.forward * 0.30f);
                    GameManager.Instance?.cameraController?.Shake(0.24f, 0.26f);
                    VFXHelper.SpawnFloatingText(palmCenter + Vector3.up * 1.3f, "촌경 발경!!", new Color(1f, 0.85f, 0.28f), 1.35f);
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

            int hits = HitEnemiesInSphere(hitCenter, radius, punchDmg, transform.forward * 2.8f, 0f, false, 12f);

            if (hits > 0)
            {
                TriggerHitStop(0.022f);
                VFXHelper.SpawnHitRing(hitCenter, HasPollockWeapon ? new Color(1f, 0.88f, 0.4f) : new Color(1f, 0.92f, 0.7f), 1.5f);
                GameManager.Instance?.cameraController?.AddKick(-transform.forward * 0.16f);
                GameManager.Instance?.cameraController?.Shake(0.10f, 0.09f);

                if (HasPollockWeapon)
                {
                    VFXHelper.SpawnFloatingText(hitCenter + Vector3.up * 0.7f, "북어 퍽!", new Color(1f, 0.85f, 0.35f));
                }
            }
        }

        private IEnumerator ExecuteAirDiveKick()
        {
            _isExecutingSkill = true;
            TryFaceNearestEnemy(6.5f);

            _player.ApplyActionLock(PlayerState.Skill, 0.65f, false);
            _animator?.SetLoopAction(CatAnimationAction.KungFuAirDiveKick);
            SoundManager.Instance?.PlayKungFuKick();
            VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(1f, 0.85f, 0.25f, 0.65f));

            _player.SetVerticalVelocity(-16.5f);
            _player.LaunchForwardImpulse(transform.forward * 10.5f, 0.38f);

            float elapsed = 0f;
            while (!_player.IsGrounded && elapsed < 0.52f && _player.IsAlive)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (!_player.IsAlive)
            {
                _animator?.ClearLoopAction();
                _isExecutingSkill = false;
                yield break;
            }

            // ---- 착지 충격 ----
            SoundManager.Instance?.PlayKungFuPalm();
            Vector3 impactPos = transform.position + transform.forward * 0.7f;
            VFXHelper.SpawnShockwaveRing(impactPos, new Color(1f, 0.78f, 0.22f), 3.4f);
            VFXHelper.SpawnDustPuff(impactPos);
            VFXHelper.SpawnSlashArc(impactPos + Vector3.up * 0.5f, transform.rotation, new Color(1f, 0.82f, 0.25f), 1.8f, 88f, 2);

            int hits = HitEnemiesInSphere(impactPos + Vector3.up * 0.8f, 2.7f, 30f * (HasPollockWeapon ? 1.25f : 1f),
                transform.forward * 7.5f, 0.75f, true, 14f);

            GameManager.Instance?.cameraController?.Shake(0.22f, 0.24f);
            GameManager.Instance?.cameraController?.PulseFov(-5f, 0.22f);

            if (hits > 0)
            {
                TriggerHitStop(0.055f);
                VFXHelper.SpawnFloatingText(impactPos + Vector3.up * 2.0f, "천강 급강하!!", new Color(1f, 0.85f, 0.28f), 1.35f);
            }

            yield return new WaitForSeconds(0.14f);
            _animator?.ClearLoopAction();
            _isExecutingSkill = false;
        }

        /// <summary>학권 도약 이단 비각: 살짝 떠오르며 정면을 걷어찬다.</summary>
        private IEnumerator ExecuteCraneKick()
        {
            _isExecutingSkill = true;
            HeavyKickRemaining = heavyKickCooldown;
            _comboIndex = 0;
            TryFaceNearestEnemy(6.0f);

            // PlayerState.Attack: 필요하면 회피로 캔슬할 수 있다.
            _player.ApplyActionLock(PlayerState.Attack, 0.44f, false);
            _animator?.PlayAction(CatAnimationAction.KungFuCraneKick, 0.48f);
            _player.SetVerticalVelocity(4.8f);
            _player.LaunchForwardImpulse(transform.forward * 13.5f, 0.30f);
            VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(0.32f, 1f, 0.84f, 0.65f));
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "학권 비각!", new Color(0.35f, 1f, 0.85f));

            yield return new WaitForSeconds(0.14f);

            if (!_player.IsAlive || _player.CurrentState == PlayerState.Dodge)
            {
                _isExecutingSkill = false;
                yield break;
            }

            SoundManager.Instance?.PlayKungFuKick();
            Vector3 center = transform.position + Vector3.up * 1.15f + transform.forward * 1.5f;
            VFXHelper.SpawnSlashArc(center, transform.rotation, new Color(0.35f, 1f, 0.85f), 1.55f, -18f, 2);

            int hits = HitEnemiesInSphere(center, 1.95f, 28f * (HasPollockWeapon ? 1.25f : 1f),
                transform.forward * 9.5f, 0.8f, true, 14f);

            if (hits > 0)
            {
                TriggerHitStop(0.05f);
                VFXHelper.SpawnHitRing(center, new Color(0.35f, 1f, 0.85f), 2.3f);
                GameManager.Instance?.cameraController?.Shake(0.18f, 0.20f);
                GameManager.Instance?.cameraController?.PulseFov(-4f, 0.20f);
            }

            yield return new WaitForSeconds(0.24f);
            _isExecutingSkill = false;
        }

        /// <summary>지당권 하단 360° 쓸어차기: 콤보 도중 우클릭으로 이어진다.</summary>
        private IEnumerator ExecuteSweepKick()
        {
            _isExecutingSkill = true;
            HeavyKickRemaining = heavyKickCooldown;
            _comboIndex = 0;
            TryFaceNearestEnemy(4.8f);

            _player.ApplyActionLock(PlayerState.Attack, 0.42f, false);
            _animator?.PlayAction(CatAnimationAction.KungFuSweepKick, 0.48f);
            VFXHelper.SpawnDustPuff(transform.position);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.1f, "하단 쓸어차기!", new Color(1f, 0.82f, 0.30f));

            yield return new WaitForSeconds(0.12f);

            if (!_player.IsAlive || _player.CurrentState == PlayerState.Dodge)
            {
                _isExecutingSkill = false;
                yield break;
            }

            SoundManager.Instance?.PlayKungFuKick();
            VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.08f, new Color(1f, 0.80f, 0.25f), 2.9f);
            VFXHelper.SpawnSlashArc(transform.position + Vector3.up * 0.35f, transform.rotation, new Color(1f, 0.85f, 0.3f), 2.0f, 0f, 2);

            int hits = HitEnemiesInSphere(transform.position + Vector3.up * 0.55f, 2.65f, 24f * (HasPollockWeapon ? 1.2f : 1f),
                transform.forward * 5.0f, 0.95f, true, 12f);

            if (hits > 0)
            {
                TriggerHitStop(0.045f);
                GameManager.Instance?.cameraController?.Shake(0.16f, 0.18f);
            }

            yield return new WaitForSeconds(0.26f);
            _isExecutingSkill = false;
        }

        /// <summary>태극 반격 자세: 0.65초간 공격을 받아내고 성공 시 반격장으로 전환된다.</summary>
        private IEnumerator ExecuteTaiChiParry()
        {
            _isExecutingSkill = true;
            _parryCounterTriggered = false;
            ParryRemaining = parryCooldown;
            TryFaceNearestEnemy(5.5f);

            const float stanceDuration = 0.65f;
            _player.ApplyActionLock(PlayerState.Skill, stanceDuration, false);
            _player.StartParryWindow(stanceDuration);
            _animator?.SetLoopAction(CatAnimationAction.KungFuParryStance);
            VFXHelper.SpawnParryAura(transform.position, new Color(0.28f, 1f, 0.82f), stanceDuration);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "태극 반격 자세!", new Color(0.35f, 1f, 0.85f));

            float elapsed = 0f;
            while (elapsed < stanceDuration)
            {
                if (!_player.IsAlive || _parryCounterTriggered)
                {
                    // 반격 성공 시에는 HandleParrySuccess가 이어서 상태를 넘겨받는다.
                    if (!_player.IsAlive)
                    {
                        _player.ClearParryWindow();
                        _animator?.ClearLoopAction();
                        _isExecutingSkill = false;
                        _parryStanceCoroutine = null;
                    }
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            _player.ClearParryWindow();
            _animator?.ClearLoopAction();
            _isExecutingSkill = false;
            _parryStanceCoroutine = null;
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
            StartCoroutine(ExecuteParryCounterRoutine());
        }

        private IEnumerator ExecuteParryCounterRoutine()
        {
            _isExecutingSkill = true;
            _player.ClearActionLock();
            TryFaceNearestEnemy(6.0f);
            _animator?.ClearLoopAction();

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
                    42f, transform.forward * 11f, 1.8f, true, 12f);

                if (hits > 0)
                {
                    TriggerHitStop(0.065f);
                    GameManager.Instance?.cameraController?.Shake(0.28f, 0.28f);
                }
            }

            yield return new WaitForSeconds(0.28f);
            _isExecutingSkill = false;
        }

        /// <summary>용권 선풍각: 1.12초 동안 4번 회전하며 광범위하게 난타한다.</summary>
        private IEnumerator ExecuteHurricaneKick()
        {
            _isExecutingSkill = true;
            HurricaneRemaining = hurricaneCooldown;
            TryFaceNearestEnemy(5.5f);

            const float duration = 1.12f;
            _player.ApplyActionLock(PlayerState.Skill, duration, true);
            _animator?.SetLoopAction(CatAnimationAction.KungFuHurricaneKick);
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
                if (i == 0 || i == 2)
                    VFXHelper.SpawnAfterimage(transform.position, spinRot, new Color(0.32f, 1f, 0.82f, 0.5f));

                float dmg = (isFinal ? 26f : 15f) * (HasPollockWeapon ? 1.2f : 1f);
                Vector3 kb = isFinal ? transform.forward * 9.5f : transform.forward * 1.2f;
                int count = HitEnemiesInSphere(transform.position + Vector3.up * 1.0f, 2.85f, dmg, kb,
                    isFinal ? 0.85f : 0f, true, isFinal ? 12f : 6f);

                if (count > 0)
                {
                    GameManager.Instance?.cameraController?.Shake(isFinal ? 0.22f : 0.09f, isFinal ? 0.24f : 0.11f);

                    if (isFinal)
                    {
                        TriggerHitStop(0.055f);
                        VFXHelper.SpawnChiWave(transform.position + Vector3.up * 1.0f, transform.forward, new Color(1f, 0.82f, 0.24f), 4.2f);
                        GameManager.Instance?.cameraController?.PulseFov(-5f, 0.24f);
                    }
                }

                yield return new WaitForSeconds(interval);
            }

            _animator?.ClearLoopAction();
            _isExecutingSkill = false;
        }

        private IEnumerator ExecuteFlurrySkill()
        {
            _isExecutingSkill = true;
            QRemaining = qCooldown;
            TryFaceNearestEnemy();

            float duration = 0.75f;
            _player.ApplyActionLock(PlayerState.Skill, duration, true);
            _animator?.SetLoopAction(CatAnimationAction.Flurry);
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "냥냥난무!!", new Color(1f, 0.75f, 0.2f));

            int flurryHits = 5;
            float interval = duration / flurryHits;
            float perHitDamage = HasPollockWeapon ? 16f : 12f;

            for (int i = 0; i < flurryHits; i++)
            {
                if (!_player.IsAlive) break;
                if (_player.CurrentState == PlayerState.Dodge) break; // 회피 캔슬 시 즉시 중단
                SoundManager.Instance?.PlayFlurry();
                Vector3 center = transform.position + Vector3.up * 1.18f + transform.forward * 1.45f;
                float slashTilt = (i % 2 == 0 ? -32f : 32f) + Random.Range(-10f, 10f);
                VFXHelper.SpawnSlashArc(center, transform.rotation, new Color(1f, 0.72f, 0.2f), 1.3f, slashTilt, 3);
                VFXHelper.SpawnHitSpark(center + Random.insideUnitSphere * 0.4f, new Color(1f, 0.85f, 0.25f), 6);

                int count = HitEnemiesInSphere(center, 1.85f, perHitDamage, transform.forward * 1.8f, 0f, true, 6f);
                if (count > 0)
                {
                    GameManager.Instance?.cameraController?.Shake(0.08f, 0.11f);
                }
                yield return new WaitForSeconds(interval);
            }

            _animator?.ClearLoopAction();
            _isExecutingSkill = false;
        }

        private IEnumerator ExecuteLaserSkill()
        {
            _isExecutingSkill = true;
            ERemaining = eCooldown;
            _player.FaceCameraForward();

            float duration = 1.5f;
            _player.ApplyActionLock(PlayerState.Skill, duration, false);
            _animator?.SetLoopAction(CatAnimationAction.Laser);
            SoundManager.Instance?.PlayLaser();
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.3f, "레이저 하악질!!", new Color(1f, 0.2f, 0.2f));

            _laserLine.enabled = true;
            if (_laserCoreLine != null) _laserCoreLine.enabled = true;
            float elapsed = 0f;
            float tickTimer = 0f;
            const float tickInterval = 0.15f;
            const float laserRange = 14f;
            const float damagePerTick = 11f;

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
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(camFwd.normalized), 6f * Time.deltaTime);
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

                if (tickTimer >= tickInterval)
                {
                    tickTimer = 0f;
                    float beamDist = Vector3.Distance(origin, endPoint);
                    RaycastHit[] hits = Physics.SphereCastAll(origin, 0.65f, dir, beamDist, ~0, QueryTriggerInteraction.Collide);
                    HashSet<IDamageable> damaged = new HashSet<IDamageable>();
                    bool counterCrit = HasCounterBuff;
                    float tickDamage = damagePerTick * CurrentComboMultiplier * (counterCrit ? 1.5f : 1f);
                    Vector3 counterPos = endPoint;
                    bool hasCounterPos = false;
                    foreach (var hit in hits)
                    {
                        if (hit.transform.IsChildOf(transform)) continue;
                        IDamageable dmgTarget = hit.collider.GetComponentInParent<IDamageable>();
                        if (dmgTarget != null && dmgTarget.IsAlive && !damaged.Contains(dmgTarget))
                        {
                            damaged.Add(dmgTarget);
                            dmgTarget.TakeDamage(tickDamage, hit.point, dir * 1.5f, 0f, false);
                            VFXHelper.SpawnHitSpark(hit.point, new Color(1f, 0.18f, 0.1f), 6);
                            AddFGauge(4.5f);
                            if (!hasCounterPos) { counterPos = hit.point; hasCounterPos = true; }
                        }
                    }

                    if (damaged.Count > 0)
                    {
                        RegisterComboHit(damaged.Count);
                        if (counterCrit) TryConsumeCounterCritical(counterPos);
                    }

                    VFXHelper.SpawnHitSpark(endPoint, new Color(1f, 0.25f, 0.1f), 4);
                    GameManager.Instance?.cameraController?.Shake(0.08f, 0.07f);
                }

                yield return null;
            }

            _laserLine.enabled = false;
            if (_laserCoreLine != null) _laserCoreLine.enabled = false;
            _animator?.ClearLoopAction();
            _isExecutingSkill = false;
        }

        private IEnumerator ExecuteBellySlamSkill()
        {
            _isExecutingSkill = true;
            RRemaining = rCooldown;
            TryFaceNearestEnemy();

            float dashDuration = 0.42f;
            _player.ApplyActionLock(PlayerState.Skill, dashDuration + 0.12f, false);
            _animator?.SetLoopAction(CatAnimationAction.BellySlam);
            SoundManager.Instance?.PlayBellySlam();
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
            while (elapsed < dashDuration && _player.IsAlive)
            {
                elapsed += Time.deltaTime;

                // 돌진 잔상 2~3회
                if (afterimageCount < maxAfterimages && elapsed >= nextAfterimageTime)
                {
                    afterimageCount++;
                    nextAfterimageTime += dashDuration / (maxAfterimages + 1);
                    VFXHelper.SpawnAfterimage(transform.position, transform.rotation, new Color(0.3f, 0.85f, 1f, 0.55f));
                }

                Vector3 center = transform.position + Vector3.up * 0.9f + dashDir * 0.8f;
                Collider[] cols = Physics.OverlapSphere(center, 1.55f, ~0, QueryTriggerInteraction.Collide);
                foreach (var col in cols)
                {
                    if (col.transform.IsChildOf(transform)) continue;
                    IDamageable target = col.GetComponentInParent<IDamageable>();
                    if (target != null && target.IsAlive && !hitTargets.Contains(target))
                    {
                        hitTargets.Add(target);
                        Vector3 kb = (target.Transform.position - transform.position).normalized;
                        kb.y = 0f;
                        if (kb.sqrMagnitude < 0.01f) kb = dashDir;
                        float slamDamage = 35f * CurrentComboMultiplier * (slamCounterCrit ? 1.5f : 1f);
                        target.TakeDamage(slamDamage, col.ClosestPoint(center), kb * 13f, 1.5f, true);
                        VFXHelper.SpawnShockwaveRing(target.Transform.position + Vector3.up * 0.15f, new Color(0.35f, 0.85f, 1f), 3.0f);
                        VFXHelper.SpawnFloatingText(target.Transform.position + Vector3.up * 2.4f, "기절 1.5초!", Color.yellow);
                        GameManager.Instance?.cameraController?.Shake(0.28f, 0.30f);
                        TriggerHitStop(0.06f);
                        AddFGauge(18f);
                        if (slamCounterCrit) slamCounterPos = target.Transform.position;
                    }
                }
                yield return null;
            }

            if (hitTargets.Count > 0)
            {
                RegisterComboHit(hitTargets.Count);
                if (slamCounterCrit) TryConsumeCounterCritical(slamCounterPos);
            }

            _animator?.ClearLoopAction();
            _isExecutingSkill = false;
        }

        private void CastSwarmUltimate()
        {
            FGauge = 0f;
            int allyCount = GameManager.Instance != null ? GameManager.Instance.AllyCount : 2;
            SoundManager.Instance?.PlaySwarmSummon();
            GameManager.Instance?.ShowBanner($"필살기 발동!! 박스 부하 고양이 {allyCount}마리 냥떼 습격!!", 2.8f);
            GameManager.Instance?.cameraController?.Shake(0.32f, 0.25f);
            VFXHelper.SpawnShockwaveRing(transform.position + Vector3.up * 0.1f, new Color(1f, 0.65f, 0.15f), 4.0f);

            for (int i = 0; i < allyCount; i++)
            {
                float lateral = (i - (allyCount - 1) * 0.5f) * 1.45f;
                Vector3 spawnPos = transform.position - transform.forward * (3.2f + (i % 2) * 1.1f) + transform.right * lateral;
                spawnPos.y = transform.position.y;

                GameObject allyObj = null;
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
                    allyObj.AddComponent<AllyCatAI>();
                }

                VFXHelper.SpawnDustPuff(spawnPos + Vector3.up * 0.4f);
                AllyCatAI ally = allyObj.GetComponent<AllyCatAI>();
                if (ally != null)
                {
                    ally.Initialize(allyDuration);
                }
            }
        }

        /// <summary>실시간 콤보 누적. 5콤보마다 데미지가 5%씩 오른다 (최대 +25%).</summary>
        public void RegisterComboHit(int hitCount)
        {
            if (hitCount <= 0) return;
            ComboCount += hitCount;
            _comboDecayTimer = comboDecayDuration;
        }

        private float CurrentComboMultiplier => 1f + Mathf.Min(0.25f, (ComboCount / 5) * 0.05f);

        /// <summary>카운터 크리티컬 소모 연출: 황금 링 + 대형 텍스트 + 강한 히트스톱.</summary>
        private void TryConsumeCounterCritical(Vector3 worldPos)
        {
            if (_counterBuffTimer <= 0f) return;
            _counterBuffTimer = 0f;
            VFXHelper.SpawnHitRing(worldPos + Vector3.up * 0.3f, new Color(1f, 0.84f, 0.2f), 2.6f);
            VFXHelper.SpawnFloatingText(worldPos + Vector3.up * 1.5f, "카운터 강타!!", new Color(1f, 0.88f, 0.25f), 1.4f);
            TriggerHitStop(0.055f);
            GameManager.Instance?.cameraController?.AddKick(-transform.forward * 0.2f);
        }

        /// <summary>
        /// 소프트 타겟팅: 주변에서 가장 가깝고 정면에 있는 적을 향해 즉시 회전한다.
        /// 적이 없으면 카메라 정면을 바라본다. (아군 고양이/본인 제외)
        /// </summary>
        public void TryFaceNearestEnemy(float searchRange = 4.6f)
        {
            IDamageable nearest = null;
            float bestScore = float.MaxValue;

            Collider[] cols = Physics.OverlapSphere(transform.position, searchRange, ~0, QueryTriggerInteraction.Collide);
            HashSet<IDamageable> seen = new HashSet<IDamageable>();
            foreach (var col in cols)
            {
                if (col.transform.IsChildOf(transform)) continue;
                if (col.GetComponentInParent<AllyCatAI>() != null) continue;

                IDamageable candidate = col.GetComponentInParent<IDamageable>();
                if (candidate == null || !candidate.IsAlive || seen.Contains(candidate)) continue;
                seen.Add(candidate);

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
            Collider[] cols = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Collide);
            HashSet<IDamageable> hitSet = new HashSet<IDamageable>();

            bool counterCritical = HasCounterBuff;
            float finalDamage = damage * CurrentComboMultiplier * (counterCritical ? 1.5f : 1f);
            Vector3 counterPos = center;

            foreach (var col in cols)
            {
                if (col.transform.IsChildOf(transform)) continue;
                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive && !hitSet.Contains(target))
                {
                    hitSet.Add(target);
                    target.TakeDamage(finalDamage, col.ClosestPoint(center), knockback, stunDuration, isStagger);
                    AddFGauge(fGaugePerHit);
                    counterPos = col.ClosestPoint(center);
                }
            }

            if (hitSet.Count > 0)
            {
                RegisterComboHit(hitSet.Count);
                if (counterCritical) TryConsumeCounterCritical(counterPos);
            }

            return hitSet.Count;
        }

        /// <summary>
        /// 두 개의 구체 판정을 하나의 HashSet으로 합쳐 같은 적을 한 번만 때린다.
        /// (발경장: 손바닥 앞 판정 + 치파가 뻗은 끝자락 판정)
        /// </summary>
        private int HitEnemiesInTwoSpheres(Vector3 centerA, float radiusA, Vector3 centerB, float radiusB,
            float damage, Vector3 knockback, float stunDuration, bool isStagger, float fGaugePerHit)
        {
            HashSet<IDamageable> hitSet = new HashSet<IDamageable>();
            bool counterCritical = HasCounterBuff;
            float finalDamage = damage * CurrentComboMultiplier * (counterCritical ? 1.5f : 1f);
            Vector3 counterPos = centerA;

            HitEnemiesInSphereCollect(centerA, radiusA, finalDamage, knockback, stunDuration, isStagger, fGaugePerHit, hitSet, ref counterPos);
            HitEnemiesInSphereCollect(centerB, radiusB, finalDamage, knockback, stunDuration, isStagger, fGaugePerHit, hitSet, ref counterPos);

            if (hitSet.Count > 0)
            {
                RegisterComboHit(hitSet.Count);
                if (counterCritical) TryConsumeCounterCritical(counterPos);
            }

            return hitSet.Count;
        }

        private void HitEnemiesInSphereCollect(Vector3 center, float radius, float damage, Vector3 knockback,
            float stunDuration, bool isStagger, float fGaugePerHit, HashSet<IDamageable> hitSet, ref Vector3 counterPos)
        {
            Collider[] cols = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Collide);
            foreach (var col in cols)
            {
                if (col.transform.IsChildOf(transform)) continue;
                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive && !hitSet.Contains(target))
                {
                    hitSet.Add(target);
                    target.TakeDamage(damage, col.ClosestPoint(center), knockback, stunDuration, isStagger);
                    AddFGauge(fGaugePerHit);
                    counterPos = col.ClosestPoint(center);
                }
            }
        }
    }
}
