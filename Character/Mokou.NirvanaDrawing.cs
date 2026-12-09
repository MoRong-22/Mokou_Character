using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.SkillVisuals;
using Mokou_Character.Skill;
using Mokou_Character.Rendering;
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
    private MokouPhoenixVortexProjectile trackedOverdrive;
    private int trackedOverdriveIdentity;

    internal void TrackOverdrive(MokouPhoenixVortexProjectile vortex)
    {
        trackedOverdrive = vortex;
        trackedOverdriveIdentity = vortex.Projectile.identity;
    }

    internal MokouPhoenixVortexProjectile ActiveOverdrive
        => IsSelected && !IsNirvana && !Player.dead && trackedOverdrive is { IsOverdrive: true } effect
           && effect.Projectile.active && effect.Projectile.owner == Player.whoAmI
           && effect.Projectile.identity == trackedOverdriveIdentity
           && ReferenceEquals(effect.Projectile.ModProjectile, effect) ? effect : null;

    /// <summary>共用资产仅首次请求；两个方向的绘制使用同一时间快照，角色插在前后火焰之间。</summary>
    private void DrawNirvanaVortexSide(bool front)
    {
        nirvanaVortexEffect ??= ModContent.Request<Effect>(
            "Mokou_Character/Assets/Effects/NirvanaVortex", AssetRequestMode.ImmediateLoad);
        nirvanaVortexNoise ??= ModContent.Request<Texture2D>(
            "Mokou_Character/Assets/Effects/NirvanaVortexNoise", AssetRequestMode.ImmediateLoad);
        nirvanaGatherSpark ??= ModContent.Request<Texture2D>(
            "Mokou_Character/Assets/Effects/NirvanaGatherSpark", AssetRequestMode.ImmediateLoad);
        var overdrive = ActiveOverdrive;
        var frame = overdrive?.Frame ?? NirvanaVortexShape.Evaluate(PhoenixEffectElapsed, PhoenixEffectDuration);
        Vector2 feet = Player.Bottom - Main.screenPosition;
        Matrix view = Main.GameViewMatrix.TransformationMatrix;
        NirvanaVortexDrawing.DrawSide(Main.spriteBatch, nirvanaVortexEffect.Value, nirvanaVortexNoise.Value,
            nirvanaGatherSpark.Value, TextureAssets.MagicPixel.Value, feet, view, frame,
            overdrive?.Dark ?? fire_darkColor, overdrive?.Light ?? fire_lightColor,
            front, overdrive == null ? 1f : MokouPhoenixVortexProjectile.OverdriveScale, gather: overdrive == null);
        if (front && overdrive != null)
            ModContent.GetInstance<PhoenixOverdriveEffects>().DrawBurst(overdrive, feet, view);
    }
}
