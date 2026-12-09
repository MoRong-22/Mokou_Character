using System;
using Microsoft.Xna.Framework;

namespace Mokou_Character.SkillVisuals;

/// <summary>小范围前向追踪，转弯速度受限，保留玩家的初始瞄准。</summary>
internal static class MokouBirdSnipeMotion
{
    internal const float SeekRange = 240f, ConeCosine = 0.70f, TurnPerTick = 0.025f;

    internal static bool CanSeek(Vector2 velocity, Vector2 offset)
    {
        float distance = offset.LengthSquared();
        if (velocity.LengthSquared() < 0.01f || distance < 1f || distance > SeekRange * SeekRange) return false;
        return Vector2.Dot(Vector2.Normalize(velocity), Vector2.Normalize(offset)) >= ConeCosine;
    }

    internal static Vector2 Steer(Vector2 velocity, Vector2 offset)
    {
        float current = MathF.Atan2(velocity.Y, velocity.X);
        float desired = MathF.Atan2(offset.Y, offset.X);
        float turn = Math.Clamp(MathHelper.WrapAngle(desired - current), -TurnPerTick, TurnPerTick);
        return new Vector2(MathF.Cos(current + turn), MathF.Sin(current + turn)) * velocity.Length();
    }
}
