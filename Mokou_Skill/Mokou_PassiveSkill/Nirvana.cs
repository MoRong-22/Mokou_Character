using CharacterRely.Content.SkillSystem;

namespace Mokou_Character.Skill.Mokou_PassiveSkill;

public class Nirvana : PassiveSkill
{
    /// <summary>致命伤触发重生后，按游戏更新帧计时；60 tick 为 1 秒。</summary>
    internal const int CooldownMinutes = 5;
    internal const int CooldownTicks = CooldownMinutes * 60 * 60;
    public Nirvana() : base(
        id: "Nirvana", name: "{$Mods.Mokou_Character.Passives.Rebirth.Name}",
        description: "{$Mods.Mokou_Character.Passives.Rebirth.Description}") { }
}
