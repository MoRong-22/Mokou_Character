namespace Mokou_Character.Character;

/// <summary>使用半点单位累计，避免1.5倍回血被整数截断。</summary>
internal static class MokouRecoveryMath
{
    internal const int UnitsPerLife = 120;

    internal static int HealthMultiplierHalves(int life, int maximum)
    {
        if (maximum <= 0 || life <= 0) return 2;
        if ((long)life * 10 <= maximum) return 4;
        return (long)life * 2 < maximum ? 3 : 2;
    }
}
