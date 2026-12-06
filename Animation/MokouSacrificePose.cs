using System;
using Microsoft.Xna.Framework;
using Mokou_Character.SkillVisuals;
using Spine;

namespace Mokou_Character.Animation;

/// <summary>
/// 舍身击程序动作：从实际显示姿势切入，前臂领身、双腿错开，收招混回本帧基础动作。
/// 只改世界矩阵，不污染动画局部属性；Apply 可在同帧绘制多次而不累加。
/// </summary>
internal sealed class MokouSacrificePose
{
    private readonly Skeleton skeleton, pose;
    private readonly LocalPose[] start, destination;
    private readonly Bone hips, chest, head, frontArm, frontHand, backArm, backHand;
    private readonly Bone frontLeg, frontShin, backLeg, backShin;
    private readonly Bone[] hair;
    private bool releasing;
    private float blend;

    internal MokouSacrificePose(Skeleton skeleton)
    {
        this.skeleton = skeleton;
        pose = new Skeleton(skeleton.Data);
        start = new LocalPose[skeleton.Bones.Count];
        destination = new LocalPose[start.Length];
        hips = Find("body_2"); chest = Find("body_1"); head = Find("head");
        frontArm = Find("front_arm"); frontHand = Find("front_hand");
        backArm = Find("back_arm"); backHand = Find("back_hand");
        frontLeg = Find("front_leg_1"); frontShin = Find("front_leg_2");
        backLeg = Find("back_leg_1"); backShin = Find("back_leg_2");
        hair = new[] { Find("back_fair_2"), Find("back_fair_3"), Find("back_fair_4"),
            Find("back_fair_5"), Find("back_fair_6") };
        Capture();
    }

    private Bone Find(string name) => pose.FindBone(name)
        ?? throw new InvalidOperationException("舍身击缺少骨骼：" + name);

    /// <summary>起手、连续转向或开始收招时调用，记录当前可见姿势。</summary>
    internal void Capture()
    {
        ReadApplied(skeleton, start);
        blend = 0f;
    }

    internal void Travel(int tick, Vector2 direction)
    {
        releasing = false;
        blend = SacrificeDashMotion.Smooth(tick / (float)SacrificeDashMotion.PoseInTicks);
        pose.SetBonesToSetupPose();
        // 统一在未镜像、Y 向上的模型空间制作；朝左只交给播放器镜像一次。
        float pitch = MathHelper.ToDegrees(MathF.Atan2(-direction.Y, Math.Abs(direction.X)));
        float drive = SacrificeDashMotion.Smooth(tick / 7f);
        float settle = SacrificeDashMotion.Smooth((tick - 29f) / 10f);
        float lean = MathHelper.Lerp(17f, 27f, drive) * (1f - settle * 0.35f);
        hips.Rotation -= lean - pitch * 0.16f;
        chest.Rotation -= 7f;
        hips.Y -= MathHelper.Lerp(24f, 10f, drive);
        // 抬住头部，视线略随方向；躯干始终保留竖直分量，不再整个人头朝前。
        head.Rotation += lean + 7f - pitch * 0.02f;
        frontLeg.Rotation += 105f - settle * 40f;
        frontShin.Rotation -= 130f - settle * 50f;
        backLeg.Rotation -= 25f - settle * 8f;
        backShin.Rotation -= 16f;
        for (int i = 0; i < hair.Length; i++)
            hair[i].Rotation -= (10f + i * 2f) * drive
                + MathF.Sin(tick * 0.23f - i * 0.7f) * (2f + i);
        pose.UpdateWorldTransform();

        // 前上臂伸到身前，前臂微屈上抬；后手收在腰侧。
        Aim(frontArm, -22f + pitch * 0.62f);
        Aim(frontHand, 24f + pitch * 0.62f);
        Aim(backArm, -125f + pitch * 0.12f);
        Aim(backHand, -38f + pitch * 0.12f);
        ReadLocal(pose, destination);
    }

    private void Aim(Bone bone, float degrees)
    {
        Bone parent = bone.Parent;
        float a = MathHelper.ToRadians(degrees), c = MathF.Cos(a), s = MathF.Sin(a);
        bone.Rotation = MathHelper.ToDegrees(MathF.Atan2(parent.A * s - parent.C * c,
            parent.D * c - parent.B * s)) - bone.ShearX;
        pose.UpdateWorldTransform();
    }

    internal void Release(float progress)
    {
        releasing = true;
        blend = SacrificeDashMotion.Smooth(progress);
    }

    internal void Apply()
    {
        // 必须先读取全部局部变换，再改父骨骼，否则子骨骼反算会混入本次偏移。
        if (releasing) ReadApplied(skeleton, destination);
        for (int i = 0; i < start.Length; i++)
        {
            LocalPose a = start[i], b = destination[i];
            float rotation = a.Rotation + MathHelper.ToDegrees(MathHelper.WrapAngle(
                MathHelper.ToRadians(b.Rotation - a.Rotation))) * blend;
            skeleton.Bones.Items[i].UpdateWorldTransform(
                MathHelper.Lerp(a.X, b.X, blend), MathHelper.Lerp(a.Y, b.Y, blend), rotation,
                MathHelper.Lerp(a.ScaleX, b.ScaleX, blend), MathHelper.Lerp(a.ScaleY, b.ScaleY, blend),
                MathHelper.Lerp(a.ShearX, b.ShearX, blend), MathHelper.Lerp(a.ShearY, b.ShearY, blend));
        }
    }

    private static void ReadApplied(Skeleton source, LocalPose[] output)
    {
        for (int i = 0; i < output.Length; i++)
        {
            Bone b = source.Bones.Items[i];
            output[i] = new(b.AX, b.AY, b.AppliedRotation, b.AScaleX, b.AScaleY, b.AShearX, b.AShearY);
        }
    }

    private static void ReadLocal(Skeleton source, LocalPose[] output)
    {
        for (int i = 0; i < output.Length; i++)
        {
            Bone b = source.Bones.Items[i];
            output[i] = new(b.X, b.Y, b.Rotation, b.ScaleX, b.ScaleY, b.ShearX, b.ShearY);
        }
    }

    private readonly record struct LocalPose(float X, float Y, float Rotation,
        float ScaleX, float ScaleY, float ShearX, float ShearY);
}
