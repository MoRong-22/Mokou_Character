using System;
using CharacterRely.Animation;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Mokou_Character.Animation;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>按键立即沿鼠标方向冲刺，穿过敌人；保留身体伤害判定和冲刺拖尾。</summary>
public sealed class MokouSacrificeStrikeSkill : CharacterRely.Content.SkillSystem.Skill, IMokouActionSkill
{
    public const string SkillId = "immortal_sacrifice_strike";
    public const int NormalDashCount = 3, EmpoweredDashCount = 5;
    /// <summary>每次起手扣 50 生命；3 秒连放窗口，整套冷却 30 秒。</summary>
    public const int LifeCost = 50, RecastWindowTicks = SacrificeCastTiming.WindowTicks, CooldownTicks = 30 * 60;
    public const float DashSpeed = 36f, MaxDashDistance = 1200f;
    // 每段 40 帧：快速起步、稳定突进、末段制动，完整位移仍为 1200 像素。
    public const int MaxDashTicks = SacrificeDashMotion.TravelTicks;
    private MokouSkillDamageSnapshot damageSnapshot;
    // 旧蓄力特效类仍引用该常量；本技能不再创建或进入蓄力特效。
    public const int WindupTicks = SacrificeCastTiming.ChargeTicks;
    public const int RecoveryTicks = SacrificeDashMotion.ReleaseTicks;
    private enum DashPhase { Ready, Travel, Recovery, Finishing }
    private SpinePlayer animator;
    private Projectile hitbox;
    private readonly SacrificeCastTiming recastClock = new();
    private readonly SacrificeDashInputBuffer dashInput = new();
    private MokouSacrificePose poseLayer;
    private int hitboxIdentity, castSerial;
    private Vector2 dashDirection, stepStart;
    private float remainingDistance;
    private int phaseTicks, facing;
    private DashPhase phase;
    private bool stepPrepared, hitWall;

    public int RemainingDashes { get; private set; }
    public bool EmpoweredCast { get; private set; }
    /// <summary>只在位移阶段锁住操作；收招已恢复移动，动作层平滑交回跑动/飞行。</summary>
    public bool IsDashing => IsActive && phase == DashPhase.Travel;
    public bool IsPerformingAction => IsDashing;
    internal bool IsTravelling => IsActive && phase == DashPhase.Travel;
    // 兼容旧蓄力特效的状态检查，现已取消蓄力。
    internal bool IsCharging => false;
    internal int CastSerial => castSerial;
    protected override bool CooldownStartsOnUse => false;

    public MokouSacrificeStrikeSkill() : base(new SkillInfo(SkillId, "{$Mods.Mokou_Character.Skills.Strike.Name}", "{$Mods.Mokou_Character.Skills.Strike.Description}",
        cooldownTicks: CooldownTicks, durationTicks: RecastWindowTicks + MaxDashTicks + RecoveryTicks + 16,
        maxCount: 1, cost: 0)) { }

    protected override bool CanUse() => !Main.dedServ && Player.whoAmI == Main.myPlayer && !Player.CCed
        && !Player.pulley && !Player.mount.Active && Player.grapCount == 0
        && Player.itemAnimation == 0 && Player.heldProj < 0
        && Owner is Mokou c && c.CanSpendSkillLife(LifeCost) && !c.IsNirvana
        && !c.HasBlockingSkillAction(this);

    protected override bool OnUse()
        => ((Mokou)Owner).TryUseSkillWithLifeCost(this, LifeCost, BeginCast);

    private bool BeginCast(bool empowered)
    {
        var character = (Mokou)Owner;
        animator = character.Animator;
        if (animator == null || animator.IsDisposed) return false;
        _ = character.VanillaActions;
        EmpoweredCast = empowered;
        damageSnapshot = MokouSkillBalance.Capture(Player, empowered);
        RemainingDashes = empowered ? EmpoweredDashCount : NormalDashCount;
        recastClock.Reset();
        dashInput.Clear();
        castSerial = castSerial % 16000000 + 1;
        BeginDash(Main.MouseWorld);
        return true;
    }

