using Mokou_Character.Character;
using Mokou_Character.Skill;
using CharacterSkill = CharacterRely.Content.SkillSystem.Skill;

namespace Mokou_Character.Content.UI;

// 对应 MokouSkillRings 的四行。从技能实例读取强化状态，换槽不改变外观。
internal enum Emblem
{
    Claw, Kick, Phoenix, Strike,
    Rebirth, Talisman, Reflection, Bird,
    Orbit, Vortex, Detonation, Counter,
    Cross, Empty, Shade, Spark
}

internal readonly record struct MokouSpellCardContent(Emblem Icon, int LifeCost = 0)
{
    internal bool Enhanced => Icon is Emblem.Orbit or Emblem.Vortex or Emblem.Detonation or Emblem.Counter or Emblem.Cross;

    internal static MokouSpellCardContent For(CharacterSkill skill) => skill switch
    {
        MokouClawSkill claw => new(claw.IsOrbitReady ? Emblem.Orbit
            : claw.Owner is Mokou m && m.HasCombustionFor(claw) ? Emblem.Cross : Emblem.Claw, MokouClawSkill.LifeCost),
        MokouKafuuKaiseyKickSkill => new(Emblem.Kick, MokouKafuuKaiseyKickSkill.LifeCost),
        MokouPhoenixPossessionSkill phoenix => new(phoenix.ShowOverdriveIcon ? Emblem.Vortex : Emblem.Phoenix,
            MokouPhoenixPossessionSkill.LifeCost),
        MokouSacrificeStrikeSkill => new(Emblem.Strike, MokouSacrificeStrikeSkill.LifeCost),
        MokouResurrectionSkill => new(Emblem.Rebirth),
        MokouIgniteSkill ignite => new(ignite.IsDetonationReady ? Emblem.Detonation : Emblem.Talisman, MokouIgniteSkill.LifeCost),
        MokouSacrificeReflectionSkill guard => new(guard.IsOverdriveReady ? Emblem.Counter : Emblem.Reflection),
        MokouBirdSnipeSkill => new(Emblem.Bird, MokouBirdSnipeSkill.LifeCost),
        _ => new(Emblem.Empty)
    };
}
