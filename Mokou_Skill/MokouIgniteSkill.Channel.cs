using CharacterRely.Animation;
using Microsoft.Xna.Framework;
using Mokou_Character.Animation;
using Mokou_Character.Character;
using Terraria;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

public sealed partial class MokouIgniteSkill
{
    private Projectile channelBeam;
    private int channelIdentity, channelFacing;
    private Vector2 channelPosition;
    private bool channelWasAttached;
    private SpinePlayer channelAnimator;
    private MokouIgnitePose channelPose;

    /// <summary>动作直接跟随已同步的光柱；远端玩家也可得到同一姿势和移动锁定。</summary>
    internal bool IsChanneling => channelBeam is { active: true }
        && channelBeam.identity == channelIdentity && channelBeam.owner == Player.whoAmI
        && channelBeam.type == ModContent.ProjectileType<MokouIgniteExplosionProjectile>()
        && Owner is Mokou { IsSelected: true, IsNirvana: false }
        && Player.active && !Player.dead;

    internal void AttachChannel(Projectile beam, int facing)
    {
        if (ReferenceEquals(channelBeam, beam) && channelIdentity == beam.identity) return;
        ClearChannelPose();
        channelBeam = beam;
        channelIdentity = beam.identity;
        channelFacing = facing < 0 ? -1 : 1;
        channelPosition = beam.Center - new Vector2(Player.width * 0.5f, Player.height);
        channelWasAttached = true;
        HoldPosition();
    }

    internal void HoldPosition()
    {
        if (!IsChanneling) return;
        Player.position = channelPosition;
        Player.velocity = Vector2.Zero;
        Player.jump = 0;
        Player.fallStart = (int)(Player.position.Y / 16f);
        Player.ChangeDir(channelFacing);
    }

    /// <summary>在基础动画及原版持物适配之后注册，避免蓄力姿势被下一次绘制覆盖。</summary>
    internal void UpdateChannelPose()
    {
        if (!IsChanneling || Main.dedServ) { ClearChannelPose(); return; }
        SpinePlayer animator = ((Mokou)Owner).Animator;
        if (animator == null || animator.IsDisposed) return;
        if (!ReferenceEquals(animator, channelAnimator))
        {
            ClearChannelPose();
            channelAnimator = animator;
            channelPose = new MokouIgnitePose(animator.Skeleton);
            channelAnimator.WorldPoseApplied += channelPose.Apply;
        }
        channelPose.Update((int)channelBeam.ai[0], MokouIgniteExplosionProjectile.Lifetime);
    }

    internal void DetachChannel(Projectile beam)
    {
        if (!ReferenceEquals(channelBeam, beam) || beam.identity != channelIdentity) return;
        channelBeam = null;
        ClearChannelPose();
        if (IsActive && !awaitingConfirmation) End();
    }

    private void StopChannel()
    {
        Projectile beam = channelBeam;
        channelBeam = null;
        ClearChannelPose();
        if (beam is { active: true } && beam.identity == channelIdentity && beam.owner == Main.myPlayer
            && beam.type == ModContent.ProjectileType<MokouIgniteExplosionProjectile>()) beam.Kill();
    }

    private void ClearChannelPose()
    {
        if (channelAnimator != null && !channelAnimator.IsDisposed && channelPose != null)
            channelAnimator.WorldPoseApplied -= channelPose.Apply;
        channelAnimator = null;
        channelPose = null;
    }
}
