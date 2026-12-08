using UnityEngine;

namespace Nyangrak
{
    /// <summary>
    /// Procedurally synthesised, deliberately goofy B-grade sound effects.
    /// No audio assets are required: every clip is generated as PCM data in Awake.
    /// </summary>
    [DisallowMultipleComponent]
    public class SoundManager : MonoBehaviour
    {
        public static SoundManager Instance { get; private set; }

        private const int SampleRate = 44100;
        private const float TwoPi = Mathf.PI * 2f;

        [Header("Mix")]
        [Range(0f, 1f)] public float masterVolume = 0.85f;
        [Range(0f, 1f)] public float sfxVolume = 1f;

        private AudioSource _source;
        private AudioSource _stepSource;
        private readonly System.Random _rng = new System.Random(20261203);

        private AudioClip _punch;
        private AudioClip _flurry;
        private AudioClip _perfectDodge;
        private AudioClip _laser;
        private AudioClip _bellySlam;
        private AudioClip _swarmSummon;
        private AudioClip _dodge;
        private AudioClip _hit;
        private AudioClip _pickup;
        private AudioClip _heal;
        private AudioClip _bossRoar;
        private AudioClip _victory;
        private AudioClip _gameOver;
        private AudioClip _shopBuy;
        private AudioClip _kungFuKick;
        private AudioClip _kungFuPalm;
        private AudioClip _kungFuParry;
        private AudioClip _wallRunStep;
        private AudioClip _wallJump;
        private AudioClip _footstep;
        private AudioClip _skillCast;
        private AudioClip _heavyImpact;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInstanceExists()
        {
            if (Instance != null) return;

            // A SoundManager placed in the scene wins; otherwise create one on demand.
            if (FindAnyObjectByType<SoundManager>() != null) return;

            GameObject go = new GameObject("SoundManager (Procedural SFX)");
            go.AddComponent<SoundManager>();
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
            AudioSource[] sources = GetComponents<AudioSource>();
            _source = sources.Length > 0 ? sources[0] : gameObject.AddComponent<AudioSource>();

            // Footsteps get their own source: their random pitch can then never bend an
            // in-flight laser / victory / boss-roar cue that is still playing on the main one.
            _stepSource = sources.Length > 1 ? sources[1] : gameObject.AddComponent<AudioSource>();

            ConfigureSource(_source, 0);
            ConfigureSource(_stepSource, 64);

            BuildClipBank();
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
        }

        // ------------------------------------------------------------------
        // Public playback API (called from GameManager / combat scripts)
        // ------------------------------------------------------------------

        public void PlayPunch() => Play(_punch, 1f);

        /// <summary>Combo-step punch: 1 = light, 2 = sharper, 3 = heavy finisher.</summary>
        public void PlayPunch(int comboStep)
        {
            float pitch = 1f;
            float volumeScale = 1f;

            switch (comboStep)
            {
                case 1:
                    pitch = 0.96f;
                    break;
                case 2:
                    pitch = 1.08f;
                    break;
                case 3:
                    pitch = 0.82f;
                    volumeScale = 1.18f;
                    break;
                case 4:
                    pitch = 0.76f;
                    volumeScale = 1.22f;
                    break;
            }

            PlayWithPitch(_punch, volumeScale, pitch);
        }

        public void PlayFlurry() => Play(_flurry, 0.95f);
        public void PlayLaser() => Play(_laser, 0.9f);
        public void PlayBellySlam() => Play(_bellySlam, 1f);
        public void PlaySwarmSummon() => Play(_swarmSummon, 0.95f);
        public void PlayDodge() => Play(_dodge, 0.8f);
        public void PlayPerfectDodge() => Play(_perfectDodge, 1f);
        public void PlayHit() => PlayWithPitch(_hit, 0.95f, Random.Range(0.96f, 1.04f));
        public void PlayPickup() => Play(_pickup, 0.85f);
        public void PlayHeal() => Play(_heal, 0.95f);
        public void PlayBossRoar() => Play(_bossRoar, 1f);
        public void PlayVictory() => Play(_victory, 1f);
        public void PlayGameOver() => Play(_gameOver, 1f);
        public void PlayShopBuy() => Play(_shopBuy, 0.9f);

        // ---- 쿵푸 무술 (냥권) ----
        public void PlayKungFuKick() => PlayWithPitch(_kungFuKick, 1.05f, Random.Range(0.96f, 1.04f));
        public void PlayKungFuPalm() => PlayWithPitch(_kungFuPalm, 1.02f, Random.Range(0.96f, 1.04f));
        public void PlayKungFuParry() => PlayWithPitch(_kungFuParry, 1.08f, 1f);

