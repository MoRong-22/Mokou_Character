using System;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Character;
using Mokou_Character.Skill;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using static Mokou_Character.Content.UI.MokouSpellCardDrawing;
using static Mokou_Character.Content.UI.MokouSpellCardLayout;

namespace Mokou_Character.Content.UI;

[Autoload(Side = ModSide.Client)]
public sealed class MokouSpellCardUISystem : ModSystem
{
    private readonly MokouSpellCardStyle style = new();
    public override void Load() => SkillBarDrawing.RegisterStyle<Mokou>(style);
    public override void Unload()
    {
        SkillBarDrawing.UnregisterStyle<Mokou>();
        style.Unload();
    }
}

internal sealed class MokouSpellCardStyle : ISkillBarStyle
{
    private readonly MokouSpellCardDrawing drawing = new();
    public Vector2 Size => BarSize;
    public int HitTest(Rectangle bounds, Vector2 mouse) => MokouSpellCardLayout.HitTest(bounds, mouse);

    public void Draw(SkillBarDrawContext context)
    {
        if (context.Character is not Mokou owner) return;
        var batch = context.SpriteBatch;
        Color flame = owner.fire_lightColor;
        for (int i = 0; i < SkillKeybindSystem.SlotCount; i++)
        {
            var skill = owner.GetEquippedSkill(i);
            var content = MokouSpellCardContent.For(skill);
            var center = Center(context.Bounds, i);
            bool active = skill?.IsActive == true;
            bool cooling = !active && skill?.CooldownRemaining > 0;
            bool hover = context.HoveredSlot == i;
            drawing.Draw(batch, center, content, active, hover, cooling, flame);
            if (cooling)
                Label(batch, (MathF.Ceiling(skill.CooldownRemaining / 6f) / 10f).ToString("0.0"), center, .82f, 46, Color.White);
            if (skill is MokouSacrificeStrikeSkill { IsActive: true, RemainingDashes: > 0 } dash)
                Label(batch, dash.RemainingDashes.ToString(), center + new Vector2(19, 18), .65f, 20, Color.White);
            else if (skill?.MaxCount > 1)
                Label(batch, skill.Count + "/" + skill.MaxCount, center + new Vector2(15, 17), .5f, 30, Color.White);

            Color accent = content.Icon switch
            {
                Emblem.Empty => new Color(149, 133, 140),
                Emblem.Orbit or Emblem.Cross => new Color(137, 220, 255),
                Emblem.Reflection or Emblem.Counter or Emblem.Rebirth => new Color(255, 165, 160),
                _ => new Color(255, 195, 120)
            };
            var key = center + new Vector2(0, KeyY);
            DrawKey(batch, i, key, content.LifeCost, owner, hover ? Color.White : accent);
            if (active || cooling)
            {
                float fraction = active ? 1 - skill.Progress : 1 - skill.CooldownRemaining / (float)Math.Max(1, skill.Info.CooldownTicks);
                var bar = new Rectangle((int)key.X - 35, (int)key.Y + 7, (int)MathF.Ceiling(70 * Math.Clamp(fraction, 0, 1)), 2);
                if (bar.Width > 0) batch.Draw(TextureAssets.MagicPixel.Value, bar, active ? Color.Lerp(flame, Color.White, .3f) : accent);
            }
        }
    }

    private void DrawKey(SpriteBatch batch, int slot, Vector2 center, int cost, Mokou owner, Color accent)
    {
        string label = "—";
        if (slot < SkillKeybindSystem.SlotKeys.Count)
        {
            var keys = SkillKeybindSystem.SlotKeys[slot].GetAssignedKeys();
            if (keys.Count > 0) label = string.Join(" / ", keys);
        }
        var pixel = TextureAssets.MagicPixel.Value;
        var rect = new Rectangle((int)center.X - KeyWidth / 2, (int)center.Y - 10, KeyWidth, 20);
        batch.Draw(pixel, rect, accent);
        rect.Inflate(-1, -1);
        batch.Draw(pixel, rect, new Color(29, 20, 35));
        if (cost == 0)
        {
            Label(batch, label, center, .55f, KeyWidth - 6, Color.White);
            return;
        }
        bool affordable = owner.CanSpendSkillLife(cost);
        Label(batch, label, center - new Vector2(21, 0), .55f, 25, Color.White);
        batch.Draw(pixel, new Rectangle((int)center.X - 7, (int)center.Y - 6, 1, 12), accent * .55f);
        drawing.Heart(batch, center + new Vector2(2, 0), affordable);
        Label(batch, cost.ToString(), center + new Vector2(21, 0), .51f, 24,
            affordable ? new Color(255, 224, 204) : new Color(255, 103, 107));
    }

    internal void Unload() => drawing.Unload();
}
