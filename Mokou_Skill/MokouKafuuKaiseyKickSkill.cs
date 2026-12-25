using System;
using CharacterRely.Animation;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>地面蓄力上冲旋踢后再次按键飞踢；空中起手直接使用富士火山，朝鼠标飞踢并在落地处喷出火柱。</summary>
public sealed class MokouKafuuKaiseyKickSkill : CharacterRely.Content.SkillSystem.Skill, IMokouActionSkill
{
    public const string SkillId = "kafuu_kaisey_kick";
    /// <summary>成功释放时立即扣除的生命，必须至少保留 1 点生命。</summary>
    public const int LifeCost = 50;

    private const int ChargeTicks = 22;
    private const int RiseTicks = 24;
    private const int SpinTicks = 12;
    /// <summary>旋踢后等待第二次按键的滞空时间，90 tick 为 1.5 秒。</summary>
    private const int FollowUpWindowTicks = 90;
    private const int DiveTicksLimit = 150;
    private const int LandingTicks = 12;
    private const int Duration = ChargeTicks + RiseTicks + SpinTicks + FollowUpWindowTicks + DiveTicksLimit
        + MokouKickExplosionProjectile.EmpoweredLifetime + LandingTicks;

    private MokouSkillDamageSnapshot damageSnapshot;
    private const float RiseStartSpeed = -15f;
    private const float RiseEndSpeed = -4.5f;
    private const float DiveSpeed = 18f;

    private static readonly SkillInfo InfoData = new(
        SkillId,
        "{$Mods.Mokou_Character.Skills.Kick.Name}", "{$Mods.Mokou_Character.Skills.Kick.Description}",
        cooldownTicks: 300,
        durationTicks: Duration,
        maxCount: 1,
        cost: 0);

    private SpinePlayer animator;
    private int facingDirection;
    private float targetHeadAngle;
    private int diveTicks;
    private int landingTicks;
    private int spinProjectile = -1;
    private int diveProjectile = -1;
    private Projectile landingExplosion;
    private int landingExplosionIdentity;
    private bool isLanding, actionReleased;
    private bool previousNoFallDamage;
    // 第一段起手时锁定，旋踢、第二次按键的飞踢和落地火柱共用本次强化。
    private bool empoweredCast;
    private bool diveRequested, reachedDiveTarget;
    // 只在起手时判定，地面技能自行升空后仍继续原本的旋踢流程。
    private bool startedAirborne;
    private Vector2 diveTarget, diveDirection, diveVelocity;
    /// <summary>追击等待和落地收势期间可恢复输入；火柱及其飞弹仍属于本次技能，全部结束后才结算强化。</summary>
    // 地面旋踢后的追击窗口保留输入判定，但不再锁住移动、普攻和其他技能。
    private bool AwaitingFollowUp => !startedAirborne && !isLanding && !diveRequested
        && ElapsedTicks > ChargeTicks + RiseTicks + SpinTicks;
    public bool IsPerformingAction => IsActive && !actionReleased && !AwaitingFollowUp;

    private bool ExplosionActive => landingExplosion != null && landingExplosion.active
        && landingExplosion.identity == landingExplosionIdentity && landingExplosion.owner == Player.whoAmI
        && landingExplosion.type == ModContent.ProjectileType<MokouKickExplosionProjectile>();

    public MokouKafuuKaiseyKickSkill() : base(InfoData) { }

    /// <summary>允许地面与空中起手；释放频率由生命消耗、充能和冷却控制。</summary>
    protected override bool CanUse()
        => !Main.dedServ && Player.whoAmI == Main.myPlayer
            && !Player.CCed && !Player.pulley && !Player.mount.Active
            && Player.itemAnimation == 0 && Player.heldProj < 0
            && Owner is Mokou character && character.CanSpendSkillLife(LifeCost)
            && !character.IsNirvana
            && !character.IsPhoenixChanting
            && !character.HasBlockingSkillAction(this);

