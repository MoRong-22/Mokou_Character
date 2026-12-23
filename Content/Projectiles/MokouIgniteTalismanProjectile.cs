using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Character;
using Mokou_Character.SkillVisuals;
using Mokou_Character.Content.Dusts;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>火符：飞行 → 贴敌燃烧或落地 → 自己拾取。接触效果只由单机/服务器判定。</summary>
public sealed class MokouIgniteTalismanProjectile : ModProjectile
{
    internal const byte PickupRequest = 12;
    private const int RetryTicks = 12;
    private const int Flying = 0, Grounded = 1, Attached = 2, Consumed = 3;
    private int State { get => (int)Projectile.ai[0]; set => Projectile.ai[0] = value; }
    private Asset<Effect> flame;
    private int groundedTicks, pickupRetry;
    private Vector2 previousCenter, attachOffset;
    public override string Texture => "Mokou_Character/Assets/Skills/IgniteTalisman";

    public override void SetDefaults()
    {
        Projectile.width = 12;
        Projectile.height = 22;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Magic;
        Projectile.penetrate = -1;
        Projectile.tileCollide = true;
        Projectile.netImportant = true;
        Projectile.ignoreWater = true;
        Projectile.timeLeft = MokouIgniteSkill.GroundTicks;
    }

    public override void OnSpawn(IEntitySource source)
    {
        previousCenter = Projectile.Center;
        Projectile.rotation = IgniteTalismanMotion.Rotation(Projectile.velocity);
    }

    // 此技能只施加点燃，不额外插入一次直接伤害，也不会伤害玩家。
    public override bool? CanDamage() => false;
    public override bool ShouldUpdatePosition() => State == Flying;

