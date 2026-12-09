using System.IO;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Terraria;
using Terraria.ID;

namespace Mokou_Character.Skill;

/// <summary>本地判定受击；服务器确认强化资格、结算点数并生成唯一一次反击。</summary>
internal static class MokouReflectionPackets
{
    internal const byte PacketId = 10;
    private const byte ArmRequest = 0, HitRequest = 1, ArmResult = 2;

    internal static void Arm(Mokou character, uint serial, bool overdrive)
    {
        var packet = character.Mod.GetPacket();
        packet.Write(PacketId);
        packet.Write(ArmRequest);
        packet.Write(serial);
        packet.Write(overdrive);
        packet.Send();
    }

    internal static void Hit(Mokou character, uint serial, bool overdrive, Vector2 contact, Vector2 direction)
    {
        var packet = character.Mod.GetPacket();
        packet.Write(PacketId);
        packet.Write(HitRequest);
        packet.Write(serial);
        packet.Write(overdrive);
        packet.Write(contact.X);
        packet.Write(contact.Y);
        packet.Write(direction.X);
        packet.Write(direction.Y);
        packet.Send();
    }

    internal static void Receive(BinaryReader reader, int sender)
    {
        byte kind = reader.ReadByte();
        uint serial = reader.ReadUInt32();
        if (kind == ArmResult)
        {
            bool accepted = reader.ReadBoolean(), overdrive = reader.ReadBoolean();
            if (Main.netMode == NetmodeID.MultiplayerClient
                && Main.LocalPlayer.GetModPlayer<Mokou>().GetSkill(MokouSacrificeReflectionSkill.SkillId) is MokouSacrificeReflectionSkill local)
                local.ReceiveArmResult(serial, accepted, overdrive);
            return;
        }
        if (kind is not (ArmRequest or HitRequest)) return;
        bool wantsOverdrive = reader.ReadBoolean();
        Vector2 contact = default, direction = default;
        if (kind == HitRequest)
        {
            contact = new(reader.ReadSingle(), reader.ReadSingle());
            direction = new(reader.ReadSingle(), reader.ReadSingle());
        }
        if (Main.netMode != NetmodeID.Server || (uint)sender >= Main.maxPlayers) return;
        Player player = Main.player[sender];
        var character = player.GetModPlayer<Mokou>();
        if (serial == 0 || !player.active || player.dead || player.CCed || !character.IsSelected
            || character.IsNirvana || character.IsResurrecting
            || character.GetSkill(MokouSacrificeReflectionSkill.SkillId) is not MokouSacrificeReflectionSkill skill) return;
        // 装配保存在本地，不用服务器默认四槽验证；仍检查冷却和每次架势的序号。
        if (kind == ArmRequest)
        {
            bool accepted = skill.ArmServerCounter(serial, wantsOverdrive, out bool overdrive);
            var reply = character.Mod.GetPacket();
            reply.Write(PacketId);
            reply.Write(ArmResult);
            reply.Write(serial);
            reply.Write(accepted);
            reply.Write(overdrive);
            reply.Send(sender);
        }
        else
        {
            if (!float.IsFinite(contact.X) || !float.IsFinite(contact.Y)
                || !float.IsFinite(direction.X) || !float.IsFinite(direction.Y)
                || direction.LengthSquared() < 0.01f || direction.LengthSquared() > 4f
                || Vector2.DistanceSquared(contact, player.Center) > 160f * 160f) return;
            skill.ResolveServerCounter(character, serial, wantsOverdrive, contact,
                direction.SafeNormalize(new Vector2(player.direction, 0f)));
        }
    }
}
