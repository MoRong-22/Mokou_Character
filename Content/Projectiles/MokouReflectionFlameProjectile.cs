using System.IO;
using Microsoft.Xna.Framework;
using Mokou_Character.Content.Dusts;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>受击处收火，再沿入射方向反扑；自爆强化展开为五股扇形爆燃。</summary>
public sealed class MokouReflectionFlameProjectile : ModProjectile
{
    private readonly SacrificeFlameDrawing drawing = new();
    private Color dark, light;
    private bool playedBurst;

    private bool Overdrive => Projectile.ai[0] == 1f;
    private int Lifetime => Overdrive ? 30 : 19;
    private int GatherTicks => Overdrive ? 3 : 2;
    private int StrikeEnd => Overdrive ? 18 : 10;
    private int Lanes => Overdrive ? 2 : 1;
    private int Age => Lifetime - Projectile.timeLeft;
    private Vector2 Axis => Projectile.velocity.SafeNormalize(Vector2.UnitX);
    private float Spread => (Overdrive ? 240f : 108f)
        * MokouSkillMotion.Smooth((Age - GatherTicks + 1) / (Overdrive ? 7f : 5f));
    private float LaneAngle(int lane) => lane * (Overdrive ? 0.20f : 0.24f);
    private float LaneReach(int lane) => Spread * (Overdrive ? 1f - System.Math.Abs(lane) * 0.07f : lane == 0 ? 1f : 0.76f);
    private float LaneWidth(int lane) => Overdrive ? lane == 0 ? 78f : 68f : lane == 0 ? 39f : 28f;
    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        // 两种模式共用最大包围盒，使网络生成时的中心位置一致。精确判定由 Colliding 限制。
        Projectile.width = Projectile.height = 540;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Magic;
        Projectile.penetrate = -1;
        Projectile.timeLeft = 19;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
    }

    public override bool ShouldUpdatePosition() => false;
    public override bool? CanDamage() => Age >= GatherTicks && Age < StrikeEnd ? null : false;
    public override void OnSpawn(IEntitySource source)
    {
        Projectile.timeLeft = Lifetime;
        MokouSkillFlameDust.GetColors(Projectile.owner, out dark, out light);
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(dark.PackedValue);
        writer.Write(light.PackedValue);
        writer.Write((byte)Projectile.timeLeft);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        dark = new Color { PackedValue = reader.ReadUInt32() };
        light = new Color { PackedValue = reader.ReadUInt32() };
        // 网络接收不依赖 OnSpawn 重设寿命，五股火浪从服务器发送时的进度展开。
        Projectile.timeLeft = System.Math.Clamp((int)reader.ReadByte(), 1, Lifetime);
    }

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
    {
        Vector2 root = Projectile.Center;
        Vector2 axis = Axis;
        float point = 0f;
        if (!Collision.CanHitLine(root - axis * 9f, 1, 1, targetHitbox.TopLeft(), targetHitbox.Width, targetHitbox.Height))
            return false;
        for (int lane = -Lanes; lane <= Lanes; lane++)
        {
            Vector2 ray = axis.RotatedBy(LaneAngle(lane));
            // 判定跟随每股可见火焰展开，外焰宽度按同一参数取值。
            float width = Overdrive ? LaneWidth(lane) * 0.42f : 18f;
            if (Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                root - axis * 14f, root + ray * LaneReach(lane), width, ref point)) return true;
        }
        return false;
    }

    public override void AI()
    {
        if (Main.dedServ) return;
        Vector2 root = Projectile.Center;
        if (Age < GatherTicks)
        {
            for (int i = 0; i < (Overdrive ? 8 : 4); i++)
            {
                Vector2 offset = Main.rand.NextVector2CircularEdge(Overdrive ? 34f : 20f, Overdrive ? 28f : 17f);
                MokouSkillFlameDust.Spawn(root + offset, -offset * 0.5f, dark, light, Overdrive ? 1.15f : 0.92f);
            }
        }
        else if (!playedBurst && Age < StrikeEnd)
        {
            playedBurst = true;
            SoundEngine.PlaySound(SoundID.Item34 with { Volume = Overdrive ? 0.85f : 0.65f, Pitch = Overdrive ? -0.18f : 0.16f }, root);
            if (Overdrive) SoundEngine.PlaySound(SoundID.DD2_ExplosiveTrapExplode with { Volume = 0.65f, Pitch = -0.25f }, root);
            for (int i = 0; i < (Overdrive ? 32 : 12); i++)
            {
                Vector2 ray = Axis.RotatedBy(Main.rand.NextFloat(-0.45f, 0.45f));
                MokouSkillFlameDust.Spawn(root, ray * Main.rand.NextFloat(3f, Overdrive ? 15f : 9f),
                    dark, light, Main.rand.NextFloat(0.8f, Overdrive ? 1.8f : 1.35f));
            }
        }
        if (Overdrive && Age >= GatherTicks && Age < StrikeEnd && Age % 2 == 0)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 ray = Axis.RotatedBy(side * 0.4f);
                MokouSkillFlameDust.Spawn(root + ray * Spread * 0.80f,
                    ray * 3f + ray.RotatedBy(side * MathHelper.PiOver2) * 2f, dark, light, 1.2f);
            }
        }
        Lighting.AddLight(root + Axis * Spread * 0.35f, light.ToVector3() * (Projectile.timeLeft / (float)Lifetime));
    }

    public override bool PreDraw(ref Color lightColor)
    {
        Vector2 root = Projectile.Center;
        if (Age < GatherTicks)
        {
            drawing.Sprite("Charge", root, new Vector2(Overdrive ? 80f : 54f), new Vector2(0.5f), Axis.ToRotation(),
                Age / 60f, (Age + 1f) / GatherTicks, dark, light);
        }
        else
        {
            float opacity = MathHelper.Clamp(Projectile.timeLeft / (Overdrive ? 12f : 10f), 0f, 1f);
            float age = Age / 60f;
            // 外焰先画、亮芯最后画；同一组张角和长度驱动判定与绘制。
            for (int order = Lanes; order >= 0; order--)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    if (order == 0 && side == 1) continue;
                    int lane = order * side;
                    float reach = LaneReach(lane);
                    drawing.Sprite("Firebolt", root, new Vector2(reach + 18f, LaneWidth(lane)),
                        new Vector2(18f / (reach + 18f), 0.5f), Axis.ToRotation() + LaneAngle(lane),
                        age + lane * 0.03f, 0f, dark, light, opacity * (lane == 0 ? 1f : 0.83f));
                }
            }
        }
        return false;
    }
}