    protected override bool OnUse()
        => ((Mokou)Owner).TryUseSkillWithLifeCost(this, LifeCost, BeginCast);

    private bool BeginCast(bool empowered)
    {
        var character = (Mokou)Owner;
        empoweredCast = empowered;
        damageSnapshot = MokouSkillBalance.Capture(Player, empowered);
        animator = character.Animator;
        if (animator == null || animator.IsDisposed) return false;
        startedAirborne = !IsGrounded();
        facingDirection = Main.MouseWorld.X < Player.Center.X ? -1 : 1;
        targetHeadAngle = 0f;
        Player.ChangeDir(facingDirection);
        animator.FlipX = facingDirection < 0;

        diveTicks = 0;
        landingTicks = 0;
        isLanding = actionReleased = false;
        diveRequested = reachedDiveTarget = false;
        diveTarget = diveDirection = diveVelocity = Vector2.Zero;
        spinProjectile = -1;
        diveProjectile = -1;
        landingExplosion = null;
        previousNoFallDamage = Player.noFallDmg;
        Player.velocity = Vector2.Zero;
        Player.noFallDmg = true;
        animator.WorldPoseApplied += ApplyKickPose;
        if (startedAirborne)
        {
            diveTarget = Main.MouseWorld;
            diveRequested = true;
            BeginDive();
            diveVelocity = diveDirection * DiveSpeed;
            Player.velocity = diveVelocity;
            ApplyDivePose(1f);
        }
        else
            ApplyChargePose(0f);
        _ = character.VanillaActions;
        return true;
    }

    protected override void UpdateActive()
    {
        var character = (Mokou)Owner;
        if (Player.CCed || Player.pulley || Player.mount.Active || Player.dead
            || character.IsNirvana || animator == null || animator.IsDisposed)
        {
            End(interrupted: true);
            return;
        }

        int tick = ElapsedTicks;
        if (isLanding)
        {
            landingTicks++;
            if (landingTicks <= LandingTicks)
            {
                Player.velocity = Vector2.Zero;
                Player.noFallDmg = true;
                ApplyLandingPose(landingTicks / (float)LandingTicks);
                if (landingTicks == LandingTicks) ReleaseAction();
            }
            // 不重复写速度和骨骼，允许自由移动；等本次火柱和飞弹全部结束再结算。
            if (landingTicks >= LandingTicks && !ExplosionActive) End();
            return;
        }

        Player.noFallDmg = true;
        ReadFollowUpInput();
        Player.ChangeDir(facingDirection);
        animator.FlipX = facingDirection < 0;

        if (startedAirborne)
        {
            UpdateDive();
            return;
        }

        if (tick <= ChargeTicks)
        {
            Player.velocity = new Vector2(0f, Player.velocity.Y);
            ApplyChargePose(tick / (float)ChargeTicks);
            return;
        }

        int riseTick = tick - ChargeTicks;
        if (riseTick <= RiseTicks)
        {
            float progress = Ease((riseTick - 1) / (float)(RiseTicks - 1));
            Player.velocity = new Vector2(0f, MathHelper.Lerp(RiseStartSpeed, RiseEndSpeed, progress));
            ApplyRisePose(progress);
            return;
        }

        int spinTick = riseTick - RiseTicks;
        if (spinTick <= SpinTicks)
        {
            if (spinTick == 1)
                spinProjectile = SpawnHitbox(0f, damageSnapshot.Base.Spin, SpinTicks);

            float progress = (spinTick - 1) / (float)(SpinTicks - 1);
            Player.velocity = Vector2.Zero;
            ApplySpinPose(progress);
            return;
        }

        if (!diveRequested)
        {
            Player.velocity = Vector2.Zero;
            ApplySpinPose(1f);
            if (spinTick - SpinTicks >= FollowUpWindowTicks)
                End();
            return;
        }

        UpdateDive();
    }

