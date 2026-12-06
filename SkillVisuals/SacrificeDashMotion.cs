using System;
using Microsoft.Xna.Framework;

namespace Mokou_Character.SkillVisuals;

/// <summary>舍身击的位移节奏。先起步、保持速度、最后制动；离散速度积分恰好等于指定距离。</summary>
internal static class SacrificeDashMotion
{
    internal const int TravelTicks = 40, PoseInTicks = 5, ReleaseTicks = 8;
    internal const int ChainReleaseTick = 2, InputBufferTicks = 10;
    private static readonly float WeightSum = SumWeights();

    internal static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float Weight(int tick)
    {
        float launch = MathHelper.Lerp(0.30f, 1f, Smooth(tick / 4f));
        float brake = MathHelper.Lerp(1f, 0.12f, Smooth((tick - (TravelTicks - 11)) / 10f));
        return launch * brake;
    }

    private static float SumWeights()
    {
        float sum = 0f;
        for (int i = 0; i < TravelTicks; i++) sum += Weight(i);
        return sum;
    }

    /// <summary>每帧实际位移，不受屏幕刷新率影响；末帧保留少量惯性衔接原版移动。</summary>
    internal static float SpeedAt(int tick, float distance)
        => (uint)tick < TravelTicks ? Math.Max(0f, distance) * Weight(tick) / WeightSum : 0f;
}

/// <summary>只保存最近一次按键及当时目标，过期丢弃；消耗生命和次数由真正起手时结算。</summary>
internal sealed class SacrificeDashInputBuffer
{
    private int expiresAt = -1;
    private Vector2 target;
    internal void Clear() => expiresAt = -1;
    internal void Push(Vector2 worldTarget, int tick)
    {
        target = worldTarget;
        expiresAt = tick + SacrificeDashMotion.InputBufferTicks;
    }
    internal bool TryTake(int tick, out Vector2 worldTarget)
    {
        worldTarget = target;
        bool valid = expiresAt >= tick;
        Clear();
        return valid;
    }
}