        // ---- 이동 / 벽타기 / 스킬 ----
        public void PlayWallRunStep() => PlayStep(_wallRunStep, 0.52f, 0.90f, 1.14f);
        public void PlayFootstep() => PlayStep(_footstep, 0.36f, 0.88f, 1.12f);
        public void PlayWallJump() => PlayWithPitch(_wallJump, 0.92f, 1f);
        public void PlaySkillCast() => PlayWithPitch(_skillCast, 0.88f, 1f);
        public void PlayHeavyImpact() => PlayWithPitch(_heavyImpact, 1f, 1f);

        /// <summary>
        /// Footsteps run on the dedicated step source so their random pitch never
        /// shifts a long one-shot (laser, victory, boss roar) that is still playing.
        /// </summary>
        private void PlayStep(AudioClip clip, float volumeScale, float minPitch, float maxPitch)
        {
            if (clip == null || _stepSource == null) return;
            float volume = Mathf.Clamp01(volumeScale * masterVolume * sfxVolume);
            if (volume <= 0.0001f) return;
            _stepSource.pitch = Random.Range(minPitch, maxPitch);
            _stepSource.PlayOneShot(clip, volume);
        }

        private void Play(AudioClip clip, float volumeScale)
        {
            if (clip == null || _source == null) return;
            float volume = Mathf.Clamp01(volumeScale * masterVolume * sfxVolume);
            if (volume <= 0.0001f) return;
            // Neutral pitch for every regular cue so combo-step punches never bleed over.
            _source.pitch = 1f;
            _source.PlayOneShot(clip, volume);
        }

        private void PlayWithPitch(AudioClip clip, float volumeScale, float pitch)
        {
            if (clip == null || _source == null) return;
            float volume = Mathf.Clamp01(volumeScale * masterVolume * sfxVolume);
            if (volume <= 0.0001f) return;
            _source.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
            _source.PlayOneShot(clip, volume);
        }

        // ------------------------------------------------------------------
        // Clip bank
        // ------------------------------------------------------------------

        private void BuildClipBank()
        {
            _punch = BuildPunch();
            _flurry = BuildFlurry();
            _perfectDodge = BuildPerfectDodge();
            _laser = BuildLaser();
            _bellySlam = BuildBellySlam();
            _swarmSummon = BuildSwarmSummon();
            _dodge = BuildDodge();
            _hit = BuildHit();
            _pickup = BuildPickup();
            _heal = BuildHeal();
            _bossRoar = BuildBossRoar();
            _victory = BuildVictory();
            _gameOver = BuildGameOver();
            _shopBuy = BuildShopBuy();
            _kungFuKick = BuildKungFuKick();
            _kungFuPalm = BuildKungFuPalm();
            _kungFuParry = BuildKungFuParry();
            _wallRunStep = BuildWallRunStep();
            _wallJump = BuildWallJump();
            _footstep = BuildFootstep();
            _skillCast = BuildSkillCast();
            _heavyImpact = BuildHeavyImpact();
        }

        private AudioClip BuildPunch()
        {
            const float duration = 0.16f;
            float[] buffer = NewBuffer(duration);
            float phase = 0f;
            float noiseState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float bodyEnv = Mathf.Exp(-t * 24f);
                float freq = Mathf.Lerp(170f, 55f, Mathf.Clamp01(t * 14f));
                phase += freq / SampleRate;

                float body = Mathf.Sin(phase * TwoPi) * bodyEnv;
                float noise = LowPass(ref noiseState, Noise(), 1900f) * Mathf.Exp(-t * 55f);
                float click = Mathf.Sin(t * TwoPi * 1450f) * Mathf.Exp(-t * 180f) * 0.18f;
                float sub = Mathf.Sin(phase * TwoPi * 0.5f) * bodyEnv * 0.25f;

                buffer[i] = body * 0.9f + noise * 0.55f + click + sub;
            }

            return MakeClip("SFX_Punch", buffer, 0.9f);
        }