    /// <summary>地面技能的第二段与空中直接释放共用飞踢、命中和落地逻辑。</summary>
    private void UpdateDive()
    {
        if (diveTicks == 0)
            BeginDive();
        else if (HasLanded())
        {
            StartLanding();
            return;
        }

        // 朝起手或第二次按键锁定的位置直线飞踢；抵达目标或撞墙/撞顶后自然下落。
        // 水平飞踢的 Y 速度为零，不代表已经接触地面。
        if (diveTicks > 0 && !reachedDiveTarget)
        {
            reachedDiveTarget = Vector2.Dot(diveTarget - Player.Center, diveDirection) <= DiveSpeed
                || (Math.Abs(diveVelocity.X) > 0.1f && Player.velocity.X == 0f)
                || (diveVelocity.Y < -0.1f && Player.velocity.Y == 0f);
        }

        diveTicks++;
        if (diveTicks == 1)
            diveProjectile = SpawnHitbox(1f, damageSnapshot.Base.Dive, DiveTicksLimit);

        float diveProgress = MathHelper.Clamp(diveTicks / 36f, 0f, 1f);
        diveVelocity = reachedDiveTarget
            ? new Vector2(Player.velocity.X * 0.94f, Math.Min(15f, Math.Max(0f, Player.velocity.Y) + 0.55f))
            : diveDirection * DiveSpeed;
        Player.velocity = diveVelocity;
        ApplyDivePose(startedAirborne ? 1f : diveProgress);

        // 超时只是中断俯冲；只有前面的实际落地分支允许爆炸。
        if (diveTicks >= DiveTicksLimit)
            End(interrupted: true);
    }

    /// <summary>按当前装配槽读取新的按下事件；不写死 C 键，也不再次调用扣费入口。</summary>
    private void ReadFollowUpInput()
    {
        var character = (Mokou)Owner;
        if (ElapsedTicks <= 1 || diveRequested || isLanding || Main.dedServ
            || Player.whoAmI != Main.myPlayer || Main.gameMenu || Main.gamePaused
            || Main.blockInput || Main.drawingPlayerChat || Main.editSign || Main.editChest
            || Main.playerInventory || Player.mouseInterface || character.HasBlockingSkillAction(this)) return;

        for (int slot = 0; slot < SkillKeybindSystem.SlotKeys.Count; slot++)
        {
            if (ReferenceEquals(Owner.GetEquippedSkill(slot), this)
                && SkillKeybindSystem.SlotKeys[slot].JustPressed)
            {
                QueueDive(Main.MouseWorld);
                return;
            }
        }
    }

    /// <summary>只记录一次第二段指令；提前按下也会等第一段完整旋转结束。</summary>
    private void QueueDive(Vector2 target)
    {
        if (!IsActive || diveRequested || isLanding) return;
        diveTarget = target;
        diveRequested = true;
    }

    private void BeginDive()
    {
        Vector2 offset = diveTarget - Player.Center;
        diveDirection = offset.SafeNormalize(new Vector2(facingDirection, 1f).SafeNormalize(Vector2.UnitY));
        if (Math.Abs(offset.X) > 1f) facingDirection = offset.X < 0f ? -1 : 1;
        Player.ChangeDir(facingDirection);
        animator.FlipX = facingDirection < 0;
        targetHeadAngle = DiveHeadAngle(diveDirection);
    }

    /// <summary>检查实际地面支撑；空中悬停、跳跃最高点的零速度不算落地。</summary>
    private bool IsGrounded()
    {
        if (Player.velocity.Y * Player.gravDir < 0f) return false;
        if (Player.sloping) return true;
        if (Player.velocity.Y != 0f) return false;
        Vector2 probe = Collision.TileCollision(Player.position, new Vector2(0f, 2f * Player.gravDir),
            Player.width, Player.height, fallThrough: false, fall2: false, gravDir: (int)Player.gravDir);
        return Math.Abs(probe.Y) < 2f;
    }

    private bool HasLanded() => diveVelocity.Y * Player.gravDir >= 0f && IsGrounded();

