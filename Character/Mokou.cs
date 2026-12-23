using System;
using CharacterRely.Animation;
using CharacterRely.Content.ModCharacter;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Mokou_Character.Content.Mokou_Buff;
using Mokou_Character.Skill;
using Mokou_Character.Skill.Mokou_PassiveSkill;
using ReLogic.Content;
using Spine;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Character;

/// <summary>妹红角色：站立与移动动画、原版手臂动作及手持物品挂点。</summary>
public partial class Mokou : CharacterLib
{
    /// <summary>基础动作状态，使用轨道 0。</summary>
    public enum MovementState
    {
        /// <summary>站立。</summary>
        Idle,
        /// <summary>移动。</summary>
        Move,
        /// <summary>离地上升，收腿。</summary>
        Rise,
        /// <summary>下落，伸腿准备着地。</summary>
        Fall,
        /// <summary>翅膀或火箭靴提供动力的飞行。</summary>
        Fly
    }

    /// <summary>角色选择界面使用站立动画。</summary>
    public override string PreviewAnimationName => "idle";

    public override bool PassiveSkillsEnabled => true;

    /// <summary>注册全部可选技能；四个装配槽保留现有顺序，新技能可从可选列表换入。</summary>
    protected override CharacterRely.Content.SkillSystem.Skill[] CreateSkills()
        => new CharacterRely.Content.SkillSystem.Skill[]
        {
            new MokouClawSkill(),
            new MokouKafuuKaiseyKickSkill(),
            new MokouPhoenixPossessionSkill(),
            new MokouSacrificeStrikeSkill(),
            new MokouResurrectionSkill(),
            new MokouIgniteSkill(),
            new MokouSacrificeReflectionSkill(),
            new MokouBirdSnipeSkill()
        };

    /// <summary>本玩家的交替斜砍与强化双爪技能。</summary>
    public MokouClawSkill ClawSkill => (MokouClawSkill)GetSkill(MokouClawSkill.SkillId);

    /// <summary>本玩家的凯风快晴踢技能。</summary>
    public MokouKafuuKaiseyKickSkill KafuuKaiseyKickSkill
        => (MokouKafuuKaiseyKickSkill)GetSkill(MokouKafuuKaiseyKickSkill.SkillId);

    /// <summary>吟唱后进入不死鸟形态的主动技能。</summary>
    public MokouPhoenixPossessionSkill PhoenixPossessionSkill
        => (MokouPhoenixPossessionSkill)GetSkill(MokouPhoenixPossessionSkill.SkillId);

    internal bool IsPhoenixChanting => IsSelected && PhoenixPossessionSkill.IsChanting;

    /// <summary>着火符及八层自爆；光柱存在期间锁定原地蓄力动作。</summary>
    public MokouIgniteSkill IgniteSkill => (MokouIgniteSkill)GetSkill(MokouIgniteSkill.SkillId);
    internal bool IsIgniteDetonating => IsSelected && IgniteSkill.IsChanneling;

    /// <summary>不死身的舍身击；后续冲刺次数保存在本玩家的技能实例中。</summary>
    public MokouSacrificeStrikeSkill SacrificeStrikeSkill
        => (MokouSacrificeStrikeSkill)GetSkill(MokouSacrificeStrikeSkill.SkillId);

    private MokouBirdSnipeSkill BirdSnipeSkill => GetSkill(MokouBirdSnipeSkill.SkillId) as MokouBirdSnipeSkill;

    // 这些技能直接写手臂角度，基础移动轨道只接管腿部。
    private bool IsHandSkillActive => ClawSkill.IsPerformingAction || BirdSnipeSkill.IsPerformingAction
        || ReflectionSkill.IsPerformingAction || IsRemoteVisualAction(VisualAction.Claw)
        || IsRemoteVisualAction(VisualAction.Bird) || IsRemoteVisualAction(VisualAction.Reflection);
    private bool IsSkillPoseActive => ClawSkill.IsPerformingAction || KafuuKaiseyKickSkill.IsPerformingAction
        || IsPhoenixChanting || SacrificeStrikeSkill.IsDashing || IsResurrecting || IsIgniteDetonating
        || IgniteSkill.IsThrowing || ReflectionSkill?.IsPerformingAction == true || BirdSnipeSkill?.IsPerformingAction == true;

    private bool HasSkillPose => IsSkillPoseActive || HasRemoteVisualAction;
    
    protected override CharacterRely.Content.SkillSystem.PassiveSkill[]
        CreatePassiveSkills()
        => new CharacterRely.Content.SkillSystem.PassiveSkill[]
        {
            new Person_Of_Hourai(),
            new Fire_Ctrl(),
            new Nirvana(),
            new Jintai_Shizen_Hakka()
        };
    

