using System;
using System.IO;
using CharacterRely.Animation;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>原地吟唱后获得不死鸟形态；主动释放不具备被动重生的无敌和满血恢复。</summary>
public sealed class MokouPhoenixPossessionSkill : CharacterRely.Content.SkillSystem.Skill, IMokouActionSkill
{
    public const string SkillId = "phoenix_possession";
    /// <summary>成功释放时立即扣除的生命，必须至少保留 1 点生命。</summary>
    public const int LifeCost = 200;
    public const int ChantTicks = 3 * 60;
    public const int CooldownTicks = 45 * 60;
    public const int OverdriveStackCost = 4;
    internal const int OverdriveTicks = 120;
    internal const byte OverdriveRequestPacket = 8, OverdriveResultPacket = 9;
    private bool finishedChant, overdriveApproved, overdrivePending;
    private int overdriveRequest, vortexIdentity;
    private ulong nextServerApproval;
    internal bool IsChanting => IsActive && !finishedChant;
    public bool IsPerformingAction => IsChanting;
    // 起手扣层后按本次施法状态显示图标，联机等待确认时也保持旋风。
    internal bool ShowOverdriveIcon => IsActive
        ? overdriveApproved || overdrivePending
        : Owner is Mokou character && character.SelfExplosionStacks >= OverdriveStackCost;
    private bool OwnsVortex => vortex is { active: true } && vortex.identity == vortexIdentity
        && vortex.owner == Player.whoAmI && vortex.ModProjectile is MokouPhoenixVortexProjectile;
    private SpinePlayer animator;
    private Vector2 chantPosition;
    private int chantDirection;
    private Projectile vortex;

    public MokouPhoenixPossessionSkill() : base(new SkillInfo(
        SkillId, "{$Mods.Mokou_Character.Skills.Possession.Name}", "{$Mods.Mokou_Character.Skills.Possession.Description}",
        cooldownTicks: CooldownTicks, durationTicks: ChantTicks + OverdriveTicks + 1, maxCount: 1, cost: 0)) { }

    protected override bool CanUse()
        => !Main.dedServ && Player.whoAmI == Main.myPlayer && !Player.CCed
            && !Player.pulley && !Player.mount.Active && Player.grapCount == 0
            && Player.itemAnimation == 0 && Player.heldProj < 0
            && Owner is Mokou character && character.CanSpendSkillLife(LifeCost) && !character.IsNirvana && !character.IsPhoenixForm
            && !character.HasBlockingSkillAction(this);

    protected override bool OnUse()
        => ((Mokou)Owner).TryUseSkillWithLifeCost(this, LifeCost, BeginCast);

