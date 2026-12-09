using System;
using Microsoft.Xna.Framework;

namespace Mokou_Character.SkillVisuals;

/// <summary>龙卷绘制、火星和伤害共用的计时与空间参数；长度计算不申请图形资源。</summary>
internal static class NirvanaVortexShape
{
    internal const float Height = 280f, HalfWidth = 170f;
    internal const float CameraDistance = 3.5f, HalfHeight = 1.2f;
    internal const float PixelsPerUnit = Height / (HalfHeight * 2f);
    internal const int GatherSparkCount = 48, BurstSparkCount = 32;
    internal const float FormationEnd = 2f / 3f, BurstStart = 0.95f;

    internal readonly record struct Frame(float Time, float Progress, float Spin,
        float Formation, float Expansion, float Burst);

    internal static float Smooth(float a, float b, float value)
    {
        float t = MathHelper.Clamp((value - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float SpeedIntegral(float p, float a, float b)
    {
        float x = MathHelper.Clamp((p - a) / (b - a), 0f, 1f);
        return (b - a) * (x * x * x - 0.5f * x * x * x * x) + Math.Max(p - b, 0f);
    }

    internal static Frame Evaluate(float elapsed, float duration)
    {
        float p = duration > 0f ? MathHelper.Clamp(elapsed / duration, 0f, 1f) : 1f;
        float burst = MathHelper.Clamp((p - BurstStart) / (1f - BurstStart), 0f, 1f);
        float spin = Math.Max(duration, 0f) * (1.4f * p
            + 0.7f * SpeedIntegral(p, 0.30f, FormationEnd)
            + 1.0f * SpeedIntegral(p, FormationEnd, 0.90f));
        float expansion = 1f + 0.10f * Smooth(0.72f, BurstStart, p)
            + 0.60f * burst * (2f - burst);
        return new Frame(elapsed, p, spin, Smooth(0.12f, FormationEnd, p), expansion, burst);
    }

    internal static Frame EvaluateOverdrive(float elapsed, float duration)
    {
        Frame frame = Evaluate(elapsed, duration);
        return frame with { Time = elapsed * 1.8f, Spin = 5f + frame.Spin * 2.2f,
            Formation = Smooth(0f, 0.10f, elapsed) };
    }

    /// <summary>随高度轻微摆动，脚底锚定；对应 FX 中的 Center。</summary>
    internal static float Center(float height, float spin)
    {
        float h = MathHelper.Clamp(height, 0f, 1f);
        return Smooth(0f, 0.16f, h) * h
            * (MathF.Sin(h * 6f - spin * 0.35f) * 0.035f + MathF.Sin(h * 10f + spin * 0.20f) * 0.015f);
    }

    internal static Vector2 Project(Vector3 point, float spin)
    {
        float scale = CameraDistance / (CameraDistance - point.Z);
        float screenHeight = point.Y * scale / (HalfHeight * 2f);
        return new Vector2(point.X * scale + Center(screenHeight, spin), -point.Y * scale) * PixelsPerUnit;
    }

    private static float Seed(int index, int salt)
    {
        uint x = unchecked((uint)(index * 374761393 + salt * 668265263));
        x = unchecked((x ^ (x >> 13)) * 1274126177u);
        return ((x ^ (x >> 16)) & 0x00ffffff) / 16777216f;
    }

    /// <summary>火星先在外围显现，再绕轴收进风眼；轨迹直接由时间求出，不生成 Dust/Projectile。</summary>
    internal static bool GatherSpark(int index, Frame frame, out Vector3 point, out float opacity, out float size)
    {
        float a = Seed(index, 1), b = Seed(index, 2), c = Seed(index, 3);
        float start = 0.005f + a * 0.25f;
        float life = (frame.Progress - start) / (0.30f + b * 0.10f);
        point = default; opacity = 0f; size = 1.7f + c * 1.8f;
        if (life <= 0f || life >= 1f) return false;
        float inward = Smooth(0.12f, 1f, life);
        float radius = MathHelper.Lerp(1.25f + c * 0.42f, 0.05f + b * 0.10f, inward);
        float angle = b * MathHelper.TwoPi + life * (1.15f + a * 0.45f) * MathHelper.TwoPi;
        float height = MathHelper.Lerp(0.08f + c * 0.56f, 0.18f + a * 0.68f, inward);
        point = new Vector3(MathF.Cos(angle) * radius, height * HalfHeight * 2f, MathF.Sin(angle) * radius);
        opacity = Smooth(0f, 0.12f, life) * (1f - Smooth(0.84f, 1f, life));
        return true;
    }

    /// <summary>结束时有限数量的余烬向外炸散，随本次动画结束归零。</summary>
    internal static bool BurstSpark(int index, Frame frame, out Vector3 point, out float opacity, out float size)
    {
        float b = frame.Burst;
        point = default; opacity = 0f; size = 1.8f + Seed(index, 7) * 1.5f;
        if (b <= 0f || b >= 1f) return false;
        float angle = Seed(index, 4) * MathHelper.TwoPi + b * 0.5f;
        float travel = b * (2f - b);
        float radius = 0.40f + travel * (0.70f + Seed(index, 5) * 0.35f);
        float height = 0.08f + Seed(index, 6) * 0.77f + travel * 0.07f;
        point = new Vector3(MathF.Cos(angle) * radius, height * HalfHeight * 2f, MathF.Sin(angle) * radius);
        opacity = Smooth(0f, 0.12f, b) * (1f - Smooth(0.20f, 1f, b));
        return true;
    }

    /// <summary>实体风柱从内焰开始成型时才有伤害；外围汇聚火星只是视觉。</summary>
    internal static bool HasBody(float progress) => progress >= 0.30f && progress < 0.98f;

    /// <summary>投影后的有效顶部。细碎火舌不逐像素参与碰撞，取外层的连续包络。</summary>
    internal static float VisibleHeight(Frame frame)
    {
        float outerRadius = 0.5f * frame.Expansion;
        return 0.98f * CameraDistance / (CameraDistance - outerRadius * MathF.Sqrt(2.2f));
    }

    internal static void CrossSection(float height, Frame frame, float size, out float center, out float radius)
    {
        float unit = size * PixelsPerUnit;
        center = Center(height, frame.Spin) * unit;
        radius = 0f;
        float r = 0.5f * frame.Expansion;
        float maxDepth = r * MathF.Sqrt(2.2f);
        float screenY = height * HalfHeight * 2f;
        // 在当前屏幕高度求前后深度切片的最大投影半径，与 FX 的腰形方程相同。
        for (int i = 0; i <= 24; i++)
        {
            float z = MathHelper.Lerp(-maxDepth, maxDepth, i / 24f);
            float scale = CameraDistance / (CameraDistance - z);
            float y = screenY / scale;
            if (y < 0f || y > HalfHeight * 2f) continue;
            float waist = (y - HalfHeight) / HalfHeight;
            float xSquared = r * r * (1f + 1.2f * waist * waist) - z * z;
            if (xSquared >= 0f) radius = Math.Max(radius, MathF.Sqrt(xSquared) * scale * unit);
        }
        if (radius > 0f) radius += 2f; // 覆盖离散取样误差。
    }
}
