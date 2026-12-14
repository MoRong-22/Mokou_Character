using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Content.Dusts;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.DataStructures;
using ReLogic.Content;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>鸟狙的小型火鸟；仅在前方小范围内捕捉可见目标，由拥有者同步目标编号。</summary>
public sealed class MokouBirdSnipeProjectile : ModProjectile
{
    internal const int Lifetime = 60;
    internal const float Speed = 14f;
    private Asset<Effect> flame;
    private Color dark, light;
    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetStaticDefaults()
        => ProjectileID.Sets.DrawScreenCheckFluff[Type] = 80;

    public override void SetDefaults()
    {
        Projectile.width = 18;
        Projectile.height = 14;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Magic;
        Projectile.penetrate = 1;
        Projectile.timeLeft = Lifetime;
        Projectile.tileCollide = true;
        Projectile.ignoreWater = true;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
    }

    public override void OnSpawn(IEntitySource source)
    {
        Projectile.rotation = Projectile.velocity.ToRotation();
        MokouSkillFlameDust.GetColors(Projectile.owner, out dark, out light);
    }

    internal void SetColors(Color darkColor, Color lightColor)
    {
        dark = darkColor;
        light = lightColor;
        Projectile.netUpdate = true;
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(dark.PackedValue);
        writer.Write(light.PackedValue);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        dark = new Color { PackedValue = reader.ReadUInt32() };
        light = new Color { PackedValue = reader.ReadUInt32() };
    }

    private bool ValidTarget(NPC npc)
        => npc.CanBeChasedBy(Projectile)
            && MokouBirdSnipeMotion.CanSeek(Projectile.velocity, npc.Center - Projectile.Center)
            && Collision.CanHitLine(Projectile.position, Projectile.width, Projectile.height,
                npc.position, npc.width, npc.height);

    public override void AI()
    {
        int targetIndex = (int)Projectile.ai[0] - 1;
        NPC target = (uint)targetIndex < Main.maxNPCs ? Main.npc[targetIndex] : null;
        if (target != null && !ValidTarget(target)) target = null;
        // 目标选择只由弹幕拥有者进行，其他端按同步编号转向；不各自选择不同目标。
        if (Projectile.owner == Main.myPlayer && ++Projectile.ai[1] % 6f == 1f)
        {
            if (target == null)
            {
                float best = MokouBirdSnipeMotion.SeekRange * MokouBirdSnipeMotion.SeekRange;
                foreach (NPC npc in Main.ActiveNPCs)
                {
                    float distance = Vector2.DistanceSquared(Projectile.Center, npc.Center);
                    if (distance < best && ValidTarget(npc)) { best = distance; target = npc; }
                }
            }
            int next = target?.whoAmI ?? -1;
            if (next != targetIndex) { Projectile.ai[0] = next + 1; Projectile.netUpdate = true; }
        }
        if (target != null)
            Projectile.velocity = MokouBirdSnipeMotion.Steer(Projectile.velocity, target.Center - Projectile.Center);
        if (Projectile.owner == Main.myPlayer && Projectile.ai[1] % 12f == 0f && target != null)
            Projectile.netUpdate = true;
        Projectile.rotation = Projectile.velocity.ToRotation();
        if (Main.dedServ) return;
        Lighting.AddLight(Projectile.Center, light.ToVector3() * 0.25f);
        if (Projectile.timeLeft % 3 == 0)
            MokouSkillFlameDust.Spawn(Projectile.Center - Projectile.velocity, -Projectile.velocity * 0.12f, dark, light, 0.5f);
    }

    public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
    {
        if (damageDone > 0) target.AddBuff(BuffID.OnFire, 3 * 60);
    }

    public override void OnKill(int timeLeft)
    {
        if (Main.dedServ) return;
        for (int i = 0; i < 5; i++)
            MokouSkillFlameDust.Spawn(Projectile.Center, Main.rand.NextVector2Circular(2.5f, 2.5f), dark, light, 0.65f);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        float fade = MathHelper.Clamp(Projectile.timeLeft / 7f, 0f, 1f);
        SkillFlameDrawing.Plume(ref flame, "Firebird", Projectile.Center, new Vector2(92f, 54f),
            new Vector2(0.82f, 0.5f), Projectile.rotation, (Lifetime - Projectile.timeLeft) / 60f, dark, light, fade);
        return false;
    }
}