    /// <summary>目标为世界坐标。动作中短按会暂存 10 帧，实际进入下一段时才扣血、扣次数。</summary>
    public bool TryDash(Vector2 worldTarget)
    {
        if (!IsActive || phase == DashPhase.Finishing || RemainingDashes <= 0
            || recastClock.Expired || !CanUse()) return false;
        if (phase != DashPhase.Ready)
        {
            dashInput.Push(worldTarget, ElapsedTicks);
            return true;
        }
        return StartNextDash(worldTarget);
    }

    private bool StartNextDash(Vector2 worldTarget)
    {
        if (!CanUse() || RemainingDashes <= 0 || recastClock.Expired) return false;
        if (!((Mokou)Owner).TryContinueSkillWithLifeCost(this, LifeCost, () =>
            {
                BeginDash(worldTarget);
                return true;
            })) return false;
        if (RemainingDashes == 0) StartCooldown();
        return true;
    }

    private bool TryBufferedDash()
    {
        if (phase != DashPhase.Ready
            && (phase != DashPhase.Recovery || phaseTicks < SacrificeDashMotion.ChainReleaseTick)) return false;
        return dashInput.TryTake(ElapsedTicks, out Vector2 target) && StartNextDash(target);
    }

    private void BeginDash(Vector2 target)
    {
        // 从当前真正显示的动作开始；连段转向也不会先闪回站姿。
        if (poseLayer == null)
        {
            poseLayer = new MokouSacrificePose(animator.Skeleton);
            animator.WorldPoseApplied += ApplyPoseLayer;
        }
        else poseLayer.Capture();
        dashInput.Clear();
        Vector2 offset = target - Player.Center;
        dashDirection = offset.SafeNormalize(new Vector2(Player.direction, 0));
        // 鼠标只决定方向，避免瞄准敌人时在敌人中心提前停下。
        remainingDistance = MaxDashDistance;
        facing = Math.Abs(dashDirection.X) > 0.01f ? Math.Sign(dashDirection.X) : Player.direction;
        RemainingDashes--;
        stepPrepared = hitWall = false;
        Launch();
        Player.ChangeDir(facing);
        SyncDashMovement();
        poseLayer.Travel(0, dashDirection);
        animator.FlipX = facing < 0;
    }

    private void Launch()
    {
        phase = DashPhase.Travel;
        phaseTicks = 0;
        int index = Projectile.NewProjectile(Player.GetSource_FromThis("CharacterSkill:" + Id),
            Player.Center, dashDirection, ModContent.ProjectileType<MokouSacrificeDashProjectile>(),
            damageSnapshot.Resolve(damageSnapshot.Base.SacrificeDash), 5, Player.whoAmI, ai2: castSerial);
        hitbox = (uint)index < Main.maxProjectiles ? Main.projectile[index] : null;
        hitboxIdentity = hitbox?.identity ?? -1;
    }

    /// <summary>原版移动前设置速度，保留物块碰撞；不直接改位置穿墙。</summary>
    internal void ApplyDashMovement()
    {
        if (!IsDashing || Main.dedServ || Player.whoAmI != Main.myPlayer) return;
        if (Player.CCed || Player.pulley || Player.mount.Active || Player.grapCount > 0)
        { End(interrupted: true); return; }
        Player.noFallDmg = true;
        Player.fallStart = (int)(Player.position.Y / 16);
        // 仅冲刺期间免疫击退，接触敌人不会被反向推停；仍正常承受伤害。
        Player.noKnockback = true;
        stepStart = Player.Center;
        float speed = SacrificeDashMotion.SpeedAt(phaseTicks, MaxDashDistance);
        Vector2 requested = dashDirection * Math.Min(speed, remainingDistance);
        Vector2 allowed = Collision.TileCollision(Player.position, requested, Player.width, Player.height,
            fallThrough: true, fall2: true, gravDir: (int)Player.gravDir);
        hitWall = Vector2.DistanceSquared(allowed, requested) > 0.01f;
        Player.velocity = allowed;
        stepPrepared = true;
    }

