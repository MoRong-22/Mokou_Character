using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Character;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>火符：飞行 → 贴敌燃烧或落地 → 自己拾取。接触效果只由单机/服务器判定。</summary>
public sealed class MokouIgniteTalismanProjectile : ModProjectile
{
    private const int Flying = 0, Grounded = 1, Attached = 2, Consumed = 3;
    private int State { get => (int)Projectile.ai[0]; set => Projectile.ai[0] = value; }
    private int groundedTicks;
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
        else if (State == Grounded) groundedTicks++;

        if (Main.netMode != NetmodeID.MultiplayerClient && State is Flying or Grounded)
        {
            // 优先处理自己接触的落地符纸；飞行中的火符不会在出生处被自己吃掉。
            if (State == Grounded && groundedTicks >= IgniteTalismanMotion.PickupDelayTicks
                && Projectile.Hitbox.Intersects(owner.Hitbox))
            {
                State = Consumed;
                owner.GetModPlayer<Mokou>().AddSelfExplosionStacks(1);
                Projectile.Kill();
                return;
            }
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
                Projectile.netUpdate = true;
                break;
            }
        }
        previousCenter = Projectile.Center;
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
            Projectile.rotation = MathHelper.PiOver2;
            Projectile.timeLeft = MokouIgniteSkill.GroundTicks;
            Projectile.netUpdate = true;
        }
        return false;
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(attachOffset.X); writer.Write(attachOffset.Y);
        writer.Write(Projectile.rotation);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        attachOffset = new Vector2(reader.ReadSingle(), reader.ReadSingle());
        Projectile.rotation = reader.ReadSingle();
        Projectile.tileCollide = State == Flying;
        if (State == Grounded) { Projectile.width = 28; Projectile.height = 12; }
    }

    public override bool PreDraw(ref Color lightColor)
    {
        Texture2D card = Terraria.GameContent.TextureAssets.Projectile[Type].Value;
        float fade = MathHelper.Clamp(Projectile.timeLeft / 24f, 0f, 1f);
        // 只使用场景光照绘制符纸，飞行、落地和贴敌时都没有自发光或光晕。
        Main.spriteBatch.Draw(card, Projectile.Center - Main.screenPosition, null,
            lightColor * fade, Projectile.rotation, card.Size() * 0.5f, 1f, SpriteEffects.None, 0f);
        return false;
    }
}
