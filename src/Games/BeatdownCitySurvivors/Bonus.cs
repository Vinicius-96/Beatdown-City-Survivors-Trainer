using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;

namespace Trainer.Games.BeatdownCitySurvivors;

/// <summary>
/// The game uses most bonuses as "base × (1 + sum of the bonuses)". These variables change one part of
/// the sum so that the final result, with every upgrade in it, comes out multiplied.
/// </summary>
internal static class Bonus
{
    /// <param name="lowest">Smallest factor, whatever the mods ask for together.</param>
    public static ScaledVariable Summed(int stat, double lowest = 0) => new(Paths.CharacterBonus(stat), (memory, own, factor) =>
        Others(memory, stat) is { } others ? Single(((1 + others + own) * Math.Max(factor, lowest)) - 1 - others) : null);

    /// <summary>The shop asks for its bonus without naming the player, so what belongs to the run does not count.</summary>
    public static ScaledVariable SummedInShop(int stat) => new(Paths.CharacterBonus(stat), (memory, own, factor) =>
        Permanent(memory, stat) is { } others ? Single(((1 + others + own) * factor) - 1 - others) : null);

    /// <summary>A bonus that the game multiplies instead of adding.</summary>
    public static ScaledVariable Multiplied(int stat) => new(Paths.CharacterBonus(stat), (_, own, factor) => Single(own * factor));

    /// <summary>
    /// The speed of time, which the game sets to 1 or, during an ability of Cobra, to 0.5. Twice 0.5 would
    /// look just like the 1 that ends the ability, so what the mod writes is a hair above any value of the game.
    /// </summary>
    public static ScaledVariable TimeScale() => new(Paths.TimeScale, (_, own, factor) => Single(own * factor * 1.0001));

    /// <summary>A bonus that the game subtracts as it is.</summary>
    public static ScaledVariable Flat(int stat) => new(Paths.CharacterBonus(stat), (_, own, amount) => Single(own + amount));

    public static double? Total(IGameMemory memory, int stat) =>
        Others(memory, stat) is { } others && memory.TryRead(Paths.CharacterBonus(stat), out var own) ? others + own : null;

    private static double? Permanent(IGameMemory memory, int stat) =>
        memory.TryRead(Paths.PlayerBonus(stat), out var player) && memory.TryRead(Paths.ShopBonus(stat), out var shop) ? player + shop : null;

    private static double? Others(IGameMemory memory, int stat)
    {
        if (Permanent(memory, stat) is not { } sum || !memory.TryRead(Paths.RunBonus(stat), out var run) || !memory.TryRead(Paths.TemporaryCount, out var count)) return null;
        sum += run;
        for (var i = 0; i < count; i++)
        {
            if (!memory.TryRead(Paths.TemporaryStat(i), out var kind)) return null;
            if (kind != stat) continue;
            if (!memory.TryRead(Paths.TemporaryAmount(i), out var amount)) return null;
            sum += amount;
        }
        return sum;
    }

    /// <summary>The game keeps these numbers with single precision; anything finer would not be read back.</summary>
    internal static double Single(double value) => (float)value;
}