    public override void AI()
    {
        if ((uint)Projectile.owner >= Main.maxPlayers) { Projectile.Kill(); return; }
        Player owner = Main.player[Projectile.owner];
        if (!owner.active || owner.dead || !owner.GetModPlayer<Mokou>().IsSelected)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) Projectile.Kill();
            return;
        }
        if (State == Attached)
        {
            int index = (int)Projectile.ai[1];
            if ((uint)index >= Main.maxNPCs || !Main.npc[index].active)
            { if (Main.netMode != NetmodeID.MultiplayerClient) Projectile.Kill(); return; }
            NPC target = Main.npc[index];
            Projectile.Center = target.Center + new Vector2(attachOffset.X * target.direction, attachOffset.Y);
        }
        else if (State == Flying)
        {
            Projectile.velocity = IgniteTalismanMotion.Advance(Projectile.velocity, (int)Projectile.ai[2]++);
            if (Projectile.velocity.LengthSquared() > 0.001f)
                Projectile.rotation = IgniteTalismanMotion.Rotation(Projectile.velocity);
        }
        else if (State == Grounded)
        {
            groundedTicks++;
            if (pickupRetry > 0) pickupRetry--;
            if (Main.netMode == NetmodeID.MultiplayerClient && Projectile.owner == Main.myPlayer
                && pickupRetry == 0 && CanPickUp(owner))
            {
                // 先提交接触这一帧的位置，避免快速掠过时服务器在两次位置更新之间错过拾取。
                NetMessage.SendData(MessageID.PlayerControls, number: owner.whoAmI);
                ModPacket packet = Mod.GetPacket();
                packet.Write(PickupRequest);
                packet.Write(Projectile.identity);
                packet.Send();
                pickupRetry = RetryTicks;
            }
        }

        if (Main.netMode != NetmodeID.MultiplayerClient && State is Flying or Grounded)
        {
            // 优先处理自己接触的落地符纸；飞行中的火符不会在出生处被自己吃掉。
            if (TryPickUp(owner)) return;
            foreach (NPC npc in Main.ActiveNPCs)
            {
                if (!npc.CanBeChasedBy() || !Touches(npc.Hitbox)) continue;
                npc.AddBuff(BuffID.OnFire, MokouIgniteSkill.BurnTicks);
                State = Attached;
                Projectile.ai[1] = npc.whoAmI;
                attachOffset = Vector2.Clamp(Projectile.Center - npc.Center,
                    -npc.Size * 0.5f, npc.Size * 0.5f);
                attachOffset.X *= npc.direction;
                // 钉在碰到的位置，之后随敌怪移动；重复绘制不会重复施加点燃。
                Projectile.velocity = Vector2.Zero;
                Projectile.tileCollide = false;
                Projectile.timeLeft = MokouIgniteSkill.BurnTicks;
                SyncState();
                break;
            }
        }
        previousCenter = Projectile.Center;
    }

    private bool CanPickUp(Player owner) => Projectile.active && Projectile.owner == owner.whoAmI
        && State == Grounded && groundedTicks >= IgniteTalismanMotion.PickupDelayTicks
        && owner.active && !owner.dead && Projectile.Hitbox.Intersects(owner.Hitbox)
        && owner.GetModPlayer<Mokou>().IsSelected;

    // 自动检测与客户端的接触通知共用一次结算，客户端不能指定领取人或增加层数。
    private bool TryPickUp(Player owner)
    {
        if (Main.netMode == NetmodeID.MultiplayerClient || !CanPickUp(owner)) return false;
        State = Consumed;
        owner.GetModPlayer<Mokou>().AddSelfExplosionStacks(1);
        Projectile.Kill();
        return true;
    }

    internal static void HandlePickup(BinaryReader reader, int sender)
    {
        int identity = reader.ReadInt32();
        if (Main.netMode != NetmodeID.Server || (uint)sender >= Main.maxPlayers || identity < 0) return;
        foreach (Projectile p in Main.ActiveProjectiles)
        {
            if (p.owner != sender || p.identity != identity
                || p.ModProjectile is not MokouIgniteTalismanProjectile seal) continue;
            seal.TryPickUp(Main.player[sender]);
            return;
        }
    }

    // 该弹幕归投掷者所有，服务器的 netUpdate 和 Kill() 不会替拥有者发包。
    private void SyncState()
    {
        if (Main.netMode == NetmodeID.Server)
            NetMessage.SendData(MessageID.SyncProjectile, number: Projectile.whoAmI);
    }

    public override void OnKill(int timeLeft)
    {
        if (Main.netMode == NetmodeID.Server)
            NetMessage.SendData(MessageID.KillProjectile, number: Projectile.identity, number2: Projectile.owner);
    }

    private bool Touches(Rectangle target)
    {
        if (Projectile.Hitbox.Intersects(target)) return true;
        if (State != Flying) return false;
        float point = 0;
        return Collision.CheckAABBvLineCollision(target.TopLeft(), target.Size(),
            previousCenter, Projectile.Center, 12f, ref point);
    }

    public override bool TileCollideStyle(ref int width, ref int height, ref bool fallThrough, ref Vector2 hitboxCenterFrac)
    {
        fallThrough = false;
        return true;
    }

    public override bool OnTileCollide(Vector2 oldVelocity)
    {
        // 撞墙后沿墙落下，真正碰到地板/平台才变成可拾取符纸。
        if (State == Flying && oldVelocity.Y > 0f && Projectile.velocity.Y != oldVelocity.Y)
        {
            Vector2 bottom = Projectile.Bottom;
            State = Grounded;
            Projectile.width = 28; Projectile.height = 12;
            Projectile.Bottom = bottom;
            groundedTicks = 0;
            Projectile.velocity = Vector2.Zero;
            Projectile.tileCollide = false;
            Projectile.rotation = MathHelper.PiOver2;
            Projectile.timeLeft = MokouIgniteSkill.GroundTicks;
            SyncState();
        }
        return false;
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(attachOffset.X); writer.Write(attachOffset.Y);
        writer.Write(Projectile.rotation);
        if (State is Grounded or Attached) writer.Write((ushort)Projectile.timeLeft);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        attachOffset = new Vector2(reader.ReadSingle(), reader.ReadSingle());
        Projectile.rotation = reader.ReadSingle();
        Projectile.tileCollide = State == Flying;
        if (State is Grounded or Attached) Projectile.timeLeft = reader.ReadUInt16();
        if (State == Grounded) { Projectile.width = 28; Projectile.height = 12; }
        // 同步创建的弹幕不经过本机 OnSpawn，第一帧的扫掠起点应是投符位置。
        previousCenter = Projectile.Center;
    }

    public override bool PreDraw(ref Color lightColor)
    {
        Texture2D card = Terraria.GameContent.TextureAssets.Projectile[Type].Value;
        float fade = MathHelper.Clamp(Projectile.timeLeft / 24f, 0f, 1f);
        // 飞行的短焰沿纸尾飘动，贴敌时向上烧。符纸始终用场景光，落地后只画拾取物。
        if (State is Flying or Attached)
        {
            MokouSkillFlameDust.GetColors(Projectile.owner, out Color dark, out Color light);
            bool attached = State == Attached;
            float age = attached ? MokouIgniteSkill.BurnTicks - Projectile.timeLeft : Projectile.ai[2];
            SkillFlameDrawing.Plume(ref flame, attached ? "SealBurn" : "SealTrail", Projectile.Center,
                attached ? new Vector2(44f, 62f) : new Vector2(68f, 26f),
                attached ? new Vector2(0.5f, 0.71f) : new Vector2(0.82f, 0.5f),
                attached ? 0f : Projectile.rotation - MathHelper.PiOver2, age / 60f, dark, light, fade);
        }
        Main.spriteBatch.Draw(card, Projectile.Center - Main.screenPosition, null,
            lightColor * fade, Projectile.rotation, card.Size() * 0.5f, 1f, SpriteEffects.None, 0f);
        return false;
    }
}
