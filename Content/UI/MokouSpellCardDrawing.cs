using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using ReLogic.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace Mokou_Character.Content.UI;

// 图集为预乘透明度，沿用当前 UI 批次。图标、冷却遮罩及星芒共用同一纹理。
internal sealed class MokouSpellCardDrawing
{
    private const int Tile = 176;
    private Asset<Texture2D> asset;
    private Texture2D Atlas => (asset ??= ModContent.Request<Texture2D>("Mokou_Character/Assets/UI/MokouSkillRings",
        AssetRequestMode.ImmediateLoad)).Value;

    private static Rectangle Region(Emblem icon)
        => new((int)icon % 4 * Tile, (int)icon / 4 * Tile, Tile, Tile);

    internal void Draw(SpriteBatch batch, Vector2 center, MokouSpellCardContent content,
        bool active, bool hovered, bool cooling, Color flame)
    {
        float scale = hovered ? .52f : .5f;
        var source = Region(content.Icon);
        var origin = new Vector2(Tile / 2);
        batch.Draw(Atlas, center, source, cooling ? Color.LightGray : Color.White, 0, origin, scale, SpriteEffects.None, 0);
        if (cooling)
            batch.Draw(Atlas, center, Region(Emblem.Shade), Color.White * .8f, 0, origin, scale, SpriteEffects.None, 0);
        if (!hovered && !active && (!content.Enhanced || cooling)) return;

        float time = Main.GlobalTimeWrappedHourly;
        float light = active ? .26f + .1f * MathF.Sin(time * 8) : hovered ? .14f : .07f + .05f * MathF.Sin(time * 4);
        batch.Draw(Atlas, center, source, new Color(255, 255, 255, 0) * light, 0, origin, scale, SpriteEffects.None, 0);
        if (!active && (!content.Enhanced || cooling)) return;

        // 星芒在内圈游走，施放时加速。只取格子中部，小心避开左上角的生命标志。
        var spark = Region(Emblem.Spark);
        spark.Inflate(-36, -36);
        var color = Color.Lerp(flame, Color.White, .66f);
        float angle = time * (active ? 5f : 1.5f);
        for (int i = 0; i < 2; i++)
        {
            var point = center + (angle + i * MathHelper.Pi).ToRotationVector2() * (54 * scale);
            batch.Draw(Atlas, point, spark, color, 0, new Vector2(spark.Width / 2), i == 0 ? .36f : .22f, SpriteEffects.None, 0);
        }
    }

    internal void Heart(SpriteBatch batch, Vector2 center, bool affordable)
    {
        var cell = Region(Emblem.Spark);
        batch.Draw(Atlas, center, new Rectangle(cell.X + 2, cell.Y + 2, 32, 32),
            affordable ? Color.White : Color.LightGray, 0, new Vector2(16), .48f, SpriteEffects.None, 0);
    }

    internal static void Label(SpriteBatch batch, string text, Vector2 center, float scale, float width, Color color)
    {
        var size = FontAssets.MouseText.Value.MeasureString(text);
        scale = Math.Min(scale, width / Math.Max(1, size.X));
        Utils.DrawBorderString(batch, text, center, color, scale, .5f, .5f);
    }

    internal void Unload() => asset = null;
}
