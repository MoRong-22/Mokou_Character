using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.SkillVisuals;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace Mokou_Character.Character;

public partial class Mokou
{
    private Asset<Effect> nirvanaVortexEffect;
    private Asset<Texture2D> nirvanaVortexNoise;
    private Asset<Texture2D> nirvanaGatherSpark;

    /// <summary>共用资产仅首次请求；两个方向的绘制使用同一时间快照，角色插在前后火焰之间。</summary>
    private void DrawNirvanaVortexSide(bool front)
    {
        nirvanaVortexEffect ??= ModContent.Request<Effect>(
            "Mokou_Character/Assets/Effects/NirvanaVortex", AssetRequestMode.ImmediateLoad);
        nirvanaVortexNoise ??= ModContent.Request<Texture2D>(
            "Mokou_Character/Assets/Effects/NirvanaVortexNoise", AssetRequestMode.ImmediateLoad);
        nirvanaGatherSpark ??= ModContent.Request<Texture2D>(
            "Mokou_Character/Assets/Effects/NirvanaGatherSpark", AssetRequestMode.ImmediateLoad);
        var frame = NirvanaVortexShape.Evaluate(PhoenixEffectElapsed, PhoenixEffectDuration);
        NirvanaVortexDrawing.DrawSide(Main.spriteBatch, nirvanaVortexEffect.Value, nirvanaVortexNoise.Value,
            nirvanaGatherSpark.Value, TextureAssets.MagicPixel.Value, Player.Bottom - Main.screenPosition,
            Main.GameViewMatrix.TransformationMatrix, frame, fire_darkColor, fire_lightColor, front);
    }
}