    private void StartLanding()
    {
        if (isLanding) return;
        isLanding = true;
        landingTicks = 0;
        Player.velocity = Vector2.Zero;
        ApplyLandingPose(0f);
        KillHitbox(ref diveProjectile);
        if (Player.whoAmI == Main.myPlayer)
        {
            int index = Projectile.NewProjectile(
                Player.GetSource_FromThis("CharacterSkill:" + Id),
                Player.Bottom,
                Vector2.Zero,
                ModContent.ProjectileType<MokouKickExplosionProjectile>(),
                damageSnapshot.Resolve(damageSnapshot.Base.Pillar),
                7f,
                Player.whoAmI, 0f, empoweredCast ? 1f : 0f);
            landingExplosion = (uint)index < Main.maxProjectiles ? Main.projectile[index] : null;
            landingExplosionIdentity = landingExplosion?.identity ?? -1;
        }
    }

    private int SpawnHitbox(float phase, int damage, int lifetime)
    {
        if (Player.whoAmI != Main.myPlayer) return -1;

        return Projectile.NewProjectile(
            Player.GetSource_FromThis("CharacterSkill:" + Id),
            Player.Center,
            phase == 1f ? diveDirection * DiveSpeed : Vector2.Zero,
            ModContent.ProjectileType<MokouKafuuKaiseyKickProjectile>(),
            damageSnapshot.Resolve(damage),
            5f,
            Player.whoAmI,
            phase,
            facingDirection,
            lifetime);
    }

    // 局部顺时针弧度；只在这一帧的世界矩阵上覆盖，不把技能姿势写回待机动画。
    private readonly record struct LegPose(float Thigh, float Shin, float Foot);
    private readonly record struct KickPose(float Drop, float Spin, float Chest, float Head,
        float FrontArm, float BackArm, LegPose Front, LegPose Back);
    private KickPose pose;

    private void ApplyKickPose()
    {
        var bones = animator.Skeleton.Bones;
        for (int i = 0; i < bones.Count; i++)
        {
            var bone = bones.Items[i];
            var rest = bone.Data;
            float angle, y = bone.Y;
            switch (rest.Name)
            {
                case "body_2": y = rest.Y - pose.Drop; angle = pose.Spin; break;
                case "body_1": angle = pose.Chest; break;
                case "head": angle = pose.Head; break;
                case "front_arm": angle = pose.FrontArm; break;
                case "back_arm": angle = pose.BackArm; break;
                case "front_leg_1": angle = pose.Front.Thigh; break;
                case "front_leg_2": angle = pose.Front.Shin; break;
                case "front_foot": angle = pose.Front.Foot; break;
                case "back_leg_1": angle = pose.Back.Thigh; break;
                case "back_leg_2": angle = pose.Back.Shin; break;
                case "back_foot": angle = pose.Back.Foot; break;
                default: bone.UpdateWorldTransform(); continue;
            }
            bone.UpdateWorldTransform(bone.X, y, rest.Rotation - MathHelper.ToDegrees(angle),
                bone.ScaleX, bone.ScaleY, bone.ShearX, bone.ShearY);
        }
    }

    // 髋骨局部 +X 朝上。下蹲后反解两节腿骨到站立踝点，膝盖向前，鞋底角度不变。
    private LegPose PlantFoot(string footName, float drop)
    {
        if (drop <= 0f) return default;
        var foot = animator.Skeleton.FindBone(footName);
        var shin = foot.Parent;
        float a = MathHelper.ToRadians(shin.Parent.Data.Rotation);
        float b = MathHelper.ToRadians(shin.Data.Rotation);
        float l1 = shin.Data.X, l2 = foot.Data.X;
        Vector2 target = a.ToRotationVector2() * l1 + (a + b).ToRotationVector2() * l2 + new Vector2(drop, 0f);
        float cosine = (target.LengthSquared() - l1 * l1 - l2 * l2) / (2f * l1 * l2);
        float knee = -MathF.Acos(Math.Clamp(cosine, -1f, 1f));
        float thigh = target.ToRotation() - MathF.Atan2(l2 * MathF.Sin(knee), l1 + l2 * cosine);
        float upper = MathHelper.WrapAngle(a - thigh), lower = b - knee;
        return new(upper, lower, -upper - lower);
    }

