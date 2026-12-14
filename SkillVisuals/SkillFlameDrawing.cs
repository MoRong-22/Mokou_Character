using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ModLoader;
using Terraria.GameContent;

namespace Mokou_Character.SkillVisuals;

/// <summary>技能共用的局部火焰与线段绘制。</summary>
internal static class SkillFlameDrawing
{
    // 火鸟和符焰使用局部坐标，沿出射方向旋转。Effect 由调用方缓存，不持有静态纹理。
    internal static void Plume(ref Asset<Effect> asset, string technique, Vector2 center, Vector2 size,
        Vector2 origin, float angle, float time, Color dark, Color light, float opacity)
    {
        if (opacity <= 0f) return;
        asset ??= ModContent.Request<Effect>("Mokou_Character/Assets/Effects/FireFlame", AssetRequestMode.ImmediateLoad);
        Effect effect = asset.Value;
        effect.CurrentTechnique = effect.Techniques[technique];
        effect.Parameters["uTime"].SetValue(time);
        effect.Parameters["uDarkColor"].SetValue(dark.ToVector3());
        effect.Parameters["uLightColor"].SetValue(light.ToVector3());
        Texture2D pixel = TextureAssets.MagicPixel.Value;
        SpriteBatch batch = Main.spriteBatch;
        batch.End();
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, effect, Main.GameViewMatrix.TransformationMatrix);
        try
        {
            batch.Draw(pixel, center - Main.screenPosition, null, Color.White * opacity, angle,
                pixel.Size() * origin, size / pixel.Size(), SpriteEffects.None, 0f);
        }
        finally
        {
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
        }
    }

    internal static void Stroke(Vector2 from, Vector2 to, float width, Color dark, Color light, float opacity)
    {
        if (width <= 0 || opacity <= 0) return;
        Line(from, to, width, dark * opacity);
        Line(from, to, width * 0.6f, Color.Lerp(dark, light, 0.55f) * opacity);
        Line(from, to, width * 0.22f, new Color(light.R, light.G, light.B, 0) * opacity);
    }

    internal static void Line(Vector2 from, Vector2 to, float width, Color color)
    {
        Vector2 delta = to - from;
        if (delta.LengthSquared() < 0.001f) return;
        Texture2D pixel = TextureAssets.MagicPixel.Value;
        Main.EntitySpriteDraw(pixel, from - Main.screenPosition, null, color, delta.ToRotation(),
            new Vector2(0, pixel.Height * 0.5f),
            new Vector2((delta.Length() + 0.6f) / pixel.Width, width / pixel.Height), SpriteEffects.None);
    }
}