    // 控制键不变时原版未必发送位移。同步碰撞后的真实位置与速度，让服务端和旁观者共用原版移动逻辑。
    private void SyncDashMovement()
    {
        if (Main.netMode == NetmodeID.MultiplayerClient && Player.whoAmI == Main.myPlayer
            && Player.active && !Player.dead)
            NetMessage.SendData(MessageID.PlayerControls, number: Player.whoAmI);
    }

    protected override void UpdateActive()
    {
        if (Player.dead || !Owner.IsSelected || ((Mokou)Owner).IsNirvana || Player.CCed
            || Player.pulley || Player.mount.Active || Player.grapCount > 0 || animator == null || animator.IsDisposed)
        { End(interrupted: true); return; }
        if (phase == DashPhase.Finishing)
        {
            if (!HasLiveEffects()) End();
            return;
        }
        recastClock.Update(charging: false);
        if (recastClock.Expired)
        {
            // 连放窗口耗尽，已起手的最后一段仍允许完整结束。
            StartCooldown();
            if (phase == DashPhase.Ready) { FinishSequence(); return; }
        }
        ReadNextDash();
        if (phase == DashPhase.Travel)
        {
            if (stepPrepared)
            {
                remainingDistance -= Vector2.Distance(stepStart, Player.Center);
                stepPrepared = false;
                if (++phaseTicks >= MaxDashTicks || hitWall || remainingDistance <= 0.5f) BeginRecovery();
                // 连续两帧位移小于焰尾的 96 像素断点。首帧、刹停和撞墙当帧立即校正。
                if (phase == DashPhase.Recovery || phaseTicks == 1 || phaseTicks % 2 == 0)
                    SyncDashMovement();
            }
            if (phase == DashPhase.Travel)
            {
                Player.ChangeDir(facing);
                poseLayer.Travel(phaseTicks, dashDirection);
                animator.FlipX = facing < 0;
            }
            return;
        }
        if (phase == DashPhase.Recovery)
        {
            // 已把控制权还给玩家；其他技能接管时立即退出本动作层，不覆盖新技能。
            if (((Mokou)Owner).HasBlockingSkillAction(this) || Player.itemAnimation > 0 || Player.heldProj >= 0)
            {
                phase = DashPhase.Ready;
                ResetPose();
                dashInput.Clear();
            }
            else
            {
                phaseTicks++;
                poseLayer.Release(phaseTicks / (float)RecoveryTicks);
                animator.RefreshWorldPose();
                if (TryBufferedDash()) return;
                if (phaseTicks < RecoveryTicks) return;
                phase = DashPhase.Ready;
                ResetPose();
            }
        }
        if (phase == DashPhase.Ready)
        {
            if (RemainingDashes == 0 || recastClock.Expired) FinishSequence();
            else TryBufferedDash();
        }
    }

    private void ReadNextDash()
    {
        if (ElapsedTicks <= 1 || Main.dedServ || Player.whoAmI != Main.myPlayer
            || Main.gameMenu || Main.gamePaused || Main.blockInput || Main.drawingPlayerChat
            || Main.editSign || Main.editChest || Main.playerInventory || Player.mouseInterface) return;
        for (int slot = 0; slot < SkillKeybindSystem.SlotKeys.Count; slot++)
            if (ReferenceEquals(Owner.GetEquippedSkill(slot), this) && SkillKeybindSystem.SlotKeys[slot].JustPressed)
            { TryDash(Main.MouseWorld); break; }
    }

    private void ApplyPoseLayer() => poseLayer?.Apply();