    private void ApplyChargePose(float progress)
    {
        float t = Ease(progress / 0.78f);
        float drop = 21f * t * (1f - Ease((progress - 0.78f) / 0.22f));
        pose = new(drop, 0f, 0.21f * t, -0.32f * t, -0.48f * t, 0.28f * t,
            PlantFoot("front_foot", drop), PlantFoot("back_foot", drop));
        animator.RefreshWorldPose();
    }

    // 由腰部分担抬腿角度，避免裤腰和前腿共用的网格在髋部翻折。
    private static readonly KickPose Extended = new(0f, -0.40f, 0.30f, 0f, 0.60f, -0.55f,
        new(-1.05f, 0.04f, 0.18f), new(0.44f, 0.48f, -0.20f));

    private void ApplyRisePose(float progress)
    {
        // 先收膝再伸腿，最后一帧正好接上旋踢。
        float lift = Ease(progress / 0.50f), extend = Ease((progress - 0.43f) / 0.57f);
        pose = new(0f, Extended.Spin * lift, MathHelper.Lerp(0.21f, Extended.Chest, progress),
            MathHelper.Lerp(-0.32f, Extended.Head, progress),
            MathHelper.Lerp(-0.48f, Extended.FrontArm, progress),
            MathHelper.Lerp(0.28f, Extended.BackArm, progress),
            new(MathHelper.Lerp(-0.86f * lift, Extended.Front.Thigh, extend),
                MathHelper.Lerp(0.72f * lift, Extended.Front.Shin, extend), Extended.Front.Foot * lift),
            new(Extended.Back.Thigh * lift, Extended.Back.Shin * lift, Extended.Back.Foot * lift));
        animator.RefreshWorldPose();
    }

    private void ApplySpinPose(float progress)
    {
        pose = Extended with { Spin = Extended.Spin + progress * MathHelper.TwoPi };
        animator.RefreshWorldPose();
    }

    private void ApplyDivePose(float progress)
    {
        float t = Ease(progress * 6f);
        pose = new(0f, 0f, MathHelper.Lerp(Extended.Chest, 0.32f, t), targetHeadAngle * t,
            MathHelper.Lerp(Extended.FrontArm, -0.28f, t), MathHelper.Lerp(Extended.BackArm, 0.72f, t),
            Extended.Front,
            new(MathHelper.Lerp(Extended.Back.Thigh, 0.36f, t), 0.48f, -0.20f));
        animator.RefreshWorldPose();
        // 从未旋转姿势对准飞踢方向，避免以上一帧的旋转为基准累加。
        animator.TryGetBoneTransform("body_2", out Matrix hip);
        animator.TryGetBoneTransform("front_foot", out Matrix foot);
        Vector2 leg = new(foot.M41 - hip.M41, foot.M42 - hip.M42);
        float target = MathHelper.WrapAngle(diveDirection.ToRotation() - leg.ToRotation()) * facingDirection;
        float pitch = Extended.Spin + MathHelper.WrapAngle(target - Extended.Spin) * t;
        pose = pose with { Spin = pitch, Head = Math.Clamp(targetHeadAngle - pitch, -0.9f, 0.9f) * t };
        animator.RefreshWorldPose();
    }

    private void ApplyLandingPose(float progress)
    {
        float t = 1f - Ease(progress);
        float drop = (16f + 10f * Ease(progress * 5f)) * t;
        pose = new(drop, 0f, 0.32f * t, -0.22f * t, -0.28f * t, 0.72f * t,
            PlantFoot("front_foot", drop), PlantFoot("back_foot", drop));
        animator.RefreshWorldPose();
    }

