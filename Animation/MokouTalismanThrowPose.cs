using System;
using CharacterRely.Animation;
using Microsoft.Xna.Framework;
using Spine;

namespace Mokou_Character.Animation;

/// <summary>着火符的上半身动作。叠加在当前姿势上，保留腿部动画。</summary>
internal sealed class MokouTalismanThrowPose
{
    internal const int ReleaseTick = 8, Duration = 18;
    private const int DrawBackTick = 4, FollowThroughTick = 11;
    private readonly Bone frontArm, frontHand, backArm;

    internal MokouTalismanThrowPose(SpinePlayer animator)
    {
        frontArm = animator.Skeleton.FindBone("front_arm");
        frontHand = animator.Skeleton.FindBone("front_hand");
        backArm = animator.Skeleton.FindBone("back_arm");
    }

    internal bool TryGetHandTip(out Vector2 tip)
    {
        tip = default;
        if (frontHand == null) return false;
        // Spine 的 Y 向上，弹幕使用泰拉瑞亚坐标的 Y 向下。
        float length = frontHand.Data.Length;
        tip = new Vector2(frontHand.WorldX + frontHand.A * length, -(frontHand.WorldY + frontHand.C * length));
        return true;
    }

    internal void Apply(int tick, Vector2 aim, int facing)
    {
        if (frontArm == null || frontHand?.Parent != frontArm) return;

        float drawBack = Ease(tick / (float)DrawBackTick);
        float flick = Ease((tick - DrawBackTick) / (float)(ReleaseTick - DrawBackTick));
        float followThrough = Ease((tick - ReleaseTick) / (float)(FollowThroughTick - ReleaseTick));
        float recover = Ease((tick - FollowThroughTick) / (float)(Duration - FollowThroughTick));
        float weight = drawBack * (1f - recover);
        if (weight <= 0f) return;

        // 以面向右侧的模型空间编排角度，再根据角色朝向镜像到当前世界姿势。
        float pitch = MathF.Atan2(-aim.Y, MathF.Abs(aim.X));
        float arm = MathHelper.ToRadians(MathHelper.Lerp(73f, 0f, flick) - 25f * followThrough);
        float wrist = MathHelper.ToRadians(MathHelper.Lerp(135f, 0f, flick) - 45f * followThrough);
        Aim(frontArm, pitch + arm, facing, weight);
        Aim(frontHand, pitch + wrist, facing, weight);
        UpdateChildren(frontHand);
        if (backArm != null)
        {
            Rotate(backArm, backArm.AppliedRotation - (10f + 18f * flick) * weight);
            UpdateChildren(backArm);
        }
    }

    private static float Ease(float t) => MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(t, 0f, 1f));

    private static void Aim(Bone bone, float angle, int facing, float weight)
    {
        Bone parent = bone.Parent;
        if (parent == null) return;
        Vector2 direction = new(MathF.Cos(angle) * facing, MathF.Sin(angle));
        parent.WorldToLocal(parent.WorldX + direction.X, parent.WorldY + direction.Y, out float x, out float y);
        float from = bone.AppliedRotation;
        float delta = MathHelper.WrapAngle(MathF.Atan2(y, x) - MathHelper.ToRadians(from + bone.AShearX));
        Rotate(bone, from + MathHelper.ToDegrees(delta) * weight);
    }

    private static void Rotate(Bone bone, float rotation)
        => bone.UpdateWorldTransform(bone.AX, bone.AY, rotation, bone.AScaleX, bone.AScaleY, bone.AShearX, bone.AShearY);

    private static void UpdateChildren(Bone bone)
    {
        foreach (Bone child in bone.Children)
        {
            Rotate(child, child.AppliedRotation);
            UpdateChildren(child);
        }
    }
}