    private bool BeginCast(bool empowered)
    {
        var character = (Mokou)Owner;
        finishedChant = overdriveApproved = overdrivePending = false;
        animator = character.Animator;
        chantPosition = Player.position;
        chantDirection = Player.direction;
        Player.velocity = Vector2.Zero;
        _ = character.VanillaActions;
        ApplyPose(0f);
        // 起手前判定，伤害随弹幕生成时同步；该龙卷后续每次命中都使用同一数值。
        var damageSnapshot = MokouSkillBalance.Capture(Player, empowered);
        int damage = damageSnapshot.Resolve(damageSnapshot.Base.Vortex);
        int index = Projectile.NewProjectile(Player.GetSource_FromThis("CharacterSkill:" + Id),
            Player.Bottom - new Vector2(0f, 140f), Vector2.Zero,
            ModContent.ProjectileType<MokouPhoenixVortexProjectile>(), damage,
            0f, Player.whoAmI);
        vortex = (uint)index < (uint)Main.maxProjectiles ? Main.projectile[index] : null;
        // 生成失败时不消耗生命或强化；本方法内不会推进游戏帧。
        vortexIdentity = vortex?.identity ?? -1;
        if (!OwnsVortex)
        {
            OnEnd(interrupted: true);
            return false;
        }
        ((MokouPhoenixVortexProjectile)vortex.ModProjectile).SetColors(character.fire_darkColor, character.fire_lightColor);
        if (character.SelfExplosionStacks >= OverdriveStackCost)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                // 先让服务器收到普通龙卷，扣层请求才能校验所属弹幕。
                NetMessage.SendData(MessageID.SyncProjectile, number: vortex.whoAmI);
                ModPacket request = character.Mod.GetPacket();
                request.Write(OverdriveRequestPacket);
                request.Write(++overdriveRequest);
                request.Write(vortexIdentity);
                overdrivePending = true;
                request.Send();
            }
            else overdriveApproved = character.TrySpendSelfExplosionStacks(OverdriveStackCost);
        }
        return true;
    }

    protected override void UpdateActive()
    {
        if (finishedChant)
        {
            if (Player.dead || ((Mokou)Owner).IsNirvana) End(interrupted: true);
            else if (!OwnsVortex || ElapsedTicks >= ChantTicks + OverdriveTicks) End();
            return;
        }
        if (Player.dead || Player.CCed || Player.pulley || Player.mount.Active || Player.grapCount > 0
            || ((Mokou)Owner).IsNirvana || animator == null || animator.IsDisposed)
        {
            End(interrupted: true);
            return;
        }
        HoldPosition();
        ApplyPose(MathHelper.Clamp(ElapsedTicks / (float)ChantTicks, 0f, 1f));
        if (ElapsedTicks >= ChantTicks)
        {
            finishedChant = true;
            ((Mokou)Owner).EnterPhoenixForm();
            ClearPose();
            if (overdriveApproved && OwnsVortex)
                ((MokouPhoenixVortexProjectile)vortex.ModProjectile).BeginOverdrive();
            else End();
        }
    }

    internal void HoldPosition()
    {
        Player.position = chantPosition;
        Player.velocity = Vector2.Zero;
        Player.ChangeDir(chantDirection);
    }

    private void ApplyPose(float progress)
    {
        float open = MathHelper.SmoothStep(0f, 1f, Math.Min(1f, progress * 4f));
        float pulse = MathF.Sin(progress * MathHelper.TwoPi * 3f) * 0.035f * open;
        animator.SetBoneRotationOffset("body_1", -0.08f * open);
        animator.SetBoneRotationOffset("head", -0.3f * open);
        animator.SetBoneRotationOffset("front_arm", (-0.7f + pulse) * open);
        animator.SetBoneRotationOffset("back_arm", (0.65f - pulse) * open);
        animator.SetBoneRotationOffset("front_hand", -0.35f * open);
        animator.SetBoneRotationOffset("back_hand", 0.35f * open);
    }

    protected override void OnEnd(bool interrupted)
    {
        if (OwnsVortex) vortex.Kill();
        vortex = null;
        ClearPose();
        ((Mokou)Owner).CompleteSkillLifeUse(this);
    }

    internal void ClearRemotePose() => ClearPose();

    private void ClearPose()
    {
        if (animator != null && !animator.IsDisposed)
        {
            animator.SetBoneRotationOffset("body_1", 0f);
            animator.SetBoneRotationOffset("head", 0f);
            animator.SetBoneRotationOffset("front_arm", 0f);
            animator.SetBoneRotationOffset("back_arm", 0f);
            animator.SetBoneRotationOffset("front_hand", 0f);
            animator.SetBoneRotationOffset("back_hand", 0f);
        }
        animator = null;
    }

    internal static void HandleOverdrivePacket(Mod mod, byte message, BinaryReader reader, int sender)
    {
        int serial = reader.ReadInt32();
        if (message == OverdriveResultPacket)
        {
            bool approved = reader.ReadBoolean();
            if (Main.netMode == NetmodeID.MultiplayerClient
                && Main.LocalPlayer.GetModPlayer<Mokou>().GetSkill(SkillId) is MokouPhoenixPossessionSkill skill
                && skill.IsChanting && skill.overdriveRequest == serial)
            {
                skill.overdrivePending = false;
                skill.overdriveApproved = approved;
            }
            return;
        }
        if (Main.netMode != NetmodeID.Server || (uint)sender >= Main.maxPlayers) return;
        int identity = reader.ReadInt32();
        Player player = Main.player[sender];
        Mokou character = player.GetModPlayer<Mokou>();
        bool accepted = character.IsSelected && player.active && !player.dead && !player.CCed
            && !character.IsPhoenixForm && !character.IsNirvana && !character.IsResurrecting && !character.IsIgniteDetonating
            && character.GetSkill(SkillId) is MokouPhoenixPossessionSkill serverSkill && character.IsSkillEquipped(serverSkill)
            && Main.GameUpdateCount >= serverSkill.nextServerApproval
            && TryApprove(character, serverSkill, identity);
        ModPacket reply = mod.GetPacket();
        reply.Write(OverdriveResultPacket);
        reply.Write(serial);
        reply.Write(accepted);
        reply.Send(sender);
    }

    private static bool TryApprove(Mokou character, MokouPhoenixPossessionSkill skill, int identity)
    {
        foreach (Projectile p in Main.ActiveProjectiles)
        {
            if (p.owner != character.Player.whoAmI || p.identity != identity
                || p.ModProjectile is not MokouPhoenixVortexProjectile vortex || vortex.IsOverdrive
                || p.ai[0] > 120f) continue;
            if (!character.TrySpendSelfExplosionStacks(OverdriveStackCost)) return false;
            skill.nextServerApproval = Main.GameUpdateCount + CooldownTicks;
            return true;
        }
        return false;
    }

    internal void ApplyRemotePose(int tick)
    {
        animator = Owner.Animator;
        ApplyPose(MathHelper.Clamp(tick / (float)ChantTicks, 0f, 1f));
    }
}
