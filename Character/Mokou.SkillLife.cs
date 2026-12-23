using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Mokou_Character.Skill;
using Terraria;
using Terraria.ModLoader;
using CharacterSkill = CharacterRely.Content.SkillSystem.Skill;

namespace Mokou_Character.Character;

public partial class Mokou
{
    // 每个技能单独记账；不能让后释放的火爪结算仍留在场上的火柱。
    private sealed record SkillLifeUse(object Key, int Cost, bool Empowered, Color Dark, Color Light,
        bool ConsumesCombustion);
    private Dictionary<object, SkillLifeUse> skillLifeUses;
    private SkillLifeUse startingLifeUse;
    private bool startingSkillLifeUse;
    // 强化还在场上时，普通技能先结算到下一轮，避免被强化结束时的清零吞掉。
    private float nextCombustionLife;

    public override bool UsesCost => false;
    public const float SpontaneousCombustionLifeRequired = 300f;
    public const float EmpoweredSkillDamageMultiplier = 1.5f;
    public const int EmpoweredSkillHealing = 100;

    public static int GetEmpoweredSkillDamage(int damage, bool empowered)
        => empowered ? (int)MathF.Round(damage * EmpoweredSkillDamageMultiplier) : damage;

    public float SpontaneousCombustionProgress
        => MathHelper.Clamp(Jintai_Shizen_Hakka_Life / SpontaneousCombustionLifeRequired, 0f, 1f);

    /// <summary>仅动作阶段互斥。未接入动作接口的技能保守地占用其完整持续时间。</summary>
    internal bool HasBlockingSkillAction(CharacterSkill requester)
    {
        foreach (var skill in Skills)
            if (!ReferenceEquals(skill, requester) && skill.IsActive
                && (skill is not IMokouActionSkill action || action.IsPerformingAction)) return true;
        return false;
    }

    // 界面优先显示本次起手锁定的强化。尚未起手时，已被其他技能占用的自燃不能再次使用。
    internal bool HasCombustionFor(CharacterSkill skill)
        => skillLifeUses != null && skillLifeUses.TryGetValue(skill, out var use)
            ? use.Empowered : Jintai_Shizen_Hakka_Active && ReservedEmpowerment == null;

    private SkillLifeUse ReservedEmpowerment
    {
        get
        {
            if (skillLifeUses != null)
                foreach (var use in skillLifeUses.Values) if (use.Empowered) return use;
            return null;
        }
    }

    // 新动作优先显示自己的焰色；没有动作时保留尚未结束的强化技能颜色。
    private SkillLifeUse DisplayLifeUse
    {
        get
        {
            if (startingLifeUse != null) return startingLifeUse;
            SkillLifeUse latest = null, empowered = null;
            if (skillLifeUses != null)
                foreach (var use in skillLifeUses.Values)
                {
                    if (use.Key is CharacterSkill skill && skill.IsActive
                        && (skill is not IMokouActionSkill action || action.IsPerformingAction)) return use;
                    latest = use;
                    if (use.Empowered) empowered = use;
                }
            return empowered ?? latest;
        }
    }

    private Color? lockedSkillDarkColor => DisplayLifeUse?.Dark;
    private Color? lockedSkillLightColor => DisplayLifeUse?.Light;

    /// <summary>生命消耗不能致死；只检查，不扣血。</summary>
    public bool CanSpendSkillLife(int amount)
        => amount >= 0 && IsSelected && Player.active && !Player.dead && Player.statLife > amount;

    /// <summary>为指定技能独立记录消耗、强化与焰色。起手成功立即扣血，结束时按同一技能结算。可指定强化不消耗自燃进度。</summary>
    internal bool TryUseSkillWithLifeCost(CharacterSkill skill, int amount, Func<bool, bool> startSkill,
        bool consumesCombustion = true, bool allowEmpowerment = true)
        => ReferenceEquals(skill?.Owner, this) && TryBeginSkillLifeUse(skill, amount, startSkill, consumesCombustion, allowEmpowerment);

    /// <summary>兼容旧入口；没有技能标识时只允许独占释放，防止误结算其他技能。</summary>
    public bool TryUseSkillWithLifeCost(int amount, Func<bool, bool> startSkill)
        => (skillLifeUses == null || skillLifeUses.Count == 0) && TryBeginSkillLifeUse(this, amount, startSkill);

    private bool TryBeginSkillLifeUse(object key, int amount, Func<bool, bool> startSkill, bool consumesCombustion = true,
        bool allowEmpowerment = true)
    {
        ArgumentNullException.ThrowIfNull(startSkill);
        if (Main.dedServ || Player.whoAmI != Main.myPlayer || startingSkillLifeUse
            || skillLifeUses?.ContainsKey(key) == true || (key != this && skillLifeUses?.ContainsKey(this) == true)
            || IsResurrecting || !CanSpendSkillLife(amount)) return false;
        // 一次只保留一个强化技能；不消耗进度的火爪结束后仍可再次触发强化。
        bool empowered = allowEmpowerment && Jintai_Shizen_Hakka_Active && ReservedEmpowerment == null;
        startingLifeUse = new(key, amount, empowered, GetUnlatchedDarkColor(empowered), GetUnlatchedLightColor(empowered),
            consumesCombustion);
        startingSkillLifeUse = true;
        try
        {
            if (!startSkill(empowered)) return false;
            (skillLifeUses ??= new())[key] = startingLifeUse;
            Player.statLife -= amount;
            SyncCurrentLife();
            return true;
        }
        finally { startingLifeUse = null; startingSkillLifeUse = false; }
    }

