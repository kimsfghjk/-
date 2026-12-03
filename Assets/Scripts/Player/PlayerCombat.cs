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

        public float QCooldown => qCooldown;
        public float QRemaining { get; private set; }
        public float ECooldown => eCooldown;
        public float ERemaining { get; private set; }
        public float RCooldown => rCooldown;
        public float RRemaining { get; private set; }
        public float FGauge { get; private set; }
        public float MaxFGauge => 100f;
        public bool IsFReady => FGauge >= 100f;
        public bool HasPollockWeapon { get; private set; }

        private PlayerController _player;
        private CatProceduralAnimator _animator;
        private LineRenderer _laserLine;

        private float _attackTimer;
        private int _comboIndex;
        private float _comboResetTimer;
        private bool _isExecutingSkill;
        private Coroutine _hitStopCoroutine;

        private void Awake()
        {
            _player = GetComponent<PlayerController>();
            _animator = GetComponent<CatProceduralAnimator>();
            SetupLaserRenderer();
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
        }

        private void Update()
        {
            if (QRemaining > 0f) QRemaining = Mathf.Max(0f, QRemaining - Time.deltaTime);
            if (ERemaining > 0f) ERemaining = Mathf.Max(0f, ERemaining - Time.deltaTime);
            if (RRemaining > 0f) RRemaining = Mathf.Max(0f, RRemaining - Time.deltaTime);
            if (_attackTimer > 0f) _attackTimer = Mathf.Max(0f, _attackTimer - Time.deltaTime);
            if (_comboResetTimer > 0f)
            {
                _comboResetTimer -= Time.deltaTime;
                if (_comboResetTimer <= 0f) _comboIndex = 0;
            }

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

            // Left Click: 냥냥펀치 3-hit combo
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && _attackTimer <= 0f)
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject() && Cursor.visible)
                    return;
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
            _player.FaceCameraForward();
            _comboIndex = (_comboIndex % 3) + 1;
            int step = _comboIndex;
            _comboResetTimer = comboResetTime;
            _attackTimer = step == 3 ? attackCooldown * 1.45f : attackCooldown;

            CatAnimationAction animAction = step == 1 ? CatAnimationAction.Punch1
                : step == 2 ? CatAnimationAction.Punch2
                : CatAnimationAction.Punch3;

            float animDuration = step == 3 ? 0.44f : 0.30f;
            _player.ApplyActionLock(PlayerState.Attack, step == 3 ? 0.36f : 0.24f, true);
            _player.LaunchForwardImpulse(transform.forward * (step == 3 ? 6.2f : 4.5f), step == 3 ? 0.18f : 0.12f);
            _animator?.PlayAction(animAction, animDuration);

            // Sync hit & slash arc to the exact paw-snap strike frame after brief anticipation!
            yield return new WaitForSeconds(step == 3 ? 0.14f : 0.07f);
            if (!_player.IsAlive) yield break;

            SoundManager.Instance?.PlayPunch();

            float dmg = basePunchDamage * (HasPollockWeapon ? pollockDamageMult : 1f) * (step == 3 ? 1.45f : 1f);
            float range = basePunchRange + (HasPollockWeapon ? pollockRangeBonus : 0f);
            float radius = HasPollockWeapon ? 1.65f : 1.35f;

            Vector3 hitCenter = transform.position + Vector3.up * 1.15f + transform.forward * (range * 0.55f);
            Color slashColor = HasPollockWeapon
                ? new Color(1f, 0.84f, 0.25f)
                : (step == 3 ? new Color(1f, 0.45f, 0.15f) : new Color(1f, 0.92f, 0.72f));
            float tilt = step == 1 ? -24f : (step == 2 ? 24f : 0f);
            VFXHelper.SpawnSlashArc(hitCenter, transform.rotation, slashColor, HasPollockWeapon ? 1.45f : 1.15f, tilt, HasPollockWeapon ? 1 : 3);

            if (step == 3)
            {
                VFXHelper.SpawnShockwaveRing(transform.position + transform.forward * 1.3f, slashColor, 2.2f);
                VFXHelper.SpawnDustPuff(transform.position + transform.forward * 1.2f);
            }

            int hits = HitEnemiesInSphere(hitCenter, radius, dmg, transform.forward * (step == 3 ? 7.5f : 2.8f), 0f, step == 3, 12f);

            if (hits > 0)
            {
                GameManager.Instance?.cameraController?.Shake(step == 3 ? 0.18f : 0.10f, step == 3 ? 0.22f : 0.09f);
                if (step == 3) TriggerHitStop(0.045f);
                if (HasPollockWeapon)
                {
                    VFXHelper.SpawnFloatingText(hitCenter + Vector3.up * 0.7f, step == 3 ? "북어포 강타!" : "북어 퍽!", new Color(1f, 0.85f, 0.35f));
                }
            }
        }

        private IEnumerator ExecuteFlurrySkill()
        {
            _isExecutingSkill = true;
            QRemaining = qCooldown;
            _player.FaceCameraForward();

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

                if (tickTimer >= tickInterval)
                {
                    tickTimer = 0f;
                    float beamDist = Vector3.Distance(origin, endPoint);
                    RaycastHit[] hits = Physics.SphereCastAll(origin, 0.65f, dir, beamDist, ~0, QueryTriggerInteraction.Collide);
                    HashSet<IDamageable> damaged = new HashSet<IDamageable>();
                    foreach (var hit in hits)
                    {
                        if (hit.transform.IsChildOf(transform)) continue;
                        IDamageable dmgTarget = hit.collider.GetComponentInParent<IDamageable>();
                        if (dmgTarget != null && dmgTarget.IsAlive && !damaged.Contains(dmgTarget))
                        {
                            damaged.Add(dmgTarget);
                            dmgTarget.TakeDamage(damagePerTick, hit.point, dir * 1.5f, 0f, false);
                            VFXHelper.SpawnHitSpark(hit.point, new Color(1f, 0.18f, 0.1f), 6);
                            AddFGauge(4.5f);
                        }
                    }
                    VFXHelper.SpawnHitSpark(endPoint, new Color(1f, 0.25f, 0.1f), 4);
                    GameManager.Instance?.cameraController?.Shake(0.08f, 0.07f);
                }

                yield return null;
            }

            _laserLine.enabled = false;
            _animator?.ClearLoopAction();
            _isExecutingSkill = false;
        }

        private IEnumerator ExecuteBellySlamSkill()
        {
            _isExecutingSkill = true;
            RRemaining = rCooldown;
            _player.FaceCameraForward();

            float dashDuration = 0.42f;
            _player.ApplyActionLock(PlayerState.Skill, dashDuration + 0.12f, false);
            _animator?.SetLoopAction(CatAnimationAction.BellySlam);
            SoundManager.Instance?.PlayBellySlam();
            VFXHelper.SpawnFloatingText(transform.position + Vector3.up * 2.2f, "배치기!!", new Color(0.3f, 0.85f, 1f));
            VFXHelper.SpawnDustPuff(transform.position);

            Vector3 dashDir = transform.forward;
            _player.LaunchForwardImpulse(dashDir * 17f, dashDuration);

            HashSet<IDamageable> hitTargets = new HashSet<IDamageable>();
            float elapsed = 0f;
            while (elapsed < dashDuration && _player.IsAlive)
            {
                elapsed += Time.deltaTime;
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
                        target.TakeDamage(35f, col.ClosestPoint(center), kb * 13f, 1.5f, true);
                        VFXHelper.SpawnShockwaveRing(target.Transform.position + Vector3.up * 0.15f, new Color(0.35f, 0.85f, 1f), 3.0f);
                        VFXHelper.SpawnFloatingText(target.Transform.position + Vector3.up * 2.4f, "기절 1.5초!", Color.yellow);
                        GameManager.Instance?.cameraController?.Shake(0.28f, 0.30f);
                        TriggerHitStop(0.06f);
                        AddFGauge(18f);
                    }
                }
                yield return null;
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

        private int HitEnemiesInSphere(Vector3 center, float radius, float damage, Vector3 knockback, float stunDuration, bool isStagger, float fGaugePerHit)
        {
            Collider[] cols = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Collide);
            HashSet<IDamageable> hitSet = new HashSet<IDamageable>();

            foreach (var col in cols)
            {
                if (col.transform.IsChildOf(transform)) continue;
                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive && !hitSet.Contains(target))
                {
                    hitSet.Add(target);
                    target.TakeDamage(damage, col.ClosestPoint(center), knockback, stunDuration, isStagger);
                    AddFGauge(fGaugePerHit);
                }
            }
            return hitSet.Count;
        }
    }
}
