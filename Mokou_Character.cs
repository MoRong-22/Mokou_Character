using System.IO;
using CharacterRely;
using CharacterRely.Content.ModCharacter;
using Mokou_Character.Character;
using Mokou_Character.Skill;
using Terraria.ModLoader;

namespace Mokou_Character
{
	/*TODO : 使用部分技能可以积攒一种值 该值为妹红自爆所需的消耗值 程度会在妹红身上体现出来（体现程度为身上发光以及闪烁的小火苗）
	 使用自爆型技能的时候 根据技能效果消耗对应层数可以获得不同的效果
	 目前设计为 自爆强化的技能仅强化近身技能/或者把某些技能变成近身技能 人体自燃则是强化所有的技能且有额外增伤*/
	/// <summary>妹红角色模组入口，负责初始化角色库并转交联机数据包。</summary>
	public class Mokou_Character : Mod
	{
		/// <summary>加载角色选择、动画绘制、物品适配和技能系统。</summary>
		public override void Load()
		{
			CharacterRelyLibrary.Initialize(this);
			// 注册后自动出现在新建玩家时的角色选择界面。
			CharacterRegistry.Register<Mokou>(this, "mokou", "{$Mods.Mokou_Character.Character.Name}", "{$Mods.Mokou_Character.Character.Description}");
		}

		/// <summary>读取外层消息编号，将角色库的数据包交回库处理。</summary>
		public override void HandlePacket(BinaryReader reader, int whoAmI)
		{
			byte messageType = reader.ReadByte();
			if (messageType == CharacterRelyLibrary.PacketId)
			{
				CharacterRelyLibrary.HandlePacket(reader, whoAmI);
				return;
			}

			if (messageType == Mokou.SelfExplosionPacket)
			{
				Mokou.ReceiveSelfExplosion(reader);
				return;
			}

			if (messageType == Mokou.VisualStatePacket)
			{
				Mokou.HandleVisualState(this, reader, whoAmI);
				return;
			}

			if (messageType == MokouIgniteTalismanProjectile.PickupRequest)
			{
				MokouIgniteTalismanProjectile.HandlePickup(reader, whoAmI);
				return;
			}

			if (messageType is IgniteDetonation.RequestPacket or IgniteDetonation.ResultPacket)
			{
				IgniteDetonation.Handle(this, messageType, reader, whoAmI);
				return;
			}

			if (messageType is MokouClawSkill.OrbitRequestPacket or MokouClawSkill.OrbitResultPacket)
			{
				MokouClawSkill.HandleOrbitPacket(this, messageType, reader, whoAmI);
				return;
			}

			if (messageType is MokouPhoenixPossessionSkill.OverdriveRequestPacket or MokouPhoenixPossessionSkill.OverdriveResultPacket)
			{
				MokouPhoenixPossessionSkill.HandleOverdrivePacket(this, messageType, reader, whoAmI);
				return;
			}

			if (messageType == MokouReflectionPackets.PacketId)
			{
				MokouReflectionPackets.Receive(reader, whoAmI);
				return;
			}

			if (messageType is ResurrectionTeleport.RequestPacket or ResurrectionTeleport.ResultPacket)
				ResurrectionTeleport.Handle(this, messageType, reader, whoAmI);
		}
	}
}
