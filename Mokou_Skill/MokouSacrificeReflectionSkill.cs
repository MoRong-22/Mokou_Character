using CharacterRely.Animation;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Mokou_Character.Content.Dusts;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>短暂接招；两点自爆可在接招成功时转为定向爆燃。</summary>
public sealed class MokouSacrificeReflectionSkill : CharacterRely.Content.SkillSystem.Skill, IMokouActionSkill
{
    public const string SkillId = "sacrifice_reflection";
    public const int GuardTicks = 15, CooldownTicks = 4 * 60, OverdriveStackCost = 2;
    private const int FollowThroughTicks = 8, OverdriveFollowThroughTicks = 18;
    private int counterTick = -1;
    private uint castSerial;
    private bool overdriveCast, awaitingArm, requestedOverdrive;
    private SpinePlayer posedAnimator;
    private uint serverSerial;
    private ulong serverExpiry, serverCooldown;
    private bool serverOverdrive;
    private MokouSkillDamageSnapshot serverDamage;

    public bool IsPerformingAction => IsActive;
    public bool IsOverdriveReady => IsActive ? overdriveCast || awaitingArm && requestedOverdrive
        : Owner is Mokou character && character.SelfExplosionStacks >= OverdriveStackCost;
    public override string Name => IsOverdriveReady ? MokouText.Get("Skills.Reflection.Overdrive") : base.Name;
    internal bool IsGuarding => IsActive && counterTick < 0 && ElapsedTicks < GuardTicks && !Player.CCed;
    internal float DamageTaken => overdriveCast ? 0.30f : 0.60f;

    public MokouSacrificeReflectionSkill() : base(new SkillInfo(SkillId, "{$Mods.Mokou_Character.Skills.Reflection.Name}", "{$Mods.Mokou_Character.Skills.Reflection.Description}",
        cooldownTicks: CooldownTicks, durationTicks: GuardTicks + OverdriveFollowThroughTicks + 1, cost: 0)) { }

    protected override bool CanUse()
        => !Main.dedServ && Player.whoAmI == Main.myPlayer && !Player.CCed
            && !Player.pulley && !Player.mount.Active && Player.grapCount == 0
            && Player.itemAnimation == 0 && Player.heldProj < 0
            && Owner is Mokou character && !character.IsNirvana && !character.IsResurrecting
            && !character.HasBlockingSkillAction(this);

    protected override bool OnUse()
    {
        counterTick = -1;
        requestedOverdrive = ((Mokou)Owner).SelfExplosionStacks >= OverdriveStackCost;
        awaitingArm = Main.netMode == NetmodeID.MultiplayerClient;
        overdriveCast = requestedOverdrive && !awaitingArm;
        if (++castSerial == 0) ++castSerial;
        if (awaitingArm) MokouReflectionPackets.Arm((Mokou)Owner, castSerial, requestedOverdrive);
        return true;
    }

    protected override void UpdateActive()
    {
        var character = (Mokou)Owner;
        if (Player.dead || Player.CCed || !character.IsSelected || character.IsNirvana || character.IsResurrecting)
        {
            End(interrupted: true);
            return;
        }
        int followThrough = overdriveCast ? OverdriveFollowThroughTicks : FollowThroughTicks;
        if (counterTick >= 0 ? ElapsedTicks >= counterTick + followThrough : ElapsedTicks >= GuardTicks)
        {
            End();
            return;
        }
        if (IsGuarding) GuardFlame(ElapsedTicks, IsOverdriveReady, Player.direction);
    }

    private void GuardFlame(int tick, bool overdrive, int facing)
    {
        if (tick % (overdrive ? 2 : 3) == 1)
        {
            var character = (Mokou)Owner;
            Vector2 guard = Player.Center + new Vector2(facing * 11f, -4f);
            Vector2 offset = Main.rand.NextVector2CircularEdge(overdrive ? 28f : 22f, 19f);
            MokouSkillFlameDust.Spawn(guard + offset, -offset * 0.27f,
                character.fire_darkColor, character.fire_lightColor, overdrive ? 1f : 0.65f);
        }
    }

    internal void ReceiveArmResult(uint serial, bool accepted, bool overdrive)
    {
        // 迟到的确认不能修改已经结束或已经接招的架势。
        if (serial != castSerial || !awaitingArm || !IsGuarding) return;
        awaitingArm = false;
        if (!accepted) { End(interrupted: true); return; }
        overdriveCast = requestedOverdrive && overdrive;
    }

    internal void Counter(Vector2 contact, Vector2 direction)
    {
        if (!IsGuarding) return;
        counterTick = ElapsedTicks;
        awaitingArm = false;
        if (System.Math.Abs(direction.X) > 0.05f) Player.ChangeDir(direction.X < 0f ? -1 : 1);
        var character = (Mokou)Owner;
        if (Main.netMode == NetmodeID.MultiplayerClient)
            MokouReflectionPackets.Hit(character, castSerial, overdriveCast, contact, direction);
        else
            CreateCounter(character, overdriveCast, contact, direction, MokouSkillBalance.Capture(Player, empowered: false));
    }

