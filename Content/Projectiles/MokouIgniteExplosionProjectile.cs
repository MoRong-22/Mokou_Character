using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Character;
using Mokou_Character.Content.Dusts;
using Mokou_Character.SkillVisuals;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>消耗 8 点怒意的光柱：每个命中的敌怪体节独立结算一次百分比伤害。</summary>
public sealed class MokouIgniteExplosionProjectile : ModProjectile
{
    public const int Lifetime = IgniteExplosionShape.Lifetime;
    private Asset<Effect> effectAsset;
    private Color darkColor, flameColor;
    private bool hasColors;
    private int channelFacing = 1;
    private int Age => (int)Projectile.ai[0];
    private bool Empowered => Projectile.ai[1] == 1f;
    private float HalfWidth => Math.Max(1f, Projectile.ai[2]);
    public override string Texture => "Terraria/Images/MagicPixel";

    public override void SetStaticDefaults()
        => ProjectileID.Sets.DrawScreenCheckFluff[Type] = IgniteExplosionShape.Height;

    public override void SetDefaults()
    {
        Projectile.width = 200;
        Projectile.height = IgniteExplosionShape.Height;
        Projectile.friendly = true;
        Projectile.DamageType = DamageClass.Magic;
        Projectile.penetrate = -1;
        Projectile.timeLeft = Lifetime;
        Projectile.tileCollide = false;
        Projectile.ignoreWater = true;
        // 局部免疫按 NPC 槽位记录：每段可中一次，同一段在这一束光柱内不再受击。
        Projectile.usesLocalNPCImmunity = true;
        Projectile.localNPCHitCooldown = -1;
    }

    public override void OnSpawn(IEntitySource source)
    {
        MokouSkillFlameDust.GetColors(Projectile.owner, out darkColor, out flameColor);
        hasColors = true;
    }

    internal void SetColors(Color dark, Color light)
    {
        darkColor = dark;
        flameColor = light;
        hasColors = true;
    }

    internal void BeginChannel(int facing)
    {
        channelFacing = facing < 0 ? -1 : 1;
        if ((uint)Projectile.owner < Main.maxPlayers)
            IgniteDetonation.FindSkill(Main.player[Projectile.owner].GetModPlayer<Mokou>())?.AttachChannel(Projectile, channelFacing);
    }

    public override void SendExtraAI(BinaryWriter writer)
    {
        writer.Write(darkColor.PackedValue);
        writer.Write(flameColor.PackedValue);
        writer.Write((sbyte)channelFacing);
    }

    public override void ReceiveExtraAI(BinaryReader reader)
    {
        SetColors(new Color { PackedValue = reader.ReadUInt32() }, new Color { PackedValue = reader.ReadUInt32() });
        BeginChannel(reader.ReadSByte());
    }

    public override bool ShouldUpdatePosition() => false;
    public override bool? CanDamage() => Projectile.owner == Main.myPlayer && IgniteExplosionShape.IsDamageTick(Age) ? null : false;
    public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        => IgniteExplosionShape.Hitbox(Projectile.Center, HalfWidth).Intersects(targetHitbox);

    public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
    {
        // 共用生命条只影响百分比伤害的基数，不合并不同体节的命中。
        int maximumLife = (uint)target.realLife < Main.maxNPCs ? Main.npc[target.realLife].lifeMax : target.lifeMax;
        int damage = IgniteExplosionShape.Damage(maximumLife, Empowered, Mokou.EmpoweredSkillDamageMultiplier);
        modifiers.DisableCrit();
        // 百分比伤害经正常命中/联机管线处理，不被防御、浮动或暴击改成其他百分比。
        modifiers.ModifyHitInfo += (ref NPC.HitInfo hit) =>
        {
            hit.Damage = damage;
            hit.SourceDamage = damage;
            hit.Crit = false;
        };
    }

    public override void AI()
    {
        if ((uint)Projectile.owner >= Main.maxPlayers) { Projectile.Kill(); return; }
        Mokou character = Main.player[Projectile.owner].GetModPlayer<Mokou>();
        if (!character.Player.active || character.Player.dead || !character.IsSelected || character.IsNirvana)
        {
            Projectile.Kill();
            return;
        }
        Projectile.ai[0]++;
        IgniteDetonation.FindSkill(character)?.AttachChannel(Projectile, channelFacing);
        if (Main.dedServ) return;
        if (Age == 1) SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.8f, Pitch = -0.35f }, Projectile.Center);
        float fade = MathHelper.Clamp(Projectile.timeLeft / 20f, 0f, 1f);
        Lighting.AddLight(Projectile.Center - Vector2.UnitY * 24f, flameColor.ToVector3() * fade);
    }

    public override void OnKill(int timeLeft)
    {
        if ((uint)Projectile.owner < Main.maxPlayers)
            IgniteDetonation.FindSkill(Main.player[Projectile.owner].GetModPlayer<Mokou>())?.DetachChannel(Projectile);
    }

    public override bool PreDraw(ref Color lightColor)
    {
        if (Age < 1 || Age >= Lifetime || (uint)Projectile.owner >= Main.maxPlayers) return false;
        if (!hasColors) MokouSkillFlameDust.GetColors(Projectile.owner, out darkColor, out flameColor);
        effectAsset ??= ModContent.Request<Effect>("Mokou_Character/Assets/Effects/IgniteExplosion", AssetRequestMode.ImmediateLoad);
        Effect effect = effectAsset.Value;
        effect.Parameters["uTime"].SetValue(Age / 60f);
        effect.Parameters["uDuration"].SetValue(Lifetime / 60f);
        effect.Parameters["uDarkColor"].SetValue(darkColor.ToVector3());
        effect.Parameters["uLightColor"].SetValue(flameColor.ToVector3());
        Texture2D pixel = TextureAssets.MagicPixel.Value;
        Vector2 size = new(HalfWidth * 4f);
        Vector2 fireCenter = Main.player[Projectile.owner].Center - Main.screenPosition;
        Main.spriteBatch.End();
        try
        {
            Main.spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, RasterizerState.CullNone, effect, Main.GameViewMatrix.TransformationMatrix);
            Main.spriteBatch.Draw(pixel, fireCenter, null, Color.White, 0f,
                new Vector2(pixel.Width * 0.5f, pixel.Height * 0.5f), size / pixel.Size(), SpriteEffects.None, 0f);
        }
        finally
        {
            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState,
                DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
        }
        return false;
    }
}
