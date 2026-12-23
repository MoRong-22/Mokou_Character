using System;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Terraria;

namespace Mokou_Character.Content.UI;

internal static class MokouSpellCardLayout
{
    internal const int Cell = 90, Rim = 43, KeyY = 51, KeyWidth = 72;
    internal static readonly Vector2 BarSize = new(Cell * SkillKeybindSystem.SlotCount, 114);

    internal static Vector2 Center(Rectangle bar, int slot)
        => new(bar.X + Cell * slot + Cell / 2, bar.Y + 46);

    internal static int HitTest(Rectangle bar, Vector2 mouse)
    {
        if (!bar.Contains(mouse.ToPoint())) return -1;
        int slot = (int)((mouse.X - bar.X) / Cell);
        if ((uint)slot >= SkillKeybindSystem.SlotCount) return -1;
        Vector2 delta = mouse - Center(bar, slot);
        bool onKey = Math.Abs(delta.X) <= KeyWidth / 2 && Math.Abs(delta.Y - KeyY) <= 11;
        return onKey || delta.LengthSquared() <= Rim * Rim ? slot : -1;
    }
}
