using System;
using System.IO;
using Terraria.Audio;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>不死鸟附体吟唱期间的风柱伤害和吸附。轮廓对应 NirvanaVortex.fx，不重复绘制龙卷。</summary>
public sealed class MokouPhoenixVortexProjectile : ModProjectile
{
    /// <summary>同一敌人的受击间隔；基础伤害由起手时的 MokouSkillBalance 注入。</summary>
    public const int HitInterval = 30;
    public const float PullRange = 240f;
    internal const float OverdriveScale = 1.6f;
    internal bool IsOverdrive => Projectile.ai[1] == 1f;
    internal int OverdriveAge => (int)Projectile.ai[0];
    internal Color Dark { get; private set; }
    internal Color Light { get; private set; }
    private bool playedBurst;
    private float Scale => IsOverdrive ? OverdriveScale : 1f;
    private float Height => NirvanaVortexShape.Height * Scale;
    internal NirvanaVortexShape.Frame Frame => IsOverdrive
        ? NirvanaVortexShape.EvaluateOverdrive(OverdriveAge / 60f, MokouPhoenixPossessionSkill.OverdriveTicks / 60f)
        : NirvanaVortexShape.Evaluate(Projectile.ai[0] / 60f, MokouPhoenixPossessionSkill.ChantTicks / 60f);

    internal void SetColors(Color dark, Color light) { Dark = dark; Light = light; }

    internal void BeginOverdrive()
    {
        Projectile.ai[1] = 1f;
        Projectile.ai[0] = 0f;
        Projectile.timeLeft = MokouPhoenixPossessionSkill.OverdriveTicks + 8;
        Array.Clear(Projectile.localNPCImmunity);
        Projectile.netUpdate = true;
        Main.player[Projectile.owner].GetModPlayer<Mokou>().TrackOverdrive(this);
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(Dark.PackedValue);
        writer.Write(Light.PackedValue);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        SetColors(new Color { PackedValue = reader.ReadUInt32() }, new Color { PackedValue = reader.ReadUInt32() });
        if (IsOverdrive)
            Projectile.timeLeft = Math.Max(1, MokouPhoenixPossessionSkill.OverdriveTicks - OverdriveAge + 8);
    }

    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetDefaults()
    {
        Projectile.width = 400;
        Projectile.height = 520;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Magic;
        Projectile.penetrate = -1;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        Projectile.timeLeft = MokouPhoenixPossessionSkill.ChantTicks + 15;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = HitInterval;
    }

    public override bool ShouldUpdatePosition() => false;
    public override bool PreDraw(ref Color lightColor) => false;
    public override bool? CanDamage() => HasBody(Frame) ? null : false;

    private bool HasBody(NirvanaVortexShape.Frame frame)
        => IsOverdrive ? frame.Formation > 0.30f && frame.Progress < 0.98f : NirvanaVortexShape.HasBody(frame.Progress);

    public override void AI()
    {
        if ((uint)Projectile.owner >= (uint)Main.maxPlayers)
        {
            Projectile.Kill();
            return;
        }
        Player player = Main.player[Projectile.owner];
        var character = player.GetModPlayer<Mokou>();
        if (!player.active || player.dead || !character.IsSelected || character.IsNirvana
            || (!IsOverdrive && (player.CCed || player.mount.Active || player.pulley || player.grapCount > 0)))
        {
            Projectile.Kill();
            return;
        }
        // 网络端不读取仅在本机运行的 Skill.IsActive；同步弹幕的年龄与结束包即可。
        Projectile.Center = player.Bottom - new Vector2(0f, Height * 0.5f);
        Projectile.ai[0]++;
        if (IsOverdrive)
        {
            character.TrackOverdrive(this);
            if (!playedBurst && !Main.dedServ && OverdriveAge < 15)
            {
                playedBurst = true;
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.85f, Pitch = -0.28f }, player.Center);
            }
        }
        if (IsOverdrive && OverdriveAge >= MokouPhoenixPossessionSkill.OverdriveTicks)
        {
            Projectile.Kill();
            return;
        }
        if (Projectile.owner == Main.myPlayer && (int)Projectile.ai[0] % 30 == 0)
            Projectile.netUpdate = true;
        var frame = Frame;
        if (Main.netMode != NetmodeID.MultiplayerClient && HasBody(frame))
            PullEnemies(player.Bottom, frame);
    }

    private static float Smooth(float a, float b, float value)
    {
        float t = MathHelper.Clamp((value - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
    {
        var frame = Frame;
        if (!HasBody(frame)) return false;
        Vector2 feet = Projectile.Center + new Vector2(0f, Height * 0.5f);
        // 8 像素高的横截面拼成腰形碰撞区；没有成型的纯火星阶段不会命中。
        float top = feet.Y - Math.Max(0f, NirvanaVortexShape.VisibleHeight(frame)) * Height;
        float from = Math.Max(targetHitbox.Top, top);
        float to = Math.Min(targetHitbox.Bottom, feet.Y + 6f);
        for (float y = from; y < to; y += 8f)
        {
            float sample = (y + Math.Min(y + 8f, to)) * 0.5f;
            NirvanaVortexShape.CrossSection((feet.Y - sample) / Height, frame, Scale, out float sway, out float radius);
            if (targetHitbox.Right >= feet.X + sway - radius && targetHitbox.Left <= feet.X + sway + radius)
                return true;
        }
        return false;
    }

    private void PullEnemies(Vector2 feet, NirvanaVortexShape.Frame frame)
    {
        float range = PullRange * Scale;
        float strength = Smooth(0f, 0.25f, frame.Progress) * (1f - Smooth(0.95f, 0.98f, frame.Progress));
        Vector2 center = feet - new Vector2(0f, MathHelper.Clamp(NirvanaVortexShape.VisibleHeight(frame) * Height * 0.4f, 8f, 100f * Scale));
        for (int i = 0; i < Main.maxNPCs; i++)
        {
            NPC npc = Main.npc[i];
            if (!npc.active || npc.friendly || npc.townNPC || npc.dontTakeDamage || npc.knockBackResist <= 0f
                || !npc.CanBeChasedBy(Projectile)) continue;
            Vector2 offset = center - npc.Center;
            float distance = offset.Length();
            if (distance < 12f || distance > range) continue;
            Vector2 direction = offset / distance;
            float acceleration = 0.38f * MathHelper.Clamp(npc.knockBackResist, 0f, 1f) * strength
                * (0.35f + 0.65f * (1f - distance / range));
            // 限制朝风眼的吸附速度，不直接瞬移，也不覆盖敌怪自己的切向运动。
            float delta = Math.Min(acceleration, Math.Max(0f, Math.Min(7f, distance * 0.12f) - Vector2.Dot(npc.velocity, direction)));
            if (delta <= 0f) continue;
            npc.velocity += direction * delta;
            if (Main.netMode == NetmodeID.Server && (int)Projectile.ai[0] % 10 == 0) npc.netUpdate = true;
        }
    }
}
