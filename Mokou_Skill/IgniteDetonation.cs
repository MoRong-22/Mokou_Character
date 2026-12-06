using System.IO;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>自爆层数由服务器扣除；确认成功后全体客户端接收同一束光柱。</summary>
internal static class IgniteDetonation
{
    internal const byte RequestPacket = 4, ResultPacket = 5;

    internal static void Request(Mokou character, int serial, bool empowered, Color dark, Color light)
    {
        ModPacket packet = character.Mod.GetPacket();
        packet.Write(RequestPacket);
        packet.Write(serial);
        packet.Write(empowered);
        packet.Write(dark.PackedValue);
        packet.Write(light.PackedValue);
        packet.Send();
    }

    internal static MokouIgniteSkill FindSkill(Mokou character)
    {
        foreach (var skill in character.Skills)
            if (skill is MokouIgniteSkill ignite) return ignite;
        return null;
    }

    internal static bool TryCreate(Mokou character, bool empowered, Color dark, Color light)
    {
        Player player = character.Player;
        if (Main.netMode == NetmodeID.MultiplayerClient || !player.active || player.dead
            || !character.IsSelected || character.SelfExplosionStacks < MokouIgniteSkill.DetonationStacks) return false;
        float halfWidth = IgniteExplosionShape.HalfWidth(player.width);
        Vector2 center = player.Bottom;
        int index = Projectile.NewProjectile(player.GetSource_FromThis("CharacterSkill:" + MokouIgniteSkill.SkillId),
            center, Vector2.Zero, ModContent.ProjectileType<MokouIgniteExplosionProjectile>(), 1, 0f,
            player.whoAmI, 0f, empowered ? 1f : 0f, halfWidth);
        if ((uint)index >= Main.maxProjectiles || !Main.projectile[index].active
            || Main.projectile[index].ModProjectile is not MokouIgniteExplosionProjectile explosion) return false;
        // 生成失败不扣层；服务器和单机在同一线程完成检查与扣除。
        if (!character.TrySpendSelfExplosionStacks(MokouIgniteSkill.DetonationStacks))
        {
            Main.projectile[index].Kill();
            return false;
        }
        explosion.SetColors(dark, light);
        explosion.BeginChannel(player.direction);
        Main.projectile[index].netUpdate = true;
        return true;
    }

    internal static void Handle(Mod mod, byte message, BinaryReader reader, int sender)
    {
        int serial = reader.ReadInt32();
        if (message == ResultPacket)
        {
            bool accepted = reader.ReadBoolean();
            if (Main.netMode == NetmodeID.MultiplayerClient)
                FindSkill(Main.LocalPlayer.GetModPlayer<Mokou>())?.ReceiveDetonationResult(serial, accepted);
            return;
        }
        bool empowered = reader.ReadBoolean();
        Color dark = new() { PackedValue = reader.ReadUInt32() };
        Color light = new() { PackedValue = reader.ReadUInt32() };
        if (Main.netMode != NetmodeID.Server || (uint)sender >= Main.maxPlayers) return;
        Mokou character = Main.player[sender].GetModPlayer<Mokou>();
        MokouIgniteSkill skill = FindSkill(character);
        bool valid = skill != null && !skill.IsChanneling && character.IsSkillEquipped(skill)
            && character.CanSpendSkillLife(MokouIgniteSkill.LifeCost) && !character.Player.CCed
            && !character.IsNirvana && !character.IsResurrecting
            && Main.GameUpdateCount >= skill.NextServerDetonationTick
            && TryCreate(character, empowered, dark, light);
        if (valid) skill.NextServerDetonationTick = Main.GameUpdateCount + MokouIgniteSkill.CooldownTicks;
        ModPacket reply = mod.GetPacket();
        reply.Write(ResultPacket);
        reply.Write(serial);
        reply.Write(valid);
        reply.Send(sender);
    }
}
