using Microsoft.Xna.Framework;
using Mokou_Character.Skill;
using Terraria;
using Terraria.DataStructures;

namespace Mokou_Character.Character;

public partial class Mokou
{
    private MokouSacrificeReflectionSkill ReflectionSkill
        => GetSkill(MokouSacrificeReflectionSkill.SkillId) as MokouSacrificeReflectionSkill;
    private bool reflectionHitPending;
    private Vector2 reflectionDirection, reflectionContact;

    public override void ModifyHurt(ref Player.HurtModifiers modifiers)
    {
        base.ModifyHurt(ref modifiers);
        reflectionHitPending = false;
        if (Player.whoAmI == Main.myPlayer && IsSelected && !IsNirvana && !IsResurrecting && !modifiers.PvP
            && ReflectionSkill is { IsGuarding: true } skill
            && TryGetReflectionSource(modifiers.DamageSource, out reflectionDirection, out reflectionContact))
        {
            // 弹幕可能在 PostHurt 之前失活，接触位置和入射方向须在减伤时记录。
            reflectionHitPending = true;
            modifiers.FinalDamage *= skill.DamageTaken;
        }
    }

    public override void PostHurt(Player.HurtInfo info)
    {
        base.PostHurt(info);
        bool pending = reflectionHitPending;
        reflectionHitPending = false;
        // 仅真实受击且存活时反击；闪避、免疫和致死受击不会结算点数。
        if (pending && Player.whoAmI == Main.myPlayer && !Player.dead && Player.statLife > 0
            && IsSelected && !IsNirvana && !IsResurrecting && !info.PvP && info.Damage > 0
            && ReflectionSkill is { IsGuarding: true } skill)
            skill.Counter(reflectionContact, reflectionDirection);
    }

    private bool TryGetReflectionSource(PlayerDeathReason reason, out Vector2 direction, out Vector2 contact)
    {
        direction = contact = default;
        if (!reason.TryGetCausingEntity(out Entity source)) return false;
        Vector2 facing = new(Player.direction, 0f);
        Vector2 sourceCenter;
        switch (source)
        {
            case Projectile { active: true, hostile: true } projectile:
                direction = (-projectile.velocity).SafeNormalize((projectile.Center - Player.Center).SafeNormalize(facing));
                sourceCenter = projectile.Center;
                break;
            case NPC { active: true, friendly: false } npc:
                direction = (npc.Center - Player.Center).SafeNormalize(facing);
                sourceCenter = npc.Center;
                break;
            default:
                return false;
        }
        Vector2 half = Player.Size * 0.5f - Vector2.One;
        Vector2 local = Vector2.Clamp(sourceCenter - Player.Center, -half, half);
        if (Vector2.Dot(local, direction) < 4f) local = direction * System.Math.Min(half.X, half.Y);
        contact = Player.Center + local;
        return true;
    }
}
