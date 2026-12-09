using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Character;
using Mokou_Character.Skill;
using Mokou_Character.SkillVisuals;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using Terraria.UI;

namespace Mokou_Character.Rendering;

/// <summary>第二段起手的扩散气浪，以及只覆盖屏幕边缘的燃烧。共用一个 Effect，不复制场景 RT。</summary>
[Autoload(Side = ModSide.Client)]
public sealed class PhoenixOverdriveEffects : ModSystem
{
    private Asset<Effect> asset;

    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        if (Main.gameMenu || Main.mapFullscreen || Main.LocalPlayer.GetModPlayer<Mokou>().ActiveOverdrive == null) return;
        int index = layers.FindIndex(layer => layer.Name == "Vanilla: Resource Bars");
        layers.Insert(index < 0 ? 0 : index, new LegacyGameInterfaceLayer("Mokou: Phoenix edge fire", DrawScreenEdge, InterfaceScaleType.None));
    }

    private bool DrawScreenEdge()
    {
        var overdrive = Main.LocalPlayer.GetModPlayer<Mokou>().ActiveOverdrive;
        if (overdrive == null || Main.screenHeight <= 0) return true;
        int age = overdrive.OverdriveAge;
        float strength = NirvanaVortexShape.Smooth(0f, 7f, age)
            * (1f - NirvanaVortexShape.Smooth(92f, MokouPhoenixPossessionSkill.OverdriveTicks, age));
        if (strength <= 0f) return true;
        Effect effect = Prepare(overdrive, "ScreenEdge", age / 60f);
        effect.Parameters["uStrength"].SetValue(strength);
        effect.Parameters["uAspect"].SetValue(Main.screenWidth / (float)Main.screenHeight);
        SpriteBatch batch = Main.spriteBatch;
        batch.End();
        try { Draw(batch, effect, Matrix.Identity, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight)); }
        finally { batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
            DepthStencilState.None, Main.Rasterizer, null, Matrix.Identity); }
        return true;
    }

    internal void DrawBurst(MokouPhoenixVortexProjectile overdrive, Vector2 feet, Matrix view)
    {
        const int duration = 19;
        int age = overdrive.OverdriveAge;
        if (age >= duration) return;
        Vector2 center = feet - new Vector2(0f, 50f);
        Draw(Main.spriteBatch, Prepare(overdrive, "Burst", age / (float)duration), view,
            new Rectangle((int)center.X - 330, (int)center.Y - 215, 660, 430));
    }

    private Effect Prepare(MokouPhoenixVortexProjectile overdrive, string technique, float time)
    {
        asset ??= ModContent.Request<Effect>("Mokou_Character/Assets/Effects/PhoenixOverdrive", AssetRequestMode.ImmediateLoad);
        Effect effect = asset.Value;
        effect.CurrentTechnique = effect.Techniques[technique];
        effect.Parameters["uTime"].SetValue(time);
        effect.Parameters["uDarkColor"].SetValue(overdrive.Dark.ToVector3());
        effect.Parameters["uLightColor"].SetValue(overdrive.Light.ToVector3());
        return effect;
    }

    private static void Draw(SpriteBatch batch, Effect effect, Matrix view, Rectangle area)
    {
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone, effect, view);
        try { batch.Draw(TextureAssets.MagicPixel.Value, area, Color.White); }
        finally { batch.End(); }
    }
}
