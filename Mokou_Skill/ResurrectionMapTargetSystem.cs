using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameInput;
using Terraria.Map;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

[Autoload(Side = ModSide.Client)]
public sealed class ResurrectionMapTargetSystem : ModSystem
{
    private MapOverlayDrawContext displayedMap;

    public override void PreDrawMapIconOverlay(IReadOnlyList<IMapLayer> layers, MapOverlayDrawContext context)
    {
        if (Main.mapFullscreen) displayedMap = context;
    }

    public override void PostUpdateInput()
    {
        if (!Main.mapFullscreen || Main.resetMapFull) displayedMap = default;
    }

    public override void OnWorldUnload() => displayedMap = default;

    internal bool TryGetTarget(out Vector2 worldCenter)
    {
        worldCenter = default;
        if (!Main.mapFullscreen || !Main.mapEnabled || !Main.mapReady || Main.resetMapFull
            || !(displayedMap.MapScale > 0f)) return false;

        // 按键时读取游戏光标，用已画出的地图反算，与原版地图标记使用同一坐标系。
        Vector2 cursor = new(PlayerInput.MouseX, PlayerInput.MouseY);
        Vector2 tile = displayedMap.MapPosition + (cursor - displayedMap.MapOffset) / displayedMap.MapScale;
        worldCenter = tile * 16f;
        return true;
    }
}