        private AudioClip BuildFlurry()
        {
            const float duration = 0.55f;
            float[] buffer = NewBuffer(duration);
            float whooshState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float window = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / duration));
                buffer[i] += LowPass(ref whooshState, Noise(), 2600f) * window * 0.18f;
            }

            const int hitCount = 6;
            for (int hit = 0; hit < hitCount; hit++)
            {
                float startTime = 0.012f + hit * 0.078f + (float)_rng.NextDouble() * 0.01f;
                int start = Mathf.RoundToInt(startTime * SampleRate);
                int length = Mathf.RoundToInt(0.08f * SampleRate);
                float phase = 0f;

                for (int i = 0; i < length; i++)
                {
                    int index = start + i;
                    if (index >= buffer.Length) break;

                    float t = i / (float)SampleRate;
                    float env = Mathf.Exp(-t * 40f);
                    float freq = Mathf.Lerp(190f + hit * 9f, 60f, Mathf.Clamp01(t * 18f));
                    phase += freq / SampleRate;

                    float body = Mathf.Sin(phase * TwoPi) * 0.8f;
                    float slap = Noise() * 0.5f;
                    buffer[index] += (body + slap) * env * 0.45f;
                }
            }

            return MakeClip("SFX_Flurry", buffer, 0.86f);
        }

        private AudioClip BuildPerfectDodge()
        {
            const float duration = 0.85f;
            float[] buffer = NewBuffer(duration);

            // Bright rising chime: E6 -> B6 -> E7, plus a shimmering octave.
            AddTone(buffer, 0.00f, 0.12f, 1318.51f, 0.40f, WaveKind.Sine, 0.002f, 12f);
            AddTone(buffer, 0.07f, 0.14f, 1975.53f, 0.38f, WaveKind.Sine, 0.002f, 10f);
            AddTone(buffer, 0.15f, 0.22f, 2637.02f, 0.42f, WaveKind.Triangle, 0.002f, 7f);
            AddTone(buffer, 0.15f, 0.28f, 5274.04f, 0.10f, WaveKind.Sine, 0.002f, 9f);

            // Slow-motion "swooosh": a low sine sweeping down while noise washes past.
            float sweepState = 0f;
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
                float rush = LowPass(ref noiseState, Noise(), Mathf.Lerp(4200f, 900f, progress)) *
                             Mathf.Clamp01(progress / 0.04f) *
                             Mathf.Exp(-progress * 4.2f) * 0.22f;

                buffer[i] += sweep + rush;

                // Faint sub tail to sell the slow-down.
                sweepState = LowPass(ref sweepState, sweep, 280f);
                buffer[i] += sweepState * 0.35f * (1f - progress);
            }

            return MakeClip("SFX_PerfectDodge", buffer, 0.9f);
        }

        private AudioClip BuildLaser()
        {
            const float duration = 0.5f;
            float[] buffer = NewBuffer(duration);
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
                float zap = Noise() * Mathf.Exp(-t * 10f) * 0.12f;

                buffer[i] = (tone + zap) * env * 0.6f;
            }

            return MakeClip("SFX_Laser", buffer, 0.88f);
        }

        private AudioClip BuildBellySlam()
        {
            const float duration = 0.8f;
            float[] buffer = NewBuffer(duration);
            float phase = 0f;
            float squishPhase = 0f;
            float rumbleState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                float freq = Mathf.Lerp(110f, 33f, Mathf.Clamp01(t * 3f));
                freq *= 1f + 0.09f * Mathf.Sin(t * TwoPi * 7.5f) *
                        Mathf.Clamp01((t - 0.06f) * 5f);
                phase += freq / SampleRate;

                float boom = Mathf.Sin(phase * TwoPi) * Mathf.Exp(-t * 5.2f);
                float rumble = LowPass(ref rumbleState, Noise(), 420f) * Mathf.Exp(-t * 6f);

                float squishFreq = Mathf.Lerp(240f, 110f, Mathf.Clamp01(t * 2.2f));
                squishPhase += squishFreq / SampleRate;
                float squish = Mathf.Sin(squishPhase * TwoPi) * Mathf.Exp(-t * 10f) * 0.28f;

                buffer[i] = boom * 0.95f + rumble * 0.7f + squish;
            }

            return MakeClip("SFX_BellySlam", buffer, 0.95f);
        }

        private AudioClip BuildSwarmSummon()
        {
            const float duration = 1.15f;
            float[] buffer = NewBuffer(duration);

            AddMeow(buffer, 0.00f, 0.42f, 470f, 0.55f);
            AddMeow(buffer, 0.16f, 0.36f, 555f, 0.42f);
            AddMeow(buffer, 0.34f, 0.46f, 430f, 0.55f);
            AddMeow(buffer, 0.52f, 0.34f, 605f, 0.40f);
            AddMeow(buffer, 0.72f, 0.38f, 500f, 0.45f);
            AddMeow(buffer, 0.88f, 0.24f, 660f, 0.30f);

            float scurryState = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float window = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / duration));
                buffer[i] += LowPass(ref scurryState, Noise(), 3500f) * window * 0.06f;
            }

            return MakeClip("SFX_SwarmSummon", buffer, 0.86f);
        }

        private AudioClip BuildDodge()
        {
            const float duration = 0.36f;
            float[] buffer = NewBuffer(duration);
            float whooshState = 0f;
            float boingPhase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                float whoosh = LowPass(ref whooshState, Noise(), 2800f) *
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

        private AudioClip BuildHit()
        {
            const float duration = 0.32f;
            float[] buffer = NewBuffer(duration);
            float crunchState = 0f;
            float squeakPhase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                float crunch = LowPass(ref crunchState, Noise(), 3200f) *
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

        private AudioClip BuildPickup()
        {
            const float duration = 0.42f;
            float[] buffer = NewBuffer(duration);

            AddTone(buffer, 0.00f, 0.10f, 987.77f, 0.50f, WaveKind.Square, 0.003f, 9f);
            AddTone(buffer, 0.075f, 0.30f, 1318.51f, 0.45f, WaveKind.Square, 0.003f, 8f);
            AddTone(buffer, 0.075f, 0.30f, 2637.02f, 0.14f, WaveKind.Sine, 0.003f, 10f);
            AddTone(buffer, 0.075f, 0.30f, 1975.53f, 0.10f, WaveKind.Sine, 0.003f, 9f);

            float shimmerState = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                buffer[i] += LowPass(ref shimmerState, Noise(), 6000f) *
                             Mathf.Exp(-t * 14f) * 0.07f;
            }

            return MakeClip("SFX_Pickup", buffer, 0.88f);
        }

        private AudioClip BuildHeal()
        {
            const float duration = 0.8f;
            float[] buffer = NewBuffer(duration);
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f };

            for (int i = 0; i < notes.Length; i++)
            {
                float start = i * 0.10f;
                AddTone(buffer, start, 0.42f, notes[i], 0.34f, WaveKind.Sine, 0.01f, 3.6f);
                AddTone(buffer, start, 0.35f, notes[i] * 2f, 0.09f, WaveKind.Triangle, 0.01f, 5f);
            }

            AddTone(buffer, 0.34f, 0.45f, 1567.98f, 0.16f, WaveKind.Sine, 0.02f, 3f);

            float airState = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float n = Noise();
                float low = LowPass(ref airState, n, 3000f);
                float air = (n - low) * Mathf.Clamp01(t * 2f) *
                            Mathf.Clamp01((duration - t) / 0.2f) * 0.06f;
                buffer[i] += air;
            }

            return MakeClip("SFX_Heal", buffer, 0.88f);
        }

        private AudioClip BuildBossRoar()
        {
            const float duration = 1.4f;
            float[] buffer = NewBuffer(duration);
            float phase = 0f;
            float growlState = 0f;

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
                float noise = LowPass(ref growlState, Noise(), 520f) * 0.75f;

                buffer[i] = (growl + sub + formant + noise) * env;
            }

            return MakeClip("SFX_BossRoar", buffer, 0.95f);
        }

        private AudioClip BuildVictory()
        {
            const float duration = 1.95f;
            float[] buffer = NewBuffer(duration);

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

        private AudioClip BuildGameOver()
        {
            const float duration = 2.15f;
            float[] buffer = NewBuffer(duration);

            AddTone(buffer, 0.00f, 0.34f, 311.13f, 0.32f, WaveKind.Saw, 0.03f, 2.2f, 5.5f, 0.012f);
            AddTone(buffer, 0.28f, 0.34f, 293.66f, 0.32f, WaveKind.Saw, 0.02f, 2.2f, 5.5f, 0.012f);
            AddTone(buffer, 0.56f, 0.36f, 277.18f, 0.32f, WaveKind.Saw, 0.02f, 2.1f, 5.5f, 0.014f);

            int start = Mathf.RoundToInt(0.82f * SampleRate);
            int length = Mathf.RoundToInt(1.2f * SampleRate);
            float phase = 0f;
            float smoothState = 0f;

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
                buffer[index] += LowPass(ref smoothState, tone, 1500f) * env * 0.45f;
            }

            AddTone(buffer, 0.82f, 1.1f, 130.81f, 0.16f, WaveKind.Sine, 0.05f, 1.5f);

            return MakeClip("SFX_GameOver", buffer, 0.9f);
        }

        private AudioClip BuildShopBuy()
        {
            const float duration = 0.52f;
            float[] buffer = NewBuffer(duration);

            AddTone(buffer, 0.00f, 0.08f, 120f, 0.30f, WaveKind.Sine, 0.002f, 25f);
            AddTone(buffer, 0.02f, 0.09f, 1567.98f, 0.30f, WaveKind.Square, 0.002f, 11f);
            AddTone(buffer, 0.10f, 0.35f, 2093.00f, 0.25f, WaveKind.Square, 0.002f, 7f);
            AddTone(buffer, 0.10f, 0.35f, 3135.96f, 0.08f, WaveKind.Sine, 0.002f, 8f);
            AddTone(buffer, 0.10f, 0.35f, 4186.01f, 0.05f, WaveKind.Sine, 0.002f, 9f);

            float rattleState = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                buffer[i] += LowPass(ref rattleState, Noise(), 5000f) *
                             Mathf.Exp(-t * 20f) * 0.1f;
            }

            return MakeClip("SFX_ShopBuy", buffer, 0.88f);
        }

        // ------------------------------------------------------------------
        // Kung Fu (냥권) — wind-whip kick, chi palm boom, bronze gong parry
        // ------------------------------------------------------------------

        private AudioClip BuildKungFuKick()
        {
            const float duration = 0.24f;
            float[] buffer = NewBuffer(duration);
            float whooshPhase = 0f;
            float noiseState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 발차기 궤적을 그리는 바람 휘슬: 좁은 대역 노이즈가 위로 스윕한다.
                float sweep = Mathf.Lerp(900f, 3400f, Mathf.Clamp01(progress * 1.6f));
                float whistle = LowPass(ref noiseState, Noise(), sweep) *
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
            float clothState = 0f;

            for (int i = 0; i < length; i++)
            {
                int index = start + i;
                if (index >= buffer.Length) break;

                float t = i / (float)SampleRate;

                float thumpFreq = Mathf.Lerp(210f, 62f, Mathf.Clamp01(t * 26f));
                thumpPhase += thumpFreq / SampleRate;
                float thump = Mathf.Sin(thumpPhase * TwoPi) * Mathf.Exp(-t * 38f) * 0.95f;

                // "짝!" 하는 단단한 크래크: 고역 노이즈 + 금속성 사인.
                float crack = LowPass(ref crackState, Noise(), 7200f) * Mathf.Exp(-t * 120f) * 0.85f;
                snapPhase += 2350f / SampleRate;
                float snap = Mathf.Sin(snapPhase * TwoPi) * Mathf.Exp(-t * 130f) * 0.45f;

                float cloth = LowPass(ref clothState, Noise(), 1500f) * Mathf.Exp(-t * 55f) * 0.30f;

                buffer[index] += thump + crack + snap + cloth;
            }

            return MakeClip("SFX_KungFuKick", buffer, 0.92f);
        }

        private AudioClip BuildKungFuPalm()
        {
            const float duration = 0.42f;
            float[] buffer = NewBuffer(duration);

            float boomState = 0f;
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
                boomState = LowPass(ref boomState, boom, 260f);
                buffer[i] += boom * 0.72f + boomState * 0.55f;

                // 손바닥을 밀어내는 공기 마찰.
                float whoosh = LowPass(ref airState, Noise(), Mathf.Lerp(2600f, 900f, progress)) *
                               Mathf.Clamp01(t / 0.05f) *
                               Mathf.Exp(-t * 9f) * 0.34f;
                buffer[i] += whoosh;
            }

            // 중고역 충격파 크래크 (장풍이 명중하는 순간).
            int start = Mathf.RoundToInt(0.055f * SampleRate);
            int length = Mathf.RoundToInt(0.18f * SampleRate);
            float crackState = 0f;

            for (int i = 0; i < length; i++)
            {
                int index = start + i;
                if (index >= buffer.Length) break;

                float t = i / (float)SampleRate;

                float band = Noise();
                float low = LowPass(ref crackState, band, 900f);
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

        private AudioClip BuildKungFuParry()
        {
            const float duration = 0.68f;
            float[] buffer = NewBuffer(duration);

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
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float band = Noise();
                float low = LowPass(ref strikeState, band, 2400f);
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

        private AudioClip BuildWallRunStep()
        {
            const float duration = 0.16f;
            float[] buffer = NewBuffer(duration);
            float tapPhase = 0f;
            float gritState = 0f;
            float clickState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                // 발바닥이 벽돌을 긁고 지나가는 짧은 마찰.
                float grit = LowPass(ref gritState, Noise(), 3200f) * Mathf.Exp(-t * 34f) * 0.40f;

                // "톡" 하고 벽에 박히는 발소리.
                float tapFreq = Mathf.Lerp(420f, 190f, Mathf.Clamp01(t * 30f));
                tapPhase += tapFreq / SampleRate;
                float tap = Mathf.Sin(tapPhase * TwoPi) * Mathf.Exp(-t * 46f) * 0.80f;

                // 아주 짧은 고역 클릭으로 또각거리는 질감을 만든다.
                float band = Noise();
                float low = LowPass(ref clickState, band, 1800f);
                float click = (band - low) * Mathf.Exp(-t * 150f) * 0.34f;

                buffer[i] = grit + tap + click;
            }

            return MakeClip("SFX_WallRunStep", buffer, 0.82f);
        }

        private AudioClip BuildWallJump()
        {
            const float duration = 0.5f;
            float[] buffer = NewBuffer(duration);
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
                float whoosh = LowPass(ref whooshState, Noise(), sweep) *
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

        private AudioClip BuildFootstep()
        {
            const float duration = 0.13f;
            float[] buffer = NewBuffer(duration);
            float thudPhase = 0f;
            float softState = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;

                // 바닥을 딛는 낮고 부드러운 쿵.
                float thudFreq = Mathf.Lerp(150f, 68f, Mathf.Clamp01(t * 34f));
                thudPhase += thudFreq / SampleRate;
                float thud = Mathf.Sin(thudPhase * TwoPi) * Mathf.Exp(-t * 52f) * 0.85f;

                // 살짝 깔리는 저역 노이즈로 무게를 준다.
                float soft = LowPass(ref softState, Noise(), 1200f) * Mathf.Exp(-t * 70f) * 0.40f;

                buffer[i] = thud + soft;
            }

            return MakeClip("SFX_Footstep", buffer, 0.68f);
        }

        private AudioClip BuildSkillCast()
        {
            const float duration = 0.55f;
            float[] buffer = NewBuffer(duration);
            float windState = 0f;
            float chiPhase = 0f;
            float subPhase = 0f;

            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float progress = t / duration;

                // 아래에서 위로 쓸어 올라가는 바람.
                float sweep = Mathf.Lerp(420f, 5200f, Mathf.Clamp01(progress * 1.25f));
                float wind = LowPass(ref windState, Noise(), sweep) *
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

        private AudioClip BuildHeavyImpact()
        {
            const float duration = 0.85f;
            float[] buffer = NewBuffer(duration);
            float subPhase = 0f;
            float bodyPhase = 0f;
            float crunchState = 0f;
            float rumbleState = 0f;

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
                float crunch = LowPass(ref crunchState, Noise(), 7000f) * Mathf.Exp(-t * 46f) * 0.75f;

                // 잔향처럼 남는 낮은 럼블.
                float rumble = LowPass(ref rumbleState, Noise(), 320f) * Mathf.Exp(-t * 5f) * 0.50f;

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

        private float[] NewBuffer(float seconds)
        {
            return new float[Mathf.Max(16, Mathf.CeilToInt(seconds * SampleRate))];
        }

        private float Noise()
        {
            return (float)(_rng.NextDouble() * 2.0 - 1.0);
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

        private void AddMeow(float[] buffer, float startTime, float duration, float baseFreq, float gain)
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
            float[] buffer,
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
            float cutoff = Mathf.Clamp(cutoffHz, 20f, SampleRate * 0.45f);
            float alpha = 1f - Mathf.Exp(-TwoPi * cutoff / SampleRate);
            state += alpha * (input - state);
            return state;
        }

        private static void Normalize(float[] samples, float peak)
        {
            float max = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float abs = Mathf.Abs(samples[i]);
                if (abs > max) max = abs;
            }

            if (max < 0.0001f) return;

            float scale = peak / max;
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= scale;
            }
        }

        private static AudioClip MakeClip(string name, float[] samples, float peak)
        {
            Normalize(samples, peak);

            // Soft 4 ms edge fades eliminate clicks on start/stop.
            int fade = Mathf.Min(samples.Length / 4, Mathf.CeilToInt(0.004f * SampleRate));
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                samples[i] *= k;
                samples[samples.Length - 1 - i] *= k;
            }

            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
