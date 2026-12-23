using System;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Terraria;
using Terraria.ModLoader;

namespace Mokou_Character.Content.UI;

/// <summary>人体自燃改为技能栏周围持续燃烧的进度框，颜色跟随当前妹红焰色。</summary>
[Autoload(Side = ModSide.Client)]
public sealed class SpontaneousCombustionUISystem : ModSystem
{
    private readonly CombustionSkillBarFlame flame = new();

    public override void Load()
    {
        SkillBarDrawing.DrawBackground += DrawFlame;
        SkillBarDrawing.DrawForeground += DrawProgress;
    }

    public override void Unload()
    {
        SkillBarDrawing.DrawBackground -= DrawFlame;
        SkillBarDrawing.DrawForeground -= DrawProgress;
        flame.Unload();
    }

    private static bool TryGetCharacter(SkillBarDrawContext context, out Mokou character)
    {
        character = context.Character as Mokou;
        return character?.IsSelected == true && !Main.gameMenu && !Main.hideUI && !Main.mapFullscreen
            && character.Player.active && !character.Player.dead;
    }

    private void DrawFlame(SkillBarDrawContext context)
    {
        if (!TryGetCharacter(context, out Mokou character)) return;
        flame.Draw(context.SpriteBatch, context.Bounds, context.TransformMatrix,
            Main.GlobalTimeWrappedHourly, character.SpontaneousCombustionProgress,
            character.fire_darkColor, character.fire_lightColor);
    }

    private static void DrawProgress(SkillBarDrawContext context)
    {
        if (!TryGetCharacter(context, out Mokou character)) return;
        int percent = (int)MathF.Floor(character.SpontaneousCombustionProgress * 100f + 0.0001f);
        // 两个资源分别计数，怒意可以高于八点，不把它画成有上限的进度条。
        string heat = MokouText.Format("UI.CombustionProgress", percent);
        string rage = MokouText.Format("UI.Rage", character.SelfExplosionStacks);
        var batch = context.SpriteBatch;
        Vector2 top = new(context.Bounds.Center.X, context.Bounds.Top - 42);
        Color lit = Color.Lerp(character.fire_lightColor, Color.White, .35f);
        MokouSpellCardDrawing.Label(batch, heat, top - new Vector2(46, 0), .62f, 127,
            percent >= 100 ? lit : Color.White);
        var pixel = Terraria.GameContent.TextureAssets.MagicPixel.Value;
        batch.Draw(pixel, top + new Vector2(26, 0), null, lit, MathHelper.PiOver4,
            pixel.Size() / 2f, new Vector2(5) / pixel.Size(), Microsoft.Xna.Framework.Graphics.SpriteEffects.None, 0f);
        MokouSpellCardDrawing.Label(batch, rage, top + new Vector2(79, 0), .62f, 85,
            character.SelfExplosionStacks > 0 ? new Color(255, 199, 136) : Color.LightGray);
    }
}
