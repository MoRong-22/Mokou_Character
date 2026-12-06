using System;
using Microsoft.Xna.Framework;

namespace Mokou_Character.SkillVisuals;

/// <summary>火符按飞刀方式投出：固定初速沿瞄准方向飞行，随后受重力下坠。</summary>
internal static class IgniteTalismanMotion
{
    internal const float ThrowSpeed = 14f, Gravity = 0.25f, MaxFallSpeed = 16f;
    internal const int GravityDelayTicks = 12, PickupDelayTicks = 6;

    internal static Vector2 Launch(Vector2 origin, Vector2 target, int facing)
    {
        Vector2 delta = target - origin;
        float length = delta.Length();
        if (!float.IsFinite(length) || length < 0.001f)
            return new Vector2(facing < 0 ? -ThrowSpeed : ThrowSpeed, 0f);
        // 鼠标只决定投掷方向；近距离瞄准也以同样的速度出手，不计算落点抛物线。
        return delta * (ThrowSpeed / length);
    }

    internal static Vector2 Advance(Vector2 velocity, int flightTick)
    {
        if (flightTick >= GravityDelayTicks)
        {
            velocity.X *= 0.99f;
            velocity.Y = Math.Min(MaxFallSpeed, velocity.Y + Gravity);
        }
        return velocity;
    }

    /// <summary>符纸贴图顶部为前端，长轴始终沿飞行方向。</summary>
    internal static float Rotation(Vector2 velocity)
        => MathF.Atan2(velocity.Y, velocity.X) + MathHelper.PiOver2;

    internal static int AddStacks(int current, int amount)
        => (int)Math.Min(int.MaxValue, (long)Math.Max(0, current) + Math.Max(0, amount));
}
