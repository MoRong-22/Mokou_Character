using System;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;

namespace Mokou_Character.Character;

public partial class Mokou
{
    internal const byte VisualStatePacket = 11;
    private const int RefreshTicks = 12;
    private enum VisualAction : byte { None, Claw, Kick, Chant, Throw, Reflection, Bird, Sacrifice, Resurrection, Nirvana }

    // Tick 是当前动作段的时间。Detail 按动作保存旋踢阶段、反击帧、上次射击帧等。
    // 舍身击额外同步碰撞处理后的角色位置。其他技能不下发位置、伤害或消耗。
    private readonly record struct VisualState(VisualAction Action, int Tick, int Facing, float Angle,
        byte Detail, bool Empowered, bool Wings, Vector2 Position, Color Dark, Color Light)
    {
        internal bool Idle => Action == VisualAction.None && !Wings;

        internal bool ShouldSend(VisualState previous, ulong elapsed)
        {
            if (Idle && previous.Idle) return false;
            if (Action != previous.Action || Wings != previous.Wings || Detail != previous.Detail
                || Empowered != previous.Empowered || Facing != previous.Facing || Tick < previous.Tick
                || Dark != previous.Dark || Light != previous.Light
                || Action == VisualAction.Sacrifice && Vector2.DistanceSquared(Position, previous.Position) >= 36f) return true;
            if (Action == VisualAction.None) return elapsed >= 30;
            return elapsed >= RefreshTicks || (elapsed >= 2 && MathF.Abs(Angle - previous.Angle) > 0.015f);
        }

        internal void Write(BinaryWriter writer, int owner)
        {
            writer.Write(VisualStatePacket);
            writer.Write((byte)owner);
            writer.Write((byte)Action);
            writer.Write((ushort)Tick);
            writer.Write((sbyte)Facing);
            writer.Write(Angle);
            writer.Write(Detail);
            writer.Write((byte)((Empowered ? 1 : 0) | (Wings ? 2 : 0)));
            writer.Write(Action == VisualAction.Sacrifice ? Position.X : 0f);
            writer.Write(Action == VisualAction.Sacrifice ? Position.Y : 0f);
            writer.Write(Dark.PackedValue);
            writer.Write(Light.PackedValue);
        }

        internal static bool TryRead(BinaryReader reader, out int owner, out VisualState state)
        {
            owner = reader.ReadByte();
            var action = (VisualAction)reader.ReadByte();
            int tick = reader.ReadUInt16(), facing = reader.ReadSByte();
            float angle = reader.ReadSingle();
            byte detail = reader.ReadByte(), flags = reader.ReadByte();
            Vector2 position = new(reader.ReadSingle(), reader.ReadSingle());
            Color dark = new() { PackedValue = reader.ReadUInt32() };
            Color light = new() { PackedValue = reader.ReadUInt32() };
            state = new(action, tick, facing, angle, detail, (flags & 1) != 0, (flags & 2) != 0,
                position, dark, light);
            return Enum.IsDefined(action) && facing is -1 or 1 && flags <= 3
                && float.IsFinite(angle) && MathF.Abs(angle) <= MathHelper.TwoPi
                && float.IsFinite(position.X) && float.IsFinite(position.Y);
        }
    }

    private VisualState remoteVisual, lastSentVisual;
    private VisualAction appliedAction;
    private ulong remoteReceivedAt, lastSentAt;
    private ulong RemoteAge => Main.GameUpdateCount - remoteReceivedAt;
    private int RemoteVisualTick => remoteVisual.Tick + (int)Math.Min(RemoteAge, 3UL * RefreshTicks);
    private bool IsObserver => Main.netMode == NetmodeID.MultiplayerClient && Player.whoAmI != Main.myPlayer;
    private bool HasRemoteVisualAction => remoteVisual.Action != VisualAction.None && IsObserver
        && RemoteAge < 3 * RefreshTicks && IsSelected && !Player.dead;
    private bool RemoteWings => remoteVisual.Wings && IsObserver && RemoteAge < 90;
    private bool IsRemoteVisualAction(VisualAction action) => remoteVisual.Action == action && HasRemoteVisualAction;
    public override int DrawDirection => HasRemoteVisualAction ? remoteVisual.Facing : Player.direction;

    private VisualState GetLocalVisualState()
    {
        VisualState Pose(VisualAction action, int tick, int facing = 0, float angle = 0f,
            int detail = 0, bool empowered = false) => new(action, tick,
            (facing == 0 ? Player.direction : facing) < 0 ? -1 : 1,
            float.IsFinite(angle) ? angle : 0f, (byte)detail, empowered, IsPhoenixForm,
            action == VisualAction.Sacrifice ? Player.position : Vector2.Zero,
            fire_darkColor, fire_lightColor);

        if (IsNirvana) return Pose(VisualAction.Nirvana, NirvanaDuration - nirvanaTimeLeft);
        if (ClawSkill.HasVisualPose)
            return Pose(VisualAction.Claw, ClawSkill.VisualTick, ClawSkill.VisualFacing, ClawSkill.VisualAngle,
                ClawSkill.VisualOrbit ? 1 : 0, ClawSkill.VisualEmpowered);
        if (KafuuKaiseyKickSkill.IsPerformingAction)
            return Pose(VisualAction.Kick, KafuuKaiseyKickSkill.VisualTick, KafuuKaiseyKickSkill.VisualFacing,
                KafuuKaiseyKickSkill.VisualAngle, KafuuKaiseyKickSkill.VisualPhase);
        if (PhoenixPossessionSkill.IsChanting) return Pose(VisualAction.Chant, PhoenixPossessionSkill.ElapsedTicks);
        if (IgniteSkill.IsThrowing)
            return Pose(VisualAction.Throw, IgniteSkill.ElapsedTicks, IgniteSkill.VisualFacing, IgniteSkill.VisualAngle);
        if (ReflectionSkill.IsPerformingAction)
            return Pose(VisualAction.Reflection, ReflectionSkill.ElapsedTicks,
                detail: ReflectionSkill.CounterFrame + 1, empowered: ReflectionSkill.IsOverdriveReady);
        if (BirdSnipeSkill.IsPerformingAction)
            return Pose(VisualAction.Bird, BirdSnipeSkill.ElapsedTicks, BirdSnipeSkill.VisualFacing,
                BirdSnipeSkill.VisualAngle, BirdSnipeSkill.LastShotTick);
        if (IsResurrecting)
            return Pose(VisualAction.Resurrection, ResurrectionSkill.VisualTick, detail: ResurrectionSkill.Arrived ? 1 : 0);
        if (SacrificeStrikeSkill.HasVisualPose)
            return Pose(VisualAction.Sacrifice, SacrificeStrikeSkill.VisualTick, SacrificeStrikeSkill.VisualFacing,
                SacrificeStrikeSkill.VisualAngle, SacrificeStrikeSkill.Recovering ? 1 : 0);
        return Pose(VisualAction.None, 0);
    }