    /// <summary>服务器明确拒绝释放时撤销本次预扣；不累计自燃，不触发强化回血。</summary>
    internal void CancelSkillLifeUse(CharacterSkill skill)
    {
        if (skillLifeUses == null || !skillLifeUses.Remove(skill, out var use)) return;
        if (use.Empowered && ReservedEmpowerment == null)
        {
            Jintai_Shizen_Hakka_Life = MathHelper.Clamp(Jintai_Shizen_Hakka_Life + nextCombustionLife,
                0f, SpontaneousCombustionLifeRequired);
            nextCombustionLife = 0f;
        }
        if (Player.active && !Player.dead && Player.statLife > 0)
        {
            Player.statLife = Math.Min(Player.statLifeMax2, Player.statLife + use.Cost);
            SyncCurrentLife();
        }
    }

    /// <summary>连段追加扣血仅累计到发起连段的技能，保持该技能最初的强化和颜色。</summary>
    internal bool TryContinueSkillWithLifeCost(CharacterSkill skill, int amount, Func<bool> continueSkill)
        => TryContinueSkillLifeUse(skill, amount, continueSkill);

    internal bool TryContinueSkillWithLifeCost(int amount, Func<bool> continueSkill)
        => TryContinueSkillLifeUse(this, amount, continueSkill);

    private bool TryContinueSkillLifeUse(object key, int amount, Func<bool> continueSkill)
    {
        ArgumentNullException.ThrowIfNull(continueSkill);
        if (Main.dedServ || Player.whoAmI != Main.myPlayer || startingSkillLifeUse
            || skillLifeUses == null || !skillLifeUses.TryGetValue(key, out var use)
            || IsResurrecting || !CanSpendSkillLife(amount)) return false;
        startingSkillLifeUse = true;
        startingLifeUse = use;
        try
        {
            if (!continueSkill()) return false;
            skillLifeUses[key] = use with { Cost = use.Cost + amount };
            Player.statLife -= amount;
            SyncCurrentLife();
            return true;
        }
        finally { startingLifeUse = null; startingSkillLifeUse = false; }
    }

    public bool TrySpendSkillLife(int amount) => TrySpendSkillLife(amount, out _);
    public bool TrySpendSkillLife(int amount, out bool empowered)
    {
        bool snapshot = false;
        bool success = TryUseSkillWithLifeCost(amount, value => { snapshot = value; return true; });
        empowered = snapshot;
        return success;
    }

    /// <summary>只结算指定技能，包含其脱手弹幕；重复结束无效，死亡时不恢复生命。</summary>
    internal void CompleteSkillLifeUse(CharacterSkill skill) => CompleteSkillLifeUseCore(skill);
    public void CompleteSkillLifeUse() => CompleteSkillLifeUseCore(this);

    private void CompleteSkillLifeUseCore(object key)
    {
        if (startingSkillLifeUse || skillLifeUses == null || !skillLifeUses.Remove(key, out var use)) return;
        if (!Player.active || Player.dead || Player.statLife <= 0)
        {
            if (skillLifeUses.Count == 0) nextCombustionLife = 0f;
            return;
        }
        if (use.Empowered)
        {
            // 火爪保留旧进度；其他强化技能仍清除旧进度，再计入期间的生命消耗。
            float retainedLife = use.ConsumesCombustion ? 0f : Jintai_Shizen_Hakka_Life;
            Jintai_Shizen_Hakka_Life = MathHelper.Clamp(retainedLife + nextCombustionLife + use.Cost,
                0f, SpontaneousCombustionLifeRequired);
            nextCombustionLife = 0f;
            RestoreLifeDirect(EmpoweredSkillHealing);
        }
        else if (ReservedEmpowerment != null)
            nextCombustionLife = MathHelper.Clamp(nextCombustionLife + use.Cost, 0f, SpontaneousCombustionLifeRequired);
        else
            Jintai_Shizen_Hakka_Life = MathHelper.Clamp(Jintai_Shizen_Hakka_Life + use.Cost, 0f, SpontaneousCombustionLifeRequired);
        if (use.Empowered || Jintai_Shizen_Hakka_Active) ResetPassiveRecovery();
        SyncCurrentLife();
    }

    /// <summary>传送只消费未被已释放技能占用的进度，不能把同一份强化同时用于传送回血。</summary>
    private float TakeUnreservedCombustionLife()
    {
        if (ReservedEmpowerment != null)
        {
            float available = nextCombustionLife;
            nextCombustionLife = 0f;
            return available;
        }
        float current = Jintai_Shizen_Hakka_Life;
        Jintai_Shizen_Hakka_Life = 0f;
        return current;
    }

    /// <summary>网络/存档克隆不能与真实玩家共享未完成的技能账本。</summary>
    public override ModPlayer Clone(Player newEntity)
    {
        var clone = (Mokou)base.Clone(newEntity);
        clone.remoteVisual = clone.lastSentVisual = default;
        clone.appliedAction = VisualAction.None;
        clone.remoteReceivedAt = clone.lastSentAt = 0;
        clone.skillLifeUses = null;
        clone.startingLifeUse = null;
        clone.startingSkillLifeUse = false;
        clone.nextCombustionLife = 0f;
        return clone;
    }
}