    /// <summary>以脚底为原点放大角色，持物和技能挂点共用此比例；额外宽度由模型根骨骼控制。</summary>
    public override float CharacterScale => 0.0675f;

    /// <summary>本玩家的基础动作状态机；重复选择相同状态不会重置动画。</summary>
    public SpineAnimationStateMachine<MovementState> MovementMachine
        => GetAnimationStateMachine<MovementState>(0, machine =>
        {
            machine.RegisterState(MovementState.Idle, "idle", fadeInSeconds: 0.1f);
            machine.RegisterState(MovementState.Move, "move", fadeInSeconds: 0.1f);
            // 空中使用稳定底层，具体身体/腿/翅膀由程序动作层控制。
            machine.RegisterState(MovementState.Rise, "idle", fadeInSeconds: 0.12f);
            machine.RegisterState(MovementState.Fall, "idle", fadeInSeconds: 0.12f);
            machine.RegisterState(MovementState.Fly, "idle", fadeInSeconds: 0.15f);
        });

    /// <summary>绑定手臂</summary>
    public VanillaItemActionAdapter VanillaActions
    {
        get
        {
            EnsureLocomotion();
            return GetVanillaItemActions(actions =>
            {
                BindItemArms(Animator, actions);
                // 主动技能期间由技能代码控制骨骼姿势，避免原版手臂姿势覆盖。
                actions.PoseFilter = _ => !HasSkillPose;
            });
        }
    }

    private static void BindItemArms(SpinePlayer animator, VanillaItemActionAdapter actions)
    {
        actions.BindFrontArm("front_arm", "front_hand");
        actions.BindBackArm("back_arm", "back_hand");
        Bone arm = animator.Skeleton.FindBone("front_arm");
        Bone forearm = animator.Skeleton.FindBone("front_hand");
        Bone wrist = animator.Skeleton.FindBone("front_wrist");
        animator.WorldPoseApplied += () =>
        {
            var frame = actions.Frame;
            if (!actions.IsControlling || frame.Action != VanillaItemAction.Swing || !frame.FrontArm.Active) return;
            // 原版提供挥动方向；忽略伸展量，使肩、肘、腕始终在同一直线上。
            Vector2 reach = frame.FrontArm.Reach.RotatedBy(-actions.DrawRotation);
            if (!float.IsFinite(reach.X) || !float.IsFinite(reach.Y)) return;
            if (reach.LengthSquared() < 0.000001f) reach = new Vector2(animator.FlipX ? -1f : 1f, 0f);
            IkConstraint.Apply(arm, arm.WorldX + reach.X * arm.Data.Length,
                arm.WorldY - reach.Y * arm.Data.Length, false, false, false, 1f);
            forearm.UpdateWorldTransform(forearm.AX, forearm.AY, 0f, forearm.AScaleX, forearm.AScaleY, 0f, 0f);
            wrist.UpdateWorldTransform(wrist.AX, wrist.AY, 0f, wrist.AScaleX, wrist.AScaleY, 0f, 0f);
        };
    }

    /// <summary>加载资源</summary>
    protected override SpineAsset LoadAnimationAsset()
        => SpineAsset.Load(Mod, "Assets/mokou.json", "Assets/mokou.atlas");

    /// <summary>选择地面/空中姿势，再让原版持物手臂和技能接管对应部位。</summary>
    protected override void UpdateAnimation()
    {
        if (Main.dedServ || Player.dead) return;
        UpdateMultiplayerVisualState();

        Animator.FlipX = DrawDirection < 0;
        UpdateLocomotion();
        _ = VanillaActions;
        UpdatePhoenixWings();
        IgniteSkill.UpdateChannelPose();
        IgniteSkill.UpdateThrowPose();
        ReflectionSkill?.UpdatePose();
        BirdSnipeSkill?.UpdatePose();
        ApplyMultiplayerVisualState();
    }

    #region 人体自燃
    /// <summary>
    /// 人体自燃所累计的生命值
    /// </summary>
    public float Jintai_Shizen_Hakka_Life = 0;
    /// <summary>
    /// 人体自燃状态是否可用
    /// </summary>
    public bool Jintai_Shizen_Hakka_Active => Jintai_Shizen_Hakka_Life >= SpontaneousCombustionLifeRequired;

    #endregion
    
    

    #region 涅槃所需变量
    private const int NirvanaDuration = 6 * 60;

    private int nirvanaTimeLeft;
    private Vector2 nirvanaPosition;
    internal bool IsNirvana => IsSelected && nirvanaTimeLeft > 0;

