using UnityEngine;

namespace Nyangrak
{
    public enum GameState
    {
        Title,
        Playing,
        Shop,
        Paused,
        BossIntro,
        Victory,
        GameOver
    }

    public enum PlayerState
    {
        Idle,
        Move,
        Jump,
        Dodge,
        Attack,
        Skill,
        Hit,
        Dead,
        WallRun
    }

    public enum CatAnimationAction
    {
        Idle,
        Run,
        Jump,
        Dodge,
        Punch1,
        Punch2,
        Punch3,
        Flurry,
        Laser,
        BellySlam,
        Hit,
        Stunned,
        Dead,
        BossWindup,
        BossCharge,
        Surrender,
        KungFuSpinKick,
        KungFuPalm,
        KungFuCraneKick,
        KungFuSweepKick,
        KungFuAirDiveKick,
        KungFuParryStance,
        KungFuHurricaneKick,
        WallRunLeft,
        WallRunRight,
        WallJump,
        DoubleJump
    }

    public interface IDamageable
    {
        bool IsAlive { get; }
        float CurrentHP { get; }
        float MaxHP { get; }
        Transform Transform { get; }
        void TakeDamage(float amount, Vector3 hitPoint, Vector3 knockbackForce = default, float stunDuration = 0f, bool isStagger = false);
    }

    /// <summary>
    /// 3D 월드 HP바 공용 인터페이스. 리플렉션 문자열 검색 대신 정적 타입 계약으로 갱신한다.
    /// </summary>
    public interface IWorldHealthBar
    {
        void SetHealth(float current, float max);
        void SetVisible(bool visible);
    }
}
