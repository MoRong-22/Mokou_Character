using CharacterRely.Content.SkillSystem;
using Terraria;
using Terraria.ID;

namespace Mokou_Character.Skill.Mokou_PassiveSkill;

public class Person_Of_Hourai : PassiveSkill
{
    public Person_Of_Hourai() : base(
        id: "PersonHatred_of_Hourai",
        name: "{$Mods.Mokou_Character.Passives.Hourai.Name}",
        description: "{$Mods.Mokou_Character.Passives.Hourai.Description}") { }

    protected override void OnDisable() => ((Character.Mokou)Owner).ResetPassiveRecovery();

    protected override void ApplyEffects()
    {
        for (int i = 0; i < Player.buffType.Length; i++)
        {
            // 只缩短指定减益的剩余时间；buffType 是编号，不能用它计算时长。
            // 留下最后 1 tick，由原版 Buff 更新正常移除。
            if ((Player.buffType[i] == BuffID.Bleeding || Player.buffType[i] == BuffID.Rabies)
                && Player.buffTime[i] > 1)
                Player.buffTime[i] /= 2;
        }
    }
}
