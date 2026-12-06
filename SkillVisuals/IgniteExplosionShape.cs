using System;
using Microsoft.Xna.Framework;

namespace Mokou_Character.SkillVisuals;

/// <summary>点燃自爆的尺寸与百分比伤害；不依赖玩家状态或图形设备。</summary>
internal static class IgniteExplosionShape
{
    // 施法锚点位于玩家脚下，光束向上、向下各延伸相同距离。
    internal const int HalfHeight = 2400;
    internal const int Height = HalfHeight * 2;
    internal const int Lifetime = 5 * 60;
    internal const int FirstHitTick = 8, LastHitTick = 12;
    internal static float HalfWidth(int playerWidth) => Math.Max(1, playerWidth) * 5f;
    internal static bool IsDamageTick(int age) => age >= FirstHitTick && age <= LastHitTick;
    // 使用 double 中间值防止高血量敌人溢出；只计算一次，不随光柱帧数重复扣血。
    internal static int Damage(int maximumLife, bool empowered, float empowermentMultiplier)
        => (int)Math.Clamp(Math.Floor(Math.Max(1, maximumLife) * 0.1d
            * (empowered ? empowermentMultiplier : 1d)), 1d, int.MaxValue);
    internal static Rectangle Hitbox(Vector2 anchor, float halfWidth)
        => new((int)MathF.Floor(anchor.X - halfWidth), (int)MathF.Floor(anchor.Y - HalfHeight),
            (int)MathF.Ceiling(halfWidth * 2f), Height);
}