    public bool NirvanaHeatWaveEnabled { get; set; } = true;

    // 远端吟唱只参与绘制。实际技能的 HoldPosition 只能读取本机起手位置。
    private bool DrawNirvana => IsNirvana || IsRemoteVisualAction(VisualAction.Nirvana);
    private bool DrawChant => IsPhoenixChanting || IsRemoteVisualAction(VisualAction.Chant);
    internal bool IsNirvanaHeatWaveActive => NirvanaHeatWaveEnabled && (DrawNirvana || DrawChant)
        && IsDrawEnabled && Player.active && !Player.dead;

    internal float PhoenixEffectDuration => (DrawNirvana ? NirvanaDuration : MokouPhoenixPossessionSkill.ChantTicks) / 60f;
    private float PhoenixEffectElapsed => (IsNirvana ? NirvanaDuration - nirvanaTimeLeft
        : HasRemoteVisualAction ? RemoteVisualTick : PhoenixPossessionSkill.ElapsedTicks) / 60f;
    #endregion

    public Color fire_lightColor => HasRemoteVisualAction ? remoteVisual.Light
        : lockedSkillLightColor ?? GetUnlatchedLightColor(Jintai_Shizen_Hakka_Active);
    public Color fire_darkColor => HasRemoteVisualAction ? remoteVisual.Dark
        : lockedSkillDarkColor ?? GetUnlatchedDarkColor(Jintai_Shizen_Hakka_Active);
    /// <summary>按本次技能的强化结果取色，不读取其他正在脱手生效的技能颜色。</summary>
    private Color GetUnlatchedLightColor(bool empowered)
    {
        if (Player.HasBuff(BuffID.WeaponImbueCursedFlames))
            return empowered ? new Color(130, 200, 255) : Color.LightGreen;
        if (Player.HasBuff(ModContent.BuffType<WeaponImbueShadowFlame>()))
            return empowered ? new Color(204, 204, 255) : Color.BlueViolet;
        return empowered ? Color.GhostWhite : new Color(255, 184, 51);
    }

    private Color GetUnlatchedDarkColor(bool empowered)
    {
        if (Player.HasBuff(BuffID.WeaponImbueCursedFlames))
            return empowered ? new Color(64, 224, 208) : Color.Green;
        if (Player.HasBuff(ModContent.BuffType<WeaponImbueShadowFlame>()))
            return empowered ? new Color(111, 0, 255) : Color.Purple;
        return empowered ? Color.DodgerBlue : new Color(166, 15, 3);
    }

    public override void DrawCharacter(GraphicsDevice graphicsDevice)
    {
        if (DrawResurrectionBody(graphicsDevice)) return;
        if ((!DrawNirvana && !DrawChant && ActiveOverdrive == null) || Main.dedServ || Player.dead)
        {
            base.DrawCharacter(graphicsDevice);
            return;
        }

        DrawNirvanaVortexSide(front: false);
        base.DrawCharacter(graphicsDevice);
        DrawNirvanaVortexSide(front: true);
    }

    /// <summary>提供本帧热浪参数；场景系统复用原版两张 RT，不在角色绘制中备份整屏。</summary>
    internal bool TryGetNirvanaHeatWave(out Vector2 center, out Vector2 halfSize, out float elapsed)
    {
        center = default;
        halfSize = default;
        elapsed = 0f;
        if (!IsNirvanaHeatWaveActive)
            return false;
        elapsed = PhoenixEffectElapsed;

        const int width = 340;
        const int height = 280;
        Matrix view = Main.GameViewMatrix.TransformationMatrix;
        center = Vector2.Transform(
            Player.Bottom - Main.screenPosition - new Vector2(0f, height * 0.5f), view);
        halfSize = new Vector2(
            Vector2.TransformNormal(new Vector2(width * 0.5f, 0f), view).Length(),
            Vector2.TransformNormal(new Vector2(0f, height * 0.5f), view).Length());
        return center.X + halfSize.X > 0f && center.X - halfSize.X < Main.screenWidth &&
               center.Y + halfSize.Y > 0f && center.Y - halfSize.Y < Main.screenHeight;
    }

    /// <summary>将原版手持物品移到前臂末端，返回世界坐标。</summary>
    public override bool TryGetHeldItemDrawPosition(out Vector2 worldPosition)
    {
        worldPosition = default;
        if (!IsSelected || !IsDrawEnabled || Main.dedServ || !Player.active || Player.dead)
            return false;

        var actions = VanillaActions;
        Animator.FlipX = DrawDirection < 0;
        Animator.RefreshWorldPose();
        if (!actions.TryGetHandPosition(true, out Vector2 hand)) return false;
        
        
        worldPosition = Player.Bottom + hand * CharacterScale;
        return true;
    }