    private static void CreateCounter(Mokou character, bool overdrive, Vector2 contact, Vector2 direction,
        MokouSkillDamageSnapshot damage)
    {
        if (overdrive && character.SelfExplosionStacks < OverdriveStackCost) overdrive = false;
        Player player = character.Player;
        int index = Projectile.NewProjectile(player.GetSource_FromThis("CharacterSkill:" + SkillId),
            contact, direction, ModContent.ProjectileType<MokouReflectionFlameProjectile>(),
            damage.Resolve(damage.Base.Claw, overdrive ? 3 : 1), overdrive ? 7f : 4f,
            player.whoAmI, overdrive ? 1f : 0f);
        if ((uint)index >= Main.maxProjectiles || !Main.projectile[index].active
            || Main.projectile[index].ModProjectile is not MokouReflectionFlameProjectile) return;
        // 生成与扣点在同一线程；生成失败不消耗。强化接招不会同时奖励一层。
        if (overdrive)
        {
            if (!character.TrySpendSelfExplosionStacks(OverdriveStackCost))
            {
                Main.projectile[index].Kill();
                return;
            }
        }
        else character.AddSelfExplosionStacks(1);
        Main.projectile[index].netUpdate = true;
    }

    internal bool ArmServerCounter(uint serial, bool wantsOverdrive, out bool overdrive)
    {
        overdrive = false;
        ulong now = Main.GameUpdateCount;
        if (now < serverCooldown || unchecked((int)(serial - serverSerial)) <= 0) return false;
        serverSerial = serial;
        // 架势仍为15帧；余量只供消息往返，不延长客户端接招窗口。
        serverExpiry = now + GuardTicks + 24;
        serverCooldown = now + CooldownTicks;
        serverDamage = MokouSkillBalance.Capture(Player, empowered: false);
        serverOverdrive = overdrive = wantsOverdrive && ((Mokou)Owner).SelfExplosionStacks >= OverdriveStackCost;
        return true;
    }

    internal void ResolveServerCounter(Mokou character, uint serial, bool overdrive, Vector2 contact, Vector2 direction)
    {
        if (serverExpiry == 0 || Main.GameUpdateCount > serverExpiry || serial != serverSerial) return;
        serverExpiry = 0;
        // 伤害由服务器快照生成；客户端只能报告已经发生的本地受击及方向。
        CreateCounter(character, serverOverdrive && overdrive, contact, direction, serverDamage);
    }

    internal void UpdatePose()
    {
        if (IsActive) ApplyPose(ElapsedTicks, counterTick, overdriveCast);
    }

    internal int CounterFrame => counterTick;
    internal void ApplyRemotePose(int tick, int counterFrame, bool overdrive, int facing)
    {
        if (counterFrame < 0 && tick < GuardTicks) GuardFlame(tick, overdrive, facing);
        ApplyPose(tick, counterFrame, overdrive);
    }

    private void ApplyPose(int tick, int counterFrame, bool overdrive)
    {
        SpinePlayer animator = Owner.Animator;
        if (animator is not { IsDisposed: false }) return;
        posedAnimator = animator;
        float raise = MokouSkillMotion.Smooth((tick + 1) / 4f);
        float strikeAge = counterFrame < 0 ? 0f : tick - counterFrame + 1f;
        float press = MokouSkillMotion.Smooth(strikeAge / 2f);
        float settle = counterFrame < 0 ? 1f : 1f - MokouSkillMotion.Smooth((strikeAge - 3f) / 5f);
        float body = MathHelper.Lerp(-0.17f, 0.18f, press);
        float arm = MathHelper.Lerp(-0.95f, -1.42f, press);
        float hand = MathHelper.Lerp(-0.80f, 0.12f, press);
        if (overdrive && counterFrame >= 0)
        {
            // 先后仰承压三帧，再沉肩顶出；前臂与火浪同时展开。
            press = MokouSkillMotion.Smooth((strikeAge - 3f) / 4f);
            settle = 1f - MokouSkillMotion.Smooth((strikeAge - 10f) / 8f);
            body = MathHelper.Lerp(-0.32f, 0.34f, press);
            arm = MathHelper.Lerp(-0.80f, -1.58f, press);
            hand = MathHelper.Lerp(-1.02f, 0.24f, press);
        }
        float weight = raise * settle;
        animator.SetBoneRotationOffset("body_1", body * weight);
        animator.SetBoneRotationOffset("front_arm", arm * weight);
        animator.SetBoneRotationOffset("front_hand", hand * weight);
        animator.SetBoneRotationOffset("back_arm", (overdrive ? 0.55f : 0.38f) * weight);
    }

    internal void ClearPose()
    {
        if (posedAnimator is { IsDisposed: false } animator)
        {
            animator.SetBoneRotationOffset("body_1", 0f);
            animator.SetBoneRotationOffset("front_arm", 0f);
            animator.SetBoneRotationOffset("front_hand", 0f);
            animator.SetBoneRotationOffset("back_arm", 0f);
        }
        posedAnimator = null;
    }

    protected override void OnEnd(bool interrupted)
    {
        ClearPose();
        counterTick = -1;
        overdriveCast = awaitingArm = requestedOverdrive = false;
    }
}
