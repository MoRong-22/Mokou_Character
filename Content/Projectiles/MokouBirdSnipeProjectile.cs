using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Content.Dusts;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>鸟狙的小型火鸟；仅在前方小范围内捕捉可见目标，由拥有者同步目标编号。</summary>
public sealed class MokouBirdSnipeProjectile : ModProjectile
{
    internal const int Lifetime = 60;
    internal const float Speed = 14f;
    private const int TrailLength = 6;
    private static Texture2D shadowMask, highlightMask;
    private Color dark, light;
    private int trailSamples;
    public override string Texture => "Mokou_Character/Assets/Skills/MokouPhoenixWingProjectile";

    public override void SetStaticDefaults()
    {
        ProjectileID.Sets.TrailCacheLength[Type] = TrailLength;
        ProjectileID.Sets.TrailingMode[Type] = 0;
    }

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
        trailSamples = System.Math.Min(TrailLength, trailSamples + 1);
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
        EnsureMasks(TextureAssets.Projectile[Type].Value);
        float fade = MathHelper.Clamp(Projectile.timeLeft / 7f, 0f, 1f);
        for (int i = trailSamples - 1; i >= 0; i -= 2)
            DrawBird(Projectile.oldPos[i] + Projectile.Size * 0.5f, fade * (1f - (i + 1f) / (TrailLength + 1f)) * 0.22f);
        DrawBird(Projectile.Center, fade);
        return false;
    }

    private void DrawBird(Vector2 position, float opacity)
    {
        bool left = Projectile.velocity.X < 0f;
        Vector2 origin = shadowMask.Size() * new Vector2(0.68f, left ? 0.47f : 0.53f);
        SpriteEffects flip = left ? SpriteEffects.FlipVertically : SpriteEffects.None;
        Main.spriteBatch.Draw(shadowMask, position - Main.screenPosition, null, dark * opacity,
            Projectile.rotation, origin, 0.24f, flip, 0f);
        Color glow = light * opacity;
        glow.A = 0;
        Main.spriteBatch.Draw(highlightMask, position - Main.screenPosition, null, glow,
            Projectile.rotation, origin, 0.24f, flip, 0f);
    }

    private static void EnsureMasks(Texture2D source)
    {
        if (shadowMask != null) return;
        var pixels = new Color[source.Width * source.Height];
        var highlights = new Color[pixels.Length];
        source.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            float alpha = pixels[i].A / 255f;
            float gray = alpha > 0f ? MathHelper.Clamp(pixels[i].R / (255f * alpha), 0f, 1f) : 0f;
            float bright = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((gray - 0.18f) / 0.82f, 0f, 1f));
            float shadow = alpha * (1f - bright) * MathHelper.Lerp(0.43f, 1f, gray);
            float glow = alpha * bright;
            pixels[i] = new Color(shadow, shadow, shadow, alpha);
            highlights[i] = new Color(glow, glow, glow, alpha);
        }
        shadowMask = new Texture2D(source.GraphicsDevice, source.Width, source.Height);
        shadowMask.SetData(pixels);
        highlightMask = new Texture2D(source.GraphicsDevice, source.Width, source.Height);
        highlightMask.SetData(highlights);
    }

    public override void Unload()
    {
        Texture2D oldShadow = shadowMask, oldHighlight = highlightMask;
        shadowMask = highlightMask = null;
        if (oldShadow != null || oldHighlight != null)
            Main.QueueMainThreadAction(() => { oldShadow?.Dispose(); oldHighlight?.Dispose(); });
    }
}
