using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Content.Dusts;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>凤翼天翔的火鸟。伤害和击退由释放方传入，焰色在发射时锁定。</summary>
public sealed class MokouPhoenixWingProjectile : ModProjectile
{
    public const int Lifetime = 44;
    public const float LaunchSpeed = 13f, MaxSpeed = 24f;
    private const int TrailLength = 9, BurnTicks = 180;
    private const float BirdScale = 0.75f;
    private static Texture2D darkMask, lightMask;
    private Color dark, light;
    private int trailSamples;

    public override string Texture => "Mokou_Character/Assets/Skills/MokouPhoenixWingProjectile";

    public override void SetStaticDefaults()
    {
        ProjectileID.Sets.TrailCacheLength[Type] = TrailLength;
        ProjectileID.Sets.TrailingMode[Type] = 0;
        ProjectileID.Sets.DrawScreenCheckFluff[Type] = 300;
    }

    public override void SetDefaults()
    {
        Projectile.width = 40;
        Projectile.height = 30;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Magic;
        Projectile.penetrate = 3;
        Projectile.timeLeft = Lifetime;
        Projectile.tileCollide = true;
        Projectile.ignoreWater = true;
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
    }

    /// <summary>由本地施法端调用一次，避免联机双方重复生成。aim 为方向向量，damage 为最终传入的弹幕伤害。</summary>
    public static int Spawn(IEntitySource source, Player player, Vector2 position, Vector2 aim, int damage, float knockback,
        Color? darkColor = null, Color? lightColor = null)
    {
        if (player.whoAmI != Main.myPlayer) return Main.maxProjectiles;
        Vector2 direction = aim.SafeNormalize(new Vector2(player.direction, 0f));
        int index = Projectile.NewProjectile(source, position, direction * LaunchSpeed,
            ModContent.ProjectileType<MokouPhoenixWingProjectile>(), damage, knockback, player.whoAmI);
        if ((uint)index < (uint)Main.maxProjectiles && Main.projectile[index].ModProjectile is MokouPhoenixWingProjectile bird)
        {
            bird.dark = darkColor ?? bird.dark;
            bird.light = lightColor ?? bird.light;
            bird.Projectile.netUpdate = true;
        }
        return index;
    }

