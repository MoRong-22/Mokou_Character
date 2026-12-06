using System;
using System.IO;
using Microsoft.Xna.Framework;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Character;

public partial class Mokou
{
    internal const byte SelfExplosionPacket = 3;
    /// <summary>独立的自爆层数；与消耗生命积累的“人体自燃”分开。仅由单机/服务器修改，不保存到存档。</summary>
    public int SelfExplosionStacks { get; private set; }

    /// <summary>增加自爆点数，返回实际增加量；无玩法上限，整数上限处饱和以避免溢出。</summary>
    public int AddSelfExplosionStacks(int amount)
    {
        if (amount <= 0 || Main.netMode == NetmodeID.MultiplayerClient || !IsSelected
            || !Player.active || Player.dead) return 0;
        int before = SelfExplosionStacks;
        SelfExplosionStacks = IgniteTalismanMotion.AddStacks(before, amount);
        if (SelfExplosionStacks != before) SyncSelfExplosion();
        return SelfExplosionStacks - before;
    }

    /// <summary>供后续自爆技能使用；不足时不扣除。联机须由服务器执行。</summary>
    public bool TrySpendSelfExplosionStacks(int amount)
    {
        if (amount < 0 || Main.netMode == NetmodeID.MultiplayerClient || !IsSelected
            || !Player.active || Player.dead || amount > SelfExplosionStacks) return false;
        SelfExplosionStacks -= amount;
        if (amount > 0) SyncSelfExplosion();
        return true;
    }

    private void ClearSelfExplosion()
    {
        if (SelfExplosionStacks == 0 || Main.netMode == NetmodeID.MultiplayerClient) return;
        SelfExplosionStacks = 0;
        SyncSelfExplosion();
    }

    public override void PostUpdateMiscEffects()
    {
        if (!IsSelected || Player.dead) { ClearSelfExplosion(); return; }
        if (!Main.dedServ && SelfExplosionStacks > 0)
            // 与普通火把一样向世界光照系统添加暖光；不绘制身体光晕，也不改变角色描边。
            Lighting.AddLight(Player.Center, new Vector3(1f, 0.95f, 0.8f));
    }

    public override void SyncPlayer(int toWho, int fromWho, bool newPlayer)
        => SyncSelfExplosion(toWho);

    private void SyncSelfExplosion(int toWho = -1)
    {
        if (Main.netMode != NetmodeID.Server) return;
        ModPacket packet = Mod.GetPacket();
        packet.Write(SelfExplosionPacket);
        packet.Write((byte)Player.whoAmI);
        packet.Write(SelfExplosionStacks);
        packet.Send(toWho);
    }

    internal static void ReceiveSelfExplosion(BinaryReader reader)
    {
        int player = reader.ReadByte(), count = reader.ReadInt32();
        // 层数来自服务器的接触判定，客户端不能通过上报任意值增加层数。
        if (Main.netMode != NetmodeID.MultiplayerClient || (uint)player >= Main.maxPlayers) return;
        Main.player[player].GetModPlayer<Mokou>().SelfExplosionStacks = Math.Max(0, count);
    }

}
