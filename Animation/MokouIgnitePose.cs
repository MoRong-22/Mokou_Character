using System;
using Microsoft.Xna.Framework;
using Spine;

namespace Mokou_Character.Animation;

/// <summary>自爆蓄力：双脚撑开、屈膝沉身、双臂收腰、抬头发力。只重建世界姿势，不改动画资源。</summary>
internal sealed class MokouIgnitePose
{
    private readonly Skeleton target, pose;
    private readonly LocalPose[] start;
    private readonly Bone hips, chest, head, frontArm, frontHand, backArm, backHand;
    private readonly Leg frontLeg, backLeg;
    private readonly Bone[] hair;
    private float weight;
    private bool releasing;

    internal MokouIgnitePose(Skeleton target)
    {
        this.target = target;
        pose = new Skeleton(target.Data);
        pose.UpdateWorldTransform();
        start = new LocalPose[target.Bones.Count];
        ReadStart();
        hips = Find("body_2"); chest = Find("body_1"); head = Find("head");
        frontArm = Find("front_arm"); frontHand = Find("front_hand");
        backArm = Find("back_arm"); backHand = Find("back_hand");
        frontLeg = new(Find("front_leg_1"), Find("front_leg_2"), Find("front_foot"));
        backLeg = new(Find("back_leg_1"), Find("back_leg_2"), Find("back_foot"));
        hair = new[] { Find("back_fair_2"), Find("back_fair_3"), Find("back_fair_4"), Find("back_fair_5"), Find("back_fair_6") };
    }

    private Bone Find(string name) => pose.FindBone(name)
        ?? throw new InvalidOperationException("自爆蓄力缺少骨骼：" + name);
    private static float Ease(float t) => MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(t, 0f, 1f));

    internal void Update(int tick, int duration)
    {
        releasing = tick >= duration - 14;
        weight = Ease(tick / 12f) * (1f - Ease((tick - duration + 14f) / 14f));
        float breath = MathF.Sin(tick * 0.12f);
        pose.SetBonesToSetupPose();
        hips.Y -= 28f + breath * 1.8f;
        hips.Rotation -= 3f;
        chest.Rotation += 6f + breath * 0.7f;
        head.Rotation += 14f;
        for (int i = 0; i < hair.Length; i++)
            hair[i].Rotation -= 6f + i * 1.6f + MathF.Sin(tick * 0.19f - i * 0.7f) * (2f + i * 0.5f);
        pose.UpdateWorldTransform();
        // 在未镜像的模型坐标中摆姿势；朝左仅由播放器镜像，避免左右反转两次。
        Aim(frontArm, -130f + breath * 0.8f);
        Aim(frontHand, -52f);
        Aim(backArm, -48f - breath * 0.8f);
        Aim(backHand, -128f);
        PlantFoot(frontLeg, -32f);
        PlantFoot(backLeg, 32f);
        pose.UpdateWorldTransform();
    }

    private void Aim(Bone bone, float degrees)
    {
        float angle = MathHelper.ToRadians(degrees), c = MathF.Cos(angle), s = MathF.Sin(angle);
        Bone parent = bone.Parent;
        bone.Rotation = MathHelper.ToDegrees(MathF.Atan2(parent.A * s - parent.C * c,
            parent.D * c - parent.B * s)) - bone.ShearX;
        pose.UpdateWorldTransform();
    }

    private void PlantFoot(Leg leg, float spread)
    {
        Bone upper = leg.Upper, lower = leg.Lower, foot = leg.Foot;
        Vector2 ankle = leg.Ankle + new Vector2(spread, 0f);
        upper.Parent.WorldToLocal(ankle.X, ankle.Y, out float tx, out float ty);
        Vector2 delta = new(tx - upper.X, ty - upper.Y);
        float l1 = new Vector2(lower.X, lower.Y).Length(), l2 = new Vector2(foot.X, foot.Y).Length();
        float cosine = Math.Clamp((delta.LengthSquared() - l1 * l1 - l2 * l2) / (2f * l1 * l2), -0.999f, 0.999f);
        float knee = -MathF.Acos(cosine);
        float thigh = MathF.Atan2(delta.Y, delta.X) - MathF.Atan2(l2 * MathF.Sin(knee), l1 + l2 * MathF.Cos(knee));
        float offset1 = MathF.Atan2(lower.Y, lower.X), offset2 = MathF.Atan2(foot.Y, foot.X);
        upper.Rotation = MathHelper.ToDegrees(thigh - offset1);
        lower.Rotation = MathHelper.ToDegrees(knee + offset1 - offset2);
        pose.UpdateWorldTransform();
        Aim(foot, leg.FootAngle);
    }

    internal void Apply()
    {
        if (releasing) ReadStart();
        for (int i = 0; i < start.Length; i++)
        {
            LocalPose a = start[i]; Bone b = pose.Bones.Items[i];
            float rotation = a.Rotation + MathHelper.ToDegrees(MathHelper.WrapAngle(
                MathHelper.ToRadians(b.Rotation - a.Rotation))) * weight;
            target.Bones.Items[i].UpdateWorldTransform(MathHelper.Lerp(a.X, b.X, weight),
                MathHelper.Lerp(a.Y, b.Y, weight), rotation, MathHelper.Lerp(a.ScaleX, b.ScaleX, weight),
                MathHelper.Lerp(a.ScaleY, b.ScaleY, weight), MathHelper.Lerp(a.ShearX, b.ShearX, weight),
                MathHelper.Lerp(a.ShearY, b.ShearY, weight));
        }
    }

    private void ReadStart()
    {
        for (int i = 0; i < start.Length; i++)
        {
            Bone b = target.Bones.Items[i];
            start[i] = new(b.AX, b.AY, b.AppliedRotation, b.AScaleX, b.AScaleY, b.AShearX, b.AShearY);
        }
    }
    private readonly record struct LocalPose(float X, float Y, float Rotation, float ScaleX, float ScaleY, float ShearX, float ShearY);
    private sealed class Leg
    {
        internal readonly Bone Upper, Lower, Foot;
        internal readonly Vector2 Ankle;
        internal readonly float FootAngle;
        internal Leg(Bone upper, Bone lower, Bone foot)
        {
            Upper = upper; Lower = lower; Foot = foot;
            Ankle = new(foot.WorldX, foot.WorldY);
            FootAngle = MathHelper.ToDegrees(MathF.Atan2(foot.C, foot.A));
        }
    }
}
