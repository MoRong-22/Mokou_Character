using System;
using System.IO;
using Microsoft.Xna.Framework;
using Mokou_Character.Character;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill;

public sealed partial class MokouClawSkill
{
    public const int OrbitStackCost = 4;
    private const int OrbitStrikes = 10, OrbitSwingTicks = 5, OrbitStrikeTick = 2;
    private const int OrbitDuration = (OrbitStrikes - 1) * OrbitSwingTicks + OrbitStrikeTick + MokouFlameClawProjectile.OrbitLifetime;
    private const int ConfirmationTicks = 180;
    internal const byte OrbitRequestPacket = 6, OrbitResultPacket = 7;
    private float orbitStartAngle;
    private int orbitDirection, orbitStartTick, orbitSerial;
    private bool awaitingOrbit, orbitCast;
    private ulong nextServerOrbitTick;

    public bool IsOrbitReady => orbitCast || awaitingOrbit || Owner is Mokou character && character.SelfExplosionStacks >= OrbitStackCost;

    private bool BeginOrbitIfReady(Mokou character)
    {
        if (character.SelfExplosionStacks < OrbitStackCost) return false;
        Vector2 direction = (Main.MouseWorld - Player.MountedCenter).SafeNormalize(Vector2.UnitX * Player.direction);
        orbitStartAngle = direction.ToRotation();
        orbitDirection = direction.X < 0f ? -1 : 1;
        if (Main.netMode == NetmodeID.MultiplayerClient)
        {
            awaitingOrbit = true;
            ModPacket request = character.Mod.GetPacket();
            request.Write(OrbitRequestPacket);
            request.Write(++orbitSerial);
            request.Send();
            return true;
        }
        if (!character.TrySpendSelfExplosionStacks(OrbitStackCost)) return false;
        StartOrbit(0);
        return true;
    }

    private void StartOrbit(int startTick)
    {
        orbitCast = true;
        orbitStartTick = startTick;
        FaceOrbitStrike(0);
        ApplyPose(0, 0);
    }

    private void UpdateOrbit()
    {
        int tick = ElapsedTicks - orbitStartTick;
        if (tick <= 0) return;
        if (tick > OrbitStrikes * OrbitSwingTicks)
        {
            ReleasePose();
            if (tick >= OrbitDuration) End();
            return;
        }
        int index = (tick - 1) / OrbitSwingTicks;
        int phase = (tick - 1) % OrbitSwingTicks;
        FaceOrbitStrike(index);
        ApplyPose(index, phase);
        if (phase + 1 == OrbitStrikeTick) Strike(index);
    }

    private void FaceOrbitStrike(int index)
    {
        swingIndex = index;
        float angle = orbitStartAngle + orbitDirection * index * (MathHelper.TwoPi / OrbitStrikes);
        Vector2 direction = angle.ToRotationVector2();
        facing = direction.X < 0 ? -1 : 1;
        aimAngle = MathF.Atan2(direction.Y, MathF.Abs(direction.X));
        Player.ChangeDir(facing);
        animator.FlipX = facing < 0;
    }

    internal static void HandleOrbitPacket(Mod mod, byte message, BinaryReader reader, int sender)
    {
        int serial = reader.ReadInt32();
        if (message == OrbitResultPacket)
        {
            bool accepted = reader.ReadBoolean();
            if (Main.netMode == NetmodeID.MultiplayerClient)
                Main.LocalPlayer.GetModPlayer<Mokou>().ClawSkill?.ReceiveOrbitResult(serial, accepted);
            return;
        }
        if (Main.netMode != NetmodeID.Server || (uint)sender >= Main.maxPlayers) return;
        Player player = Main.player[sender];
        Mokou character = player.GetModPlayer<Mokou>();
        MokouClawSkill skill = character.IsSelected ? character.ClawSkill : null;
        bool permitted = skill != null && character.IsSkillEquipped(skill)
            && character.CanSpendSkillLife(LifeCost) && !player.CCed && !player.pulley && !player.mount.Active
            && !character.IsNirvana && !character.IsPhoenixChanting && !character.IsResurrecting && !character.IsIgniteDetonating
            && Main.GameUpdateCount >= skill.nextServerOrbitTick
            && character.TrySpendSelfExplosionStacks(OrbitStackCost);
        if (permitted) skill.nextServerOrbitTick = Main.GameUpdateCount + CooldownTicks;
        ModPacket reply = mod.GetPacket();
        reply.Write(OrbitResultPacket);
        reply.Write(serial);
        reply.Write(permitted);
        reply.Send(sender);
    }

    private void ReceiveOrbitResult(int serial, bool accepted)
    {
        if (!IsActive || !awaitingOrbit || serial != orbitSerial) return;
        awaitingOrbit = false;
        if (accepted && !Player.dead && animator is { IsDisposed: false }) StartOrbit(ElapsedTicks);
        else
        {
            if (!accepted) ((Mokou)Owner).CancelSkillLifeUse(this);
            End(interrupted: true);
        }
    }
}