    private static float Ease(float value)
    {
        value = MathHelper.Clamp(value, 0f, 1f);
        return value * value * (3f - 2f * value);
    }

    private void KillHitbox(ref int index)
    {
        if ((uint)index < (uint)Main.maxProjectiles)
        {
            Projectile projectile = Main.projectile[index];
            if (projectile.active && projectile.owner == Player.whoAmI
                && projectile.type == ModContent.ProjectileType<MokouKafuuKaiseyKickProjectile>())
                projectile.Kill();
        }
        index = -1;
    }

    /// <summary>落地收势结束就释放骨骼和免摔状态；火柱最终结束不再碰新技能的动作。</summary>
    private void ReleaseAction()
    {
        if (actionReleased) return;
        actionReleased = true;
        Player.noFallDmg = previousNoFallDamage;

        if (animator != null && !animator.IsDisposed)
        {
            animator.WorldPoseApplied -= ApplyKickPose;
            animator.RefreshWorldPose();
        }
    }

    protected override void OnEnd(bool interrupted)
    {
        if (interrupted && ExplosionActive) landingExplosion.Kill();
        landingExplosion = null;
        empoweredCast = false;
        KillHitbox(ref spinProjectile);
        KillHitbox(ref diveProjectile);
        diveRequested = reachedDiveTarget = startedAirborne = false;
        ReleaseAction();
        animator = null;
        ((Mokou)Owner).CompleteSkillLifeUse(this);
    }

    private static float DiveHeadAngle(Vector2 direction)
        => MathHelper.Clamp(MathF.Atan2(direction.Y, Math.Max(0.01f, Math.Abs(direction.X))), -0.9f, 0.9f);

    private enum KickPhase : byte { Ground, Spin, Hover, Dive, AirDive, Landing }
    internal byte VisualPhase => (byte)(isLanding ? KickPhase.Landing
        : diveTicks > 0 ? (startedAirborne ? KickPhase.AirDive : KickPhase.Dive)
        : ElapsedTicks > ChargeTicks + RiseTicks + SpinTicks ? KickPhase.Hover
        : ElapsedTicks > ChargeTicks + RiseTicks ? KickPhase.Spin : KickPhase.Ground);
    internal int VisualTick => isLanding ? landingTicks : diveTicks > 0 ? diveTicks : ElapsedTicks;
    internal int VisualFacing => facingDirection;
    internal float VisualAngle => diveDirection.ToRotation();

    internal void ApplyRemotePose(int tick, int direction, float angle, byte phase)
    {
        if (!ReferenceEquals(animator, Owner.Animator))
        {
            ClearRemotePose();
            animator = Owner.Animator;
            animator.WorldPoseApplied += ApplyKickPose;
        }
        facingDirection = direction;
        switch ((KickPhase)phase)
        {
            case KickPhase.Ground:
                if (tick <= ChargeTicks) ApplyChargePose(tick / (float)ChargeTicks);
                else ApplyRisePose(Ease((tick - ChargeTicks - 1) / (float)(RiseTicks - 1)));
                break;
            case KickPhase.Spin:
                ApplySpinPose(Math.Clamp((tick - ChargeTicks - RiseTicks - 1) / (float)(SpinTicks - 1), 0f, 1f));
                break;
            case KickPhase.Hover:
                ApplySpinPose(1f);
                break;
            case KickPhase.Dive:
            case KickPhase.AirDive:
                diveDirection = angle.ToRotationVector2();
                targetHeadAngle = DiveHeadAngle(diveDirection);
                ApplyDivePose((KickPhase)phase == KickPhase.AirDive ? 1f : Math.Min(tick / 36f, 1f));
                break;
            case KickPhase.Landing:
                ApplyLandingPose(tick / (float)LandingTicks);
                break;
        }
    }

    internal void ClearRemotePose()
    {
        if (animator is { IsDisposed: false }) animator.WorldPoseApplied -= ApplyKickPose;
        animator = null;
    }
}
