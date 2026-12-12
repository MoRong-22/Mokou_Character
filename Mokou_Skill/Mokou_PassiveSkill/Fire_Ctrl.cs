using CharacterRely.Content.SkillSystem;
using Mokou_Character.Content.Mokou_Buff;
using Terraria.ID;
using Terraria.ModLoader;

namespace Mokou_Character.Skill.Mokou_PassiveSkill;

public class Fire_Ctrl : PassiveSkill
{
    public Fire_Ctrl() : base(id:"Fire_Ctrl",name: "{$Mods.Mokou_Character.Passives.Flame.Name}",
        description: "{$Mods.Mokou_Character.Passives.Flame.Description}"){}
    protected override void ApplyEffects()
    {
        if (Player.HasBuff(BuffID.ShadowFlame))
        {
            Player.AddBuff(ModContent.BuffType<WeaponImbueShadowFlame>(),60*20);
            Player.ClearBuff(BuffID.ShadowFlame);
        }

        if (Player.HasBuff(BuffID.CursedInferno))
        {
            Player.AddBuff(BuffID.WeaponImbueCursedFlames, 60 * 20);
            Player.ClearBuff(BuffID.CursedInferno);
        }
        if(Player.HasBuff(BuffID.OnFire))
            Player.ClearBuff(BuffID.OnFire);
        if(Player.HasBuff(BuffID.Frostburn))
            Player.ClearBuff(BuffID.Frostburn);
        if(Player.HasBuff(BuffID.Frostburn2))
            Player.ClearBuff(BuffID.Frostburn2);
        if(Player.HasBuff(BuffID.Burning))
            Player.ClearBuff(BuffID.Burning);
        if(Player.HasBuff(BuffID.OnFire3))
            Player.ClearBuff(BuffID.OnFire3);
    }
}