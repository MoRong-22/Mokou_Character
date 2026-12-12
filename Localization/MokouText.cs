using Terraria.Localization;

namespace Mokou_Character;

internal static class MokouText
{
    internal const string Prefix = "Mods.Mokou_Character.";
    internal static string Get(string key) => Language.GetTextValue(Prefix + key);
    internal static string Format(string key, object value) => Language.GetTextValue(Prefix + key, value);
}
