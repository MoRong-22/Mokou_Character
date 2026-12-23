using System;
using System.Collections.Generic;
using CharacterRely.Animation;
using CharacterRely.Content.SkillSystem;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Mokou_Character.SkillVisuals;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

/// <summary>三轮短点射；每轮锁定方向，轮间重新瞄准。弹幕离手后继续飞行。</summary>
public sealed class MokouBirdSnipeSkill : CharacterRely.Content.SkillSystem.Skill, IMokouActionSkill
{
    public const string SkillId = "bird_snipe";
    public const int LifeCost = 50, CooldownTicks = 6 * 60;
    internal const int RoundTicks = 24, ShotTicks = 4, RoundCount = 3, ShotsPerRound = 3;
    internal const int ActionTicks = (RoundCount - 1) * RoundTicks + (ShotsPerRound - 1) * ShotTicks + 8;
    private readonly List<(Projectile Projectile, int Identity)> birds = new();
    private MokouSkillDamageSnapshot damage;
    private Vector2 aim;
    private Color dark, light;
    private SpinePlayer posedAnimator;
    private int lastShotTick, facing;

    public bool IsPerformingAction => IsActive && ElapsedTicks < ActionTicks;

    public MokouBirdSnipeSkill() : base(new SkillInfo(SkillId, "{$Mods.Mokou_Character.Skills.Bird.Name}", "{$Mods.Mokou_Character.Skills.Bird.Description}",
        iconPath: "Mokou_Character/Assets/Skills/MokouPhoenixWingProjectile",
        cooldownTicks: CooldownTicks, durationTicks: ActionTicks + MokouBirdSnipeProjectile.Lifetime + 2, cost: 0)) { }

    protected override bool CanUse()
        => !Main.dedServ && Player.whoAmI == Main.myPlayer && !Player.CCed
            && !Player.pulley && !Player.mount.Active && Player.grapCount == 0
            && Player.itemAnimation == 0 && Player.heldProj < 0
            && Owner is Mokou character && character.CanSpendSkillLife(LifeCost)
            && !character.IsNirvana && !character.IsResurrecting && !character.HasBlockingSkillAction(this);

    protected override bool OnUse()
        => ((Mokou)Owner).TryUseSkillWithLifeCost(this, LifeCost, empowered =>
        {
            birds.Clear();
            damage = MokouSkillBalance.Capture(Player, empowered);
            dark = ((Mokou)Owner).fire_darkColor;
            light = ((Mokou)Owner).fire_lightColor;
            lastShotTick = 0;
            ReadAim();
            return Shoot(0);
        });

    private void ReadAim()
    {
        aim = (Main.MouseWorld - Player.MountedCenter).SafeNormalize(new Vector2(Player.direction, 0f));
        facing = Math.Abs(aim.X) < 0.03f ? Player.direction : aim.X < 0f ? -1 : 1;
        Player.ChangeDir(facing);
    }

    private bool Shoot(int shot)
    {
        // 三发仅有很小的散角，留给玩家瞄准；伤害和颜色整套快照固定。
        Vector2 direction = aim.RotatedBy((shot - 1) * 0.045f);
        int index = Projectile.NewProjectile(Player.GetSource_FromThis("CharacterSkill:" + Id),
            Player.MountedCenter + aim * 14f, direction * MokouBirdSnipeProjectile.Speed,
            ModContent.ProjectileType<MokouBirdSnipeProjectile>(),
            damage.Resolve(Math.Max(1, damage.Base.Claw / 2)), 1.5f, Player.whoAmI);
        if ((uint)index >= Main.maxProjectiles || !Main.projectile[index].active
            || Main.projectile[index].ModProjectile is not MokouBirdSnipeProjectile bird) return false;
        bird.SetColors(dark, light);
        birds.Add((Main.projectile[index], Main.projectile[index].identity));
        lastShotTick = IsActive ? ElapsedTicks : 0;
        SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.35f, Pitch = 0.3f + shot * 0.08f }, Player.Center);
        return true;
    }

    protected override void UpdateActive()
    {
        var character = (Mokou)Owner;
        if (Player.dead || !character.IsSelected || character.IsNirvana || character.IsResurrecting
            || IsPerformingAction && (Player.CCed || Player.mount.Active || Player.pulley || Player.grapCount > 0))
        {
            End(interrupted: true);
            return;
        }
        int phase = ElapsedTicks % RoundTicks;
        if (IsPerformingAction)
        {
            if (phase > (ShotsPerRound - 1) * ShotTicks || phase == 0) ReadAim();
            else Player.ChangeDir(facing);
            if (ElapsedTicks < RoundCount * RoundTicks && phase <= (ShotsPerRound - 1) * ShotTicks
                && phase % ShotTicks == 0)
                Shoot(phase / ShotTicks);
        }
        else ClearPose();
        birds.RemoveAll(entry => !IsOwnBird(entry));
        if (!IsPerformingAction && birds.Count == 0) End();
    }

    private bool IsOwnBird((Projectile Projectile, int Identity) entry)
        => entry.Projectile.active && entry.Projectile.identity == entry.Identity
            && entry.Projectile.owner == Player.whoAmI && entry.Projectile.ModProjectile is MokouBirdSnipeProjectile;

    internal void UpdatePose()
    {
        if (IsPerformingAction) ApplyAim(ElapsedTicks, facing, aim, lastShotTick);
    }

    internal int VisualFacing => facing;
    internal float VisualAngle => aim.ToRotation();
    internal int LastShotTick => lastShotTick;

    internal void ApplyRemotePose(int tick, int direction, float angle, int shotTick)
    {
        ApplyAim(tick, direction, angle.ToRotationVector2(), shotTick);
    }

    private void ApplyAim(int tick, int direction, Vector2 forward, int shotTick)
    {
        SpinePlayer animator = Owner.Animator;
        if (animator is not { IsDisposed: false }) return;
        if (!ReferenceEquals(posedAnimator, animator)) { ClearPose(); posedAnimator = animator; }
        animator.FlipX = direction < 0;
        float recoil = 1f - MokouSkillMotion.Smooth((tick - shotTick) / 5f);
        animator.SetBoneRotationOffset("front_arm", 0f);
        animator.SetBoneRotationOffset("front_hand", 0f);
        MokouSkillMotion.AimBone(animator, "front_arm", forward.RotatedBy(-0.15f * direction * recoil), direction);
        MokouSkillMotion.AimBone(animator, "front_hand", forward, direction);
        animator.SetBoneRotationOffset("back_arm", 0.35f);
        animator.SetBoneRotationOffset("body_1", -0.09f * recoil);
    }

    internal void ClearPose()
    {
        if (posedAnimator is { IsDisposed: false } animator)
        {
            animator.SetBoneRotationOffset("front_arm", 0f);
            animator.SetBoneRotationOffset("front_hand", 0f);
            animator.SetBoneRotationOffset("back_arm", 0f);
            animator.SetBoneRotationOffset("body_1", 0f);
        }
        posedAnimator = null;
    }

    protected override void OnEnd(bool interrupted)
    {
        ClearPose();
        if (interrupted)
            foreach (var entry in birds) if (IsOwnBird(entry)) entry.Projectile.Kill();
        birds.Clear();
        ((Mokou)Owner).CompleteSkillLifeUse(this);
    }
}
