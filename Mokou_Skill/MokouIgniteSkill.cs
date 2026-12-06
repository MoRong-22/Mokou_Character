using System;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>点燃：普通时投掷火符；积满八点后改为消耗八点释放冲天自爆。</summary>
public sealed partial class MokouIgniteSkill : CharacterRely.Content.SkillSystem.Skill, IMokouActionSkill
{
    public const string SkillId = "ignite_talisman";
    public const string DetonationName = "这种世道赶紧烧个精光吧！";
    public const int LifeCost = 50, DetonationStacks = 8;
    public const int CooldownTicks = 60, BurnTicks = 5 * 60, GroundTicks = 10 * 60;
    private const int ConfirmationTimeout = 10 * 60;
    private bool detonating, awaitingConfirmation;
    private int serial, confirmationRemaining, visualRemaining;
    internal ulong NextServerDetonationTick { get; set; }

    /// <summary>显示名称随层数切换；释放中的光柱保留本次名称，直到结束。</summary>
    public bool IsDetonationReady => detonating || Owner is Mokou c && c.SelfExplosionStacks >= DetonationStacks;
    public override string Name => IsDetonationReady ? DetonationName : base.Name;
    public bool IsPerformingAction => awaitingConfirmation || IsChanneling;

    public MokouIgniteSkill() : base(new SkillInfo(SkillId, "点燃",
        "每次释放立即消耗50生命，至少保留1生命，冷却1秒。沿鼠标方向掷出火符，贴到敌怪后使其燃烧5秒。" +
        "落地火符保留10秒，自己拾取获得1点自爆点数，持有点数时照亮周围。" +
        "自爆点数达到8点后，同一技能改为「这种世道赶紧烧个精光吧！」：消耗8点，原地沉身蓄力5秒，期间无法移动或使用物品；上下贯穿自身的光柱同步持续5秒，左右各覆盖五个玩家身位。" +
        "每个敌人只受到一次最大生命10%的自爆伤害，多节敌怪共享一次判定。人体自燃满值时，自爆沿用强化焰色并提高50%伤害（最大生命15%），结束后按强化技能规则结算。" +
        "普通投符不消耗已积满的人体自燃强化。自爆点数死亡或离开世界后清空。",
        iconPath: "Mokou_Character/Assets/Skills/IgniteTalisman",
        cooldownTicks: CooldownTicks, durationTicks: ConfirmationTimeout + MokouIgniteExplosionProjectile.Lifetime + 2,
        cost: 0)) { }

    protected override bool CanUse()
        => !Main.dedServ && Player.whoAmI == Main.myPlayer && !Player.CCed
        && !Player.pulley && !Player.mount.Active && Player.grapCount == 0
        && Player.itemAnimation == 0 && Player.heldProj < 0
        && Owner is Mokou c && c.CanSpendSkillLife(LifeCost)
        && !c.IsNirvana && !c.IsResurrecting && !c.HasBlockingSkillAction(this);

    protected override bool OnUse()
    {
        if (Owner is not Mokou character) return false;
        detonating = character.SelfExplosionStacks >= DetonationStacks;
        channelWasAttached = false;
        awaitingConfirmation = false;
        visualRemaining = 0;
        bool accepted = character.TryUseSkillWithLifeCost(this, LifeCost, empowered =>
        {
            if (!detonating) return ThrowTalisman();
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                awaitingConfirmation = true;
                confirmationRemaining = ConfirmationTimeout;
                IgniteDetonation.Request(character, ++serial, empowered, character.fire_darkColor, character.fire_lightColor);
                return true;
            }
            if (!IgniteDetonation.TryCreate(character, empowered, character.fire_darkColor, character.fire_lightColor))
                return false;
            visualRemaining = MokouIgniteExplosionProjectile.Lifetime;
            return true;
        }, allowEmpowerment: detonating);
        if (!accepted) detonating = awaitingConfirmation = false;
        return accepted;
    }

    private bool ThrowTalisman()
    {
        Vector2 origin = Player.MountedCenter;
        Vector2 velocity = IgniteTalismanMotion.Launch(origin, Main.MouseWorld, Player.direction);
        int index = Projectile.NewProjectile(Player.GetSource_FromThis("CharacterSkill:" + Id),
            origin, velocity, ModContent.ProjectileType<MokouIgniteTalismanProjectile>(), 0, 0f, Player.whoAmI);
        return (uint)index < Main.maxProjectiles && Main.projectile[index].active;
    }

    protected override void UpdateActive()
    {
        if (awaitingConfirmation)
        {
            // 只有服务器明确拒绝才退款；超时不重复请求，避免一发自爆扣两次层数。
            if (--confirmationRemaining <= 0) End(interrupted: true);
            return;
        }
        if (detonating && (Player.dead || !((Mokou)Owner).IsSelected || ((Mokou)Owner).IsNirvana))
        {
            End(interrupted: true);
            return;
        }
        // 光柱先结束时立即解除动作；正常结束共用光柱的五秒寿命。
        if (!detonating || channelWasAttached && !IsChanneling || --visualRemaining <= 0) End();
    }

    internal void ReceiveDetonationResult(int requestSerial, bool accepted)
    {
        if (!IsActive || !awaitingConfirmation || requestSerial != serial) return;
        awaitingConfirmation = false;
        if (accepted)
            visualRemaining = MokouIgniteExplosionProjectile.Lifetime;
        else
        {
            (Owner as Mokou)?.CancelSkillLifeUse(this);
            End(interrupted: true);
        }
    }

    protected override void OnEnd(bool interrupted)
    {
        StopChannel();
        // 强化和颜色持续锁定到光柱结束，不在生成弹幕的当帧提前清空。
        (Owner as Mokou)?.CompleteSkillLifeUse(this);
        detonating = awaitingConfirmation = false;
    }
}