    public override void OnSpawn(IEntitySource source)
    {
        MokouSkillFlameDust.GetColors(Projectile.owner, out dark, out light);
        Projectile.rotation = Projectile.velocity.ToRotation();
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

    public override void AI()
    {
        float speed = Projectile.velocity.Length();
        Vector2 direction = Projectile.velocity.SafeNormalize(Vector2.UnitX);
        Projectile.velocity = direction * MathHelper.Clamp(speed + 1.25f, LaunchSpeed, MaxSpeed);
        Projectile.rotation = direction.ToRotation();
        if (Main.dedServ) return;

        if (trailSamples < TrailLength) trailSamples++;
        float fade = Fade;
        Lighting.AddLight(Projectile.Center, light.ToVector3() * (0.48f * fade));
        if ((Projectile.timeLeft & 1) == 0)
        {
            Vector2 side = new(-direction.Y, direction.X);
            Vector2 tail = Projectile.Center - direction * 44f + side * Main.rand.NextFloat(-13f, 13f);
            Vector2 drift = -direction * Main.rand.NextFloat(2f, 5f) + side * Main.rand.NextFloat(-1f, 1f);
            MokouSkillFlameDust.Spawn(tail, drift, dark, light, Main.rand.NextFloat(0.8f, 1.35f) * fade);
        }
    }

    private float Fade => MathHelper.Clamp(Projectile.timeLeft / 9f, 0f, 1f);

    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
    {
        Vector2 dir = Projectile.velocity.SafeNormalize(Vector2.UnitX);
        Vector2 side = new(-dir.Y, dir.X);
        if (dir.X < 0f) side = -side;
        Vector2 center = Projectile.Center;
        float distance = 0f;
        // 鸟身是主判定，翅膀只取翼根；拖尾、大翼尖和透明区域不会造成伤害。
        return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                   center - dir * 27f, center + dir * 26f, 20f, ref distance)
            || Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(),
                   center - dir * 7f - side * 23f, center - dir * 15f + side * 15f, 15f, ref distance);
    }

    public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
    {
        if (damageDone > 0) target.AddBuff(BuffID.OnFire, BurnTicks);
    }

    public override void OnKill(int timeLeft)
    {
        if (Main.dedServ) return;
        for (int i = 0; i < 9; i++)
        {
            Vector2 drift = Main.rand.NextVector2Circular(4f, 4f) + Projectile.velocity * 0.12f;
            MokouSkillFlameDust.Spawn(Projectile.Center, drift, dark, light, Main.rand.NextFloat(0.85f, 1.5f));
        }
    }

    public override bool PreDraw(ref Color lightColor)
    {
        EnsureMasks(TextureAssets.Projectile[Type].Value);
        Vector2 origin = darkMask.Size() * new Vector2(0.68f, 0.53f);
        // 朝左时翻转贴图的本地 Y 轴，旋转后头仍朝向速度，上侧翼不会翻到下面。
        SpriteEffects flip = Projectile.velocity.X < 0f ? SpriteEffects.FlipVertically : SpriteEffects.None;
        Vector2 halfSize = Projectile.Size * 0.5f;
        for (int i = trailSamples - 1; i >= 0; i -= 2)
        {
            Vector2 previous = Projectile.oldPos[i] + halfSize;
            float weight = 1f - (i + 1f) / (TrailLength + 1f);
            DrawBird(previous, origin, BirdScale * (0.64f + weight * 0.22f), weight * weight * 0.24f * Fade, flip);
        }
        DrawBird(Projectile.Center, origin, BirdScale, Fade, flip);
        return false;
    }

    private void DrawBird(Vector2 world, Vector2 origin, float scale, float opacity, SpriteEffects flip)
    {
        Vector2 pos = world - Main.screenPosition;
        // FlipVertically 会镜像 SpriteBatch 的局部原点；补偿后鸟身轴心仍位于弹幕中心。
        if (flip != SpriteEffects.None) origin.Y = darkMask.Height - origin.Y;
        Main.spriteBatch.Draw(darkMask, pos, null, dark * opacity, Projectile.rotation, origin, scale, flip, 0f);
        // AlphaBlend 下用零 alpha 叠加亮区权重，不重复遮住背景，也无需切换 SpriteBatch。
        Color highlight = light * opacity;
        highlight.A = 0;
        Main.spriteBatch.Draw(lightMask, pos, null, highlight, Projectile.rotation, origin, scale, flip, 0f);
    }

    private static void EnsureMasks(Texture2D source)
    {
        if (darkMask != null) return;
        var pixels = new Color[source.Width * source.Height];
        var highlights = new Color[pixels.Length];
        source.GetData(pixels);
        // 只在第一次绘制时把灰度拆成两张权重图。不同技能颜色共享同一对纹理。
        for (int i = 0; i < pixels.Length; i++)
        {
            Color texel = pixels[i];
            float alpha = texel.A / 255f;
            float gray = alpha > 0f ? MathHelper.Clamp(texel.R / (255f * alpha), 0f, 1f) : 0f;
            float bright = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((gray - 0.18f) / 0.82f, 0f, 1f));
            float shadow = alpha * (1f - bright) * MathHelper.Lerp(0.43f, 1f, gray);
            float glow = alpha * bright;
            pixels[i] = new Color(shadow, shadow, shadow, alpha);
            highlights[i] = new Color(glow, glow, glow, alpha);
        }
        darkMask = new Texture2D(source.GraphicsDevice, source.Width, source.Height);
        darkMask.SetData(pixels);
        lightMask = new Texture2D(source.GraphicsDevice, source.Width, source.Height);
        lightMask.SetData(highlights);
    }

    public override void Unload()
    {
        Texture2D oldDark = darkMask, oldLight = lightMask;
        darkMask = lightMask = null;
        if (oldDark != null || oldLight != null)
            Main.QueueMainThreadAction(() => { oldDark?.Dispose(); oldLight?.Dispose(); });
    }
}