    private int KillCD = 0;
    private int? NPCIndex = null;
    public override bool PreKill(double damage, int hitDirection, bool pvp, ref bool playSound, ref bool genDust,
        ref PlayerDeathReason damageSource)
    {
        if (IsNirvana)
        {
            Player.statLife = 1;
            return false;
        }
        if (IsSelected && KillCD == 0)
        {
            NPCIndex = damageSource.SourceNPCIndex;
            Player.statLife = 1;
            //涅槃期间无敌
            
            StartNirvana();
            return false;
        }

        return true;
    }

    public override void PreUpdate()
    {
        // 冷却按游戏实际运行时间推进；暂停不消耗重生冷却。
        if (KillCD > 0) KillCD--;
        if (!IsSelected || Player.dead)
        {
            nirvanaTimeLeft = 0;
            ResetVisualState();
            return;
        }
        #region 涅槃所需
        //普通的时间自减
        if (nirvanaTimeLeft > 0)
        {
            nirvanaTimeLeft--;
            if (nirvanaTimeLeft == 0)
            {
                Player.statLife = Player.statLifeMax2;
                EnterPhoenixForm();
            }
        }
        
        if (IsNirvana)
        {
            Player.immune = true;
            Player.immuneTime = 2;
            Player.immuneNoBlink = true;
        }
        #endregion
    }

    public override bool CanUseItem(Item item)
    {
        return !IsNirvana && (!IsSelected || !IsSkillPoseActive);
    }

    public override void PostUpdateEquips()
    {
        #region 玩家选取妹红后修改其防御力以及生命恢复
        if (IsSelected)
        {
            CapturePassiveRecoveryRate();
            Player.statDefense *= 0f;
        }
        #endregion
        ApplyPhoenixFlight();
    }
    
    public override void SetControls()
    {
        // 技能只占用手部操作，移动仍由基础动作轨道处理。
        if (IsSelected && IsSkillPoseActive)
        {
            Player.controlUseItem = false;
            Player.controlUseTile = false;
        }

        if (IsSelected && (KafuuKaiseyKickSkill.IsPerformingAction || SacrificeStrikeSkill.IsDashing))
        {
            Player.controlLeft = false;
            Player.controlRight = false;
            Player.controlUp = false;
            Player.controlDown = false;
            Player.controlJump = false;
        }

        #region 涅槃所需
        //防止后面和别的冲突
        if (IsNirvana || IsPhoenixChanting || IsResurrecting || IsIgniteDetonating)
        {
            Player.controlLeft = false;
            Player.controlRight = false;
            Player.controlUp = false;
            Player.controlDown = false;
            Player.controlJump = false;
            Player.controlUseItem = false; 
            Player.controlUseTile = false; 
        }
        if (IsResurrecting || IsIgniteDetonating)
        {
            Player.controlHook = false;
            Player.controlMount = false;
        }
        #endregion
    }

    #region 涅槃所需方法
    /// <summary>
    /// 开启涅槃 保持玩家位置并且静止不动
    /// </summary>
    public void StartNirvana()
    {
        if (!IsSelected || IsNirvana || KillCD > 0)
            return;

        // 所有重生入口共用 5 分钟冷却；先占用冷却，再中断技能，防止回调重复触发。
        KillCD = Nirvana.CooldownTicks;
        nirvanaTimeLeft = NirvanaDuration;
        nirvanaPosition = Player.position;
        foreach (var skill in Skills) skill.End(interrupted: true);
        Player.ClearBuff(ModContent.BuffType<PhoenixFormBuff>());
        Player.velocity = Vector2.Zero;
    }
    #endregion
    
}

#region 限伤
public class Mokou_DamageModify_Projectile : GlobalProjectile
{
    public override void ModifyHitPlayer(Projectile projectile, Player target, ref Player.HurtModifiers modifiers)
    {
        if (!target.GetModPlayer<Mokou>().IsSelected)
            return;
        int maxDamage = Math.Max(
            1, (int)(target.statLifeMax2 * 0.3f));

        modifiers.SetMaxDamage(maxDamage);
    }
}

public class Mokou_DamageModify_NPC : GlobalNPC
{
    public override void ModifyHitPlayer(NPC npc, Player target, ref Player.HurtModifiers modifiers)
    {
        if (!target.GetModPlayer<Mokou>().IsSelected)
            return;
        int maxDamage = Math.Max(
            1, (int)(target.statLifeMax2 * 0.3f));

        modifiers.SetMaxDamage(maxDamage);
    }
}
#endregion
