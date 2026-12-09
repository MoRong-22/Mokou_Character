using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Mokou_Character.SkillVisuals;

/// <summary>局部三层龙卷与汇聚火星；调用时 SpriteBatch 必须处于未 Begin 状态，返回后同样不保留批次。</summary>
internal static class NirvanaVortexDrawing
{
    // 画布留白容纳外围火星及结束余烬，不扩张伤害区域。
    internal const int Width = 560, Height = 480, TopOffset = 390;
    private static readonly float[] ShellRadii = { 0.5f, 0.39f, 0.27f };

    internal static void DrawSide(SpriteBatch batch, Effect effect, Texture2D noise, Texture2D spark,
        Texture2D pixel, Vector2 feet, Matrix view, NirvanaVortexShape.Frame frame, Color dark, Color light, bool front, float size = 1f, bool gather = true)
    {
        if (frame.Progress <= 0f || frame.Progress >= 1f) return;
        GraphicsDevice device = batch.GraphicsDevice;
        Texture previousNoise = device.Textures[1];
        SamplerState previousSampler = device.SamplerStates[1];
        try
        {
            // 后面的火星先画，前面的余烬最后画，玩家可以插在两次调用之间。
            if (!front && (gather || frame.Burst > 0f)) DrawSparks(batch, spark, feet, view, frame, dark, light, front, size);
            if (frame.Formation > 0f)
            {
                effect.Parameters["uNoiseTexture"].SetValue(noise);
                effect.Parameters["uTime"].SetValue(frame.Time);
                effect.Parameters["uProgress"].SetValue(frame.Progress);
                effect.Parameters["uSpin"].SetValue(frame.Spin);
                effect.Parameters["uFormation"].SetValue(frame.Formation);
                effect.Parameters["uExpansion"].SetValue(frame.Expansion);
                effect.Parameters["uBurst"].SetValue(frame.Burst);
                effect.Parameters["uLayer"].SetValue(front ? 1f : -1f);
                effect.Parameters["uDarkColor"].SetValue(dark.ToVector3());
                effect.Parameters["uLightColor"].SetValue(light.ToVector3());
                effect.Parameters["uCanvas"].SetValue(new Vector4(Width / 340f, Height / 280f,
                    (170f - Width / 2f) / 340f, (280f - TopOffset) / 280f));
                Rectangle area = new((int)(feet.X - Width * size * 0.5f), (int)(feet.Y - TopOffset * size),
                    (int)(Width * size), (int)(Height * size));
                batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp,
                    DepthStencilState.None, RasterizerState.CullNone, effect, view);
                try
                {
                    for (int step = 0; step < ShellRadii.Length; step++)
                    {
                        int layer = front ? 2 - step : step;
                        effect.Parameters["uShellRadius"].SetValue(ShellRadii[layer]);
                        effect.Parameters["uShellIndex"].SetValue((float)layer);
                        batch.Draw(pixel, area, Color.White);
                    }
                }
                finally { batch.End(); }
            }
            if (front && (gather || frame.Burst > 0f)) DrawSparks(batch, spark, feet, view, frame, dark, light, front, size);
        }
        finally
        {
            device.Textures[1] = previousNoise;
            device.SamplerStates[1] = previousSampler;
        }
    }

    private static void DrawSparks(SpriteBatch batch, Texture2D texture, Vector2 feet, Matrix view,
        NirvanaVortexShape.Frame frame, Color dark, Color light, bool front, float modelScale)
    {
        if (frame.Progress >= NirvanaVortexShape.FormationEnd && frame.Burst <= 0f) return;
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, null, view);
        try
        {
            bool burst = frame.Burst > 0f;
            int count = burst ? NirvanaVortexShape.BurstSparkCount : NirvanaVortexShape.GatherSparkCount;
            for (int i = 0; i < count; i++)
            {
                bool visible = Point(i, frame, burst, out Vector3 head, out float opacity, out float size);
                if (!visible || opacity < 0.001f) continue;
                Vector2 position = feet + NirvanaVortexShape.Project(head, frame.Spin) * modelScale;
                // 尾部也按各自深度分前后，过风眼时不会整条轨迹突然换层。
                Vector3 previous = head;
                for (int tail = 1; tail <= 5; tail++)
                {
                    float age = tail * 0.006f;
                    var past = frame with {
                        Progress = Math.Max(0f, frame.Progress - age),
                        Burst = Math.Max(0f, frame.Burst - tail * 0.025f)
                    };
                    if (!Point(i, past, burst, out Vector3 point, out _, out _)) break;
                    if (((point.Z + previous.Z) >= 0f) == front)
                    {
                        Vector2 from = feet + NirvanaVortexShape.Project(point, frame.Spin) * modelScale;
                        Vector2 to = feet + NirvanaVortexShape.Project(previous, frame.Spin) * modelScale;
                        float alpha = opacity * (1f - tail / 6f) * 0.62f;
                        DrawStreak(batch, texture, from, to, size * 0.65f,
                            Color.Lerp(dark, light, 0.65f) * alpha);
                    }
                    previous = point;
                }
                if ((head.Z >= 0f) != front) continue;
                float scale = NirvanaVortexShape.CameraDistance / (NirvanaVortexShape.CameraDistance - head.Z);
                Vector2 origin = new(texture.Width * 0.5f, texture.Height * 0.5f);
                Vector2 glowSize = new(size * 3.2f * scale);
                batch.Draw(texture, position, null, light * (opacity * 0.38f), 0f, origin,
                    glowSize / new Vector2(texture.Width, texture.Height), SpriteEffects.None, 0f);
                Vector2 coreSize = new(size * 1.65f * scale);
                batch.Draw(texture, position, null, Color.Lerp(light, Color.White, 0.25f) * opacity, 0f, origin,
                    coreSize / new Vector2(texture.Width, texture.Height), SpriteEffects.None, 0f);
            }
        }
        finally { batch.End(); }
    }

    private static bool Point(int index, NirvanaVortexShape.Frame frame, bool burst,
        out Vector3 point, out float opacity, out float size)
        => burst ? NirvanaVortexShape.BurstSpark(index, frame, out point, out opacity, out size)
                 : NirvanaVortexShape.GatherSpark(index, frame, out point, out opacity, out size);

    private static void DrawStreak(SpriteBatch batch, Texture2D texture, Vector2 from, Vector2 to, float width, Color color)
    {
        Vector2 delta = to - from;
        float length = delta.Length();
        if (length <= 0.001f) return;
        batch.Draw(texture, (from + to) * 0.5f, null, color, MathF.Atan2(delta.Y, delta.X),
            new Vector2(texture.Width, texture.Height) * 0.5f,
            new Vector2(length + width * 2f, width * 2f) / new Vector2(texture.Width, texture.Height),
            SpriteEffects.None, 0f);
    }
}
