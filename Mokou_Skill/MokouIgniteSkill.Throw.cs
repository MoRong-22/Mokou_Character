using CharacterRely.Animation;
using Microsoft.Xna.Framework;
using Mokou_Character.Animation;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

public sealed partial class MokouIgniteSkill
{
    private Vector2 throwVelocity;
    private int throwFacing;
    private SpinePlayer throwAnimator;
    private MokouTalismanThrowPose throwPose;

    internal bool IsThrowing => IsActive && !detonating;

    private bool BeginThrow()
    {
        throwVelocity = IgniteTalismanMotion.Launch(Player.MountedCenter, Main.MouseWorld, Player.direction);
        throwFacing = throwVelocity.X == 0f ? Player.direction : throwVelocity.X < 0f ? -1 : 1;
        Player.ChangeDir(throwFacing);
        return true;
    }

    internal void UpdateThrowPose()
    {
        if (!IsThrowing) return;
        Player.ChangeDir(throwFacing);
        SpinePlayer animator = Owner.Animator;
        animator.FlipX = throwFacing < 0;
        if (ReferenceEquals(animator, throwAnimator)) return;
        ClearThrowPose();
        throwAnimator = animator;
        throwPose = new MokouTalismanThrowPose(animator);
        animator.WorldPoseApplied += ApplyThrowPose;
    }

    private void ApplyThrowPose()
    {
        if (IsThrowing) throwPose?.Apply(ElapsedTicks, throwVelocity, throwFacing);
    }

    private bool ReleaseTalisman()
    {
        UpdateThrowPose();
        throwAnimator.RefreshWorldPose();
        Vector2 origin = throwPose.TryGetHandTip(out Vector2 tip)
            ? Player.Bottom + tip * Owner.CharacterScale : Player.MountedCenter;
        int index = Projectile.NewProjectile(Player.GetSource_FromThis("CharacterSkill:" + Id), origin,
            throwVelocity, ModContent.ProjectileType<MokouIgniteTalismanProjectile>(), 0, 0f, Player.whoAmI);
        return (uint)index < Main.maxProjectiles && Main.projectile[index].active;
    }

    private void ClearThrowPose()
    {
        if (throwAnimator != null && !throwAnimator.IsDisposed)
            throwAnimator.WorldPoseApplied -= ApplyThrowPose;
        throwAnimator = null;
        throwPose = null;
    }
}