    private void ResetPose()
    {
        if (poseLayer == null) return;
        poseLayer = null;
        if (animator != null && !animator.IsDisposed)
        {
            animator.WorldPoseApplied -= ApplyPoseLayer;
            animator.RefreshWorldPose();
        }
    }

    private void FinishHitbox()
    {
        if (hitbox != null && hitbox.active && hitbox.identity == hitboxIdentity && hitbox.owner == Player.whoAmI
            && hitbox.ModProjectile is MokouSacrificeDashProjectile dash)
        {
            dash.Finish(Player.Center);
            // 此时还在玩家更新阶段，弹幕进入自己的更新时会清空 netUpdate。
            if (Main.netMode == NetmodeID.MultiplayerClient && Player.whoAmI == Main.myPlayer)
                NetMessage.SendData(MessageID.SyncProjectile, number: hitbox.whoAmI);
        }
        hitbox = null;
    }

    private bool IsCastEffect(Projectile p) => p.active && p.owner == Player.whoAmI && (int)p.ai[2] == castSerial
        && p.ModProjectile is MokouSacrificeDashProjectile;

    private bool HasLiveEffects()
    {
        foreach (Projectile p in Main.ActiveProjectiles) if (IsCastEffect(p)) return true;
        return false;
    }

    private void FinishSequence()
    {
        StartCooldown();
        phase = DashPhase.Finishing;
        if (!HasLiveEffects()) End();
    }

    private void BeginRecovery()
    {
        FinishHitbox();
        poseLayer.Capture();
        poseLayer.Release(0f);
        // 正常收招继承末帧低速；撞墙只收掉多余惯性，仍由原版负责碰撞。
        if (hitWall && Player.velocity.LengthSquared() > 36f)
            Player.velocity = Player.velocity.SafeNormalize(Vector2.Zero) * 6f;
        phase = DashPhase.Recovery;
        phaseTicks = 0;
        stepPrepared = false;
    }

    protected override void OnEnd(bool interrupted)
    {
        FinishHitbox();
        if (interrupted)
            foreach (Projectile p in Main.ActiveProjectiles) if (IsCastEffect(p)) p.Kill();
        if (interrupted && phase == DashPhase.Travel && Player.velocity.LengthSquared() > 36f)
            Player.velocity = Player.velocity.SafeNormalize(Vector2.Zero) * 6f;
        if (interrupted && phase == DashPhase.Travel) SyncDashMovement();
        dashInput.Clear();
        ResetPose();
        phase = DashPhase.Ready;
        stepPrepared = false;
        animator = null;
        RemainingDashes = 0;
        EmpoweredCast = false;
        ((Mokou)Owner).CompleteSkillLifeUse(this);
    }

    internal bool HasVisualPose => IsActive && phase is DashPhase.Travel or DashPhase.Recovery;
    internal bool Recovering => phase == DashPhase.Recovery;
    internal int VisualTick => phaseTicks;
    internal int VisualFacing => facing;
    internal float VisualAngle => dashDirection.ToRotation();
    private bool remoteRecovering;

    internal void ApplyRemotePose(int tick, float angle, bool recovering)
    {
        if (!ReferenceEquals(animator, Owner.Animator)) ClearRemotePose();
        animator = Owner.Animator;
        if (poseLayer == null)
        {
            poseLayer = new MokouSacrificePose(animator.Skeleton);
            animator.WorldPoseApplied += ApplyPoseLayer;
        }
        else if (remoteRecovering != recovering) poseLayer.Capture();
        remoteRecovering = recovering;
        if (recovering) poseLayer.Release(tick / (float)RecoveryTicks);
        else poseLayer.Travel(Math.Min(tick, MaxDashTicks), angle.ToRotationVector2());
        animator.RefreshWorldPose();
    }

    internal void ClearRemotePose()
    {
        ResetPose();
        remoteRecovering = false;
        animator = null;
    }
}