    private void UpdateMultiplayerVisualState()
    {
        if (Main.netMode != NetmodeID.MultiplayerClient) return;
        if (IsObserver)
        {
            if (appliedAction != VisualAction.None && !IsRemoteVisualAction(appliedAction)) ClearRemoteVisualPose();
            return;
        }
        VisualState state = GetLocalVisualState();
        if (!state.ShouldSend(lastSentVisual, Main.GameUpdateCount - lastSentAt)) return;
        SendVisualState((Mokou_Character)Mod, Player.whoAmI, state, -1);
        lastSentVisual = state;
        lastSentAt = Main.GameUpdateCount;
    }

    private void ApplyMultiplayerVisualState()
    {
        if (!HasRemoteVisualAction) return;
        var state = remoteVisual;
        if (state.Action == VisualAction.Sacrifice)
        {
            // 显示端使用已同步的权威位置，不重播施法者的碰撞或攻击判定。
            Player.position = state.Position;
            Player.velocity = Vector2.Zero;
            Player.ChangeDir(state.Facing);
        }
        int tick = RemoteVisualTick;
        appliedAction = state.Action;
        switch (state.Action)
        {
            case VisualAction.Claw:
                ClawSkill.ApplyRemotePose(tick, state.Facing, state.Angle, state.Empowered, state.Detail != 0);
                break;
            case VisualAction.Kick:
                KafuuKaiseyKickSkill.ApplyRemotePose(tick, state.Facing, state.Angle, state.Detail);
                break;
            case VisualAction.Chant:
                PhoenixPossessionSkill.ApplyRemotePose(tick);
                break;
            case VisualAction.Throw:
                IgniteSkill.ApplyRemoteThrowPose(tick, state.Facing, state.Angle);
                break;
            case VisualAction.Reflection:
                ReflectionSkill.ApplyRemotePose(tick, state.Detail - 1, state.Empowered, state.Facing);
                break;
            case VisualAction.Bird:
                BirdSnipeSkill.ApplyRemotePose(tick, state.Facing, state.Angle, state.Detail);
                break;
            case VisualAction.Sacrifice:
                SacrificeStrikeSkill.ApplyRemotePose(tick, state.Angle, state.Detail != 0);
                break;
            // 涅槃与传送的身体显隐、漩涡和热浪由 DrawCharacter 读取同一个时钟。
        }
    }

    private void ClearRemoteVisualPose()
    {
        switch (appliedAction)
        {
            case VisualAction.Claw: ClawSkill.ClearRemotePose(); break;
            case VisualAction.Kick: KafuuKaiseyKickSkill.ClearRemotePose(); break;
            case VisualAction.Chant: PhoenixPossessionSkill.ClearRemotePose(); break;
            case VisualAction.Throw: IgniteSkill.ClearRemoteThrowPose(); break;
            case VisualAction.Reflection: ReflectionSkill.ClearPose(); break;
            case VisualAction.Bird: BirdSnipeSkill.ClearPose(); break;
            case VisualAction.Sacrifice: SacrificeStrikeSkill.ClearRemotePose(); break;
        }
        appliedAction = VisualAction.None;
    }

    private void ResetVisualState()
    {
        if (appliedAction != VisualAction.None && IsSelected) ClearRemoteVisualPose();
        appliedAction = VisualAction.None;
        remoteVisual = lastSentVisual = default;
    }

    public override void OnEnterWorld() => ResetVisualState();
    public override void PlayerDisconnect() => ResetVisualState();

    internal static void HandleVisualState(Mokou_Character mod, BinaryReader reader, int sender)
    {
        if (!VisualState.TryRead(reader, out int owner, out var state)) return;
        if (Main.netMode == NetmodeID.Server) owner = sender;
        if ((uint)owner >= Main.maxPlayers || !Main.player[owner].active || Main.player[owner].dead) return;
        var character = Main.player[owner].GetModPlayer<Mokou>();
        if (!character.IsSelected) return;
        if (Main.netMode == NetmodeID.Server)
        {
            SendVisualState(mod, owner, state, owner);
            return;
        }
        if (!character.IsObserver) return;
        character.remoteVisual = state;
        character.remoteReceivedAt = Main.GameUpdateCount;
    }

    private static void SendVisualState(Mokou_Character mod, int owner, VisualState state, int ignore)
    {
        var packet = mod.GetPacket();
        state.Write(packet, owner);
        packet.Send(ignoreClient: ignore);
    }
}
