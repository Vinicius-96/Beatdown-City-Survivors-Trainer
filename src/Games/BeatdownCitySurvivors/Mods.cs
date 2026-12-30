using Trainer.Core.Hotkeys;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;

namespace Trainer.Games.BeatdownCitySurvivors;

public static class Mods
{
    public const string Character = "Category.Character", Items = "Category.Items";

    /// <summary>
    /// What is left at the end of a run becomes permanent money, so these stay small: 999 of money
    /// and 10 tokens, worth 100 each.
    /// </summary>
    public const double Money = 999, Tokens = 10;
    public const double Rerolls = 9;

    /// <summary>Above the health of any boss, yet small enough for the statistics of the game to hold.</summary>
    public const double OneHit = 10_000;

    /// <summary>Weapons at this share of their waiting time fire several times per second.</summary>
    public const double ShortestReload = 0.05;

    /// <summary>More bleeding than the game ever deals.</summary>
    private const double AnyBleeding = 100_000;

    /// <summary>Enough for what still hurts an invincible player between two checks.</summary>
    private const double LowestHealth = 10;

    /// <summary>The dearest thing that Farooq sells for tokens.</summary>
    public const double DearestInTokens = 2;

    private static readonly double[] Steps = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    public static IReadOnlyList<Feature> Create()
    {
        // Shared by the mods that change the same thing.
        var weaponDamage = Bonus.Summed(Stat.WeaponDamage);
        var meleeDamage = Bonus.Summed(Stat.MeleeDamage);
        var reload = Bonus.Summed(Stat.WeaponCooldown, ShortestReload);

        return
        [
            new KeepAtLeastFeature(Toggle("InfiniteHealth", Character, HotkeyGesture.Num(1)), Paths.Health, FullHealth),
            new GroupFeature(Toggle("Invincibility", Character, HotkeyGesture.Num(2)), m =>
            [
                new KeepTimerFeature(m, Paths.Invulnerable),
                // Burning, shocks, poison and bleeding do not ask whether the player can be hit.
                new ScaleFeature(m, Bonus.Summed(Stat.FireReceived), 0),
                new ScaleFeature(m, Bonus.Summed(Stat.ShockReceived), 0),
                new ScaleFeature(m, Bonus.Summed(Stat.PoisonReceived), 0),
                new ScaleFeature(m, Bonus.Flat(Stat.BleedReduction), AnyBleeding),
                // Even so, the game takes at least 1 with each burn, shock and dose of poison.
                new KeepFromFallingFeature(m, Paths.Health, LowestHealth, FullHealth),
            ]),
            new GroupFeature(Multiplier("DamageMultiplier", Character, HotkeyGesture.Num(3)), m => [new ScaleFeature(m, weaponDamage), new ScaleFeature(m, meleeDamage)]),
            new GroupFeature(Toggle("OneHitKill", Character, HotkeyGesture.Num(4)), m => [new ScaleFeature(m, weaponDamage, OneHit), new ScaleFeature(m, meleeDamage, OneHit)]),
            new DividingFeature(Multiplier("AttackSpeed", Character, HotkeyGesture.Num(5)), reload),
            new ScaleFeature(Toggle("NoReload", Character, HotkeyGesture.Num(6)), reload, ShortestReload),
            new ScaleFeature(Multiplier("MoveSpeed", Character, HotkeyGesture.Num(7)), Bonus.Multiplied(Stat.MoveSpeed)),
            new ScaleFeature(Toggle("NoDashCooldown", Character, HotkeyGesture.Num(8)), Bonus.Summed(Stat.DashCooldown), ShortestReload),
            new KeepAtLeastFeature(Toggle("AbilityReady", Character, HotkeyGesture.Num(9)), Paths.AbilityCharges, memory => memory.TryRead(Paths.MaxAbilityCharges, out var most) ? most : null),

            new KeepAtLeastFeature(Toggle("InfiniteMoney", Items, HotkeyGesture.Ctrl(1)), Paths.Money, _ => Money),
            new ScaleFeature(Multiplier("MoneyMultiplier", Items, HotkeyGesture.Ctrl(2)), Bonus.Summed(Stat.Coins)),
            new KeepAtLeastFeature(Toggle("InfiniteTokens", Items, HotkeyGesture.Ctrl(3)), Paths.Tokens, _ => Tokens),
            new ScaleFeature(Multiplier("XpMultiplier", Items, HotkeyGesture.Ctrl(4)), Bonus.Summed(Stat.Xp)),
            new ScaleFeature(Multiplier("Luck", Items, HotkeyGesture.Ctrl(5)), Bonus.Summed(Stat.Luck)),
            new GroupFeature(Toggle("InfiniteRerolls", Items, HotkeyGesture.Ctrl(6)), m => [new KeepAtLeastFeature(m, Paths.Rerolls, _ => Rerolls), new KeepAtLeastFeature(m, Paths.Banishes, _ => Rerolls)]),
            new GroupFeature(Toggle("FreeShop", Items, HotkeyGesture.Ctrl(7)), m =>
            [
                new ScaleFeature(m, Bonus.SummedInShop(Stat.ShopPrice), 0),
                // Weapons, combos and survivors have a fixed price in tokens. Only Farooq takes them, so what is taken is given back.
                new KeepFromFallingFeature(m, Paths.Tokens, DearestInTokens, _ => double.PositiveInfinity, emptyIsDown: false),
            ]),
            new ScaleFeature(Multiplier("PickupRange", Items, HotkeyGesture.Ctrl(8)), Bonus.Summed(Stat.PickupRange)),
            new ScaleFeature(Multiplier("GameSpeed", Items, HotkeyGesture.Ctrl(9)), Bonus.TimeScale()),
        ];
    }

    /// <summary>The full health with every upgrade; 0 for a player who is already down, so that nothing is written.</summary>
    private static double? FullHealth(IGameMemory memory) =>
        !memory.TryRead(Paths.Health, out var health) ? null
        : health <= 0 ? double.NegativeInfinity
        : memory.TryRead(Paths.MaxHealthBase, out var most) && Bonus.Total(memory, Stat.MaxHealth) is { } bonus ? Bonus.Single(most * (1 + bonus)) : null;

    private static FeatureMetadata Toggle(string id, string category, HotkeyGesture hotkey) => FeatureMetadata.Toggle(id, category, hotkey);
    private static FeatureMetadata Multiplier(string id, string category, HotkeyGesture hotkey) => FeatureMetadata.Multiplier(id, category, hotkey, Steps);
}

/// <summary>One switch for changes in several places. All of them have to work.</summary>
internal sealed class GroupFeature(FeatureMetadata metadata, Func<FeatureMetadata, Feature[]> parts) : Feature(metadata)
{
    private readonly Feature[] _parts = parts(metadata);

    public override bool Validate(IGameMemory memory) => _parts.All(part => part.Validate(memory));

    public override bool Apply(IGameMemory memory)
    {
        var all = true;
        foreach (var part in _parts)
        {
            part.Value = Value;
            all &= part.Apply(memory);
        }
        return all;
    }

    public override void Revert(IGameMemory memory) { foreach (var part in _parts) part.Revert(memory); }
    public override void Forget() { foreach (var part in _parts) part.Forget(); }
}

/// <summary>Makes a waiting time N times shorter.</summary>
internal sealed class DividingFeature(FeatureMetadata metadata, ScaledVariable variable) : Feature(metadata)
{
    public override bool Validate(IGameMemory memory) => variable.Exists(memory);
    public override bool Apply(IGameMemory memory) => variable.Apply(memory, Metadata.Id, 1 / Value);
    public override void Revert(IGameMemory memory) => variable.Remove(memory, Metadata.Id);
    public override void Forget() => variable.Forget();
}

/// <summary>Keeps a countdown of the game from ending. Dashing and reviving start it again with a short time.</summary>
internal sealed class KeepTimerFeature(FeatureMetadata metadata, string path) : Feature(metadata)
{
    internal const double Stopped = -1, Long = 3600; // seconds
    private bool _held;

    public override bool Validate(IGameMemory memory) => memory.TryRead(path, out _);

    public override bool Apply(IGameMemory memory)
    {
        if (!memory.TryRead(path, out var left)) return false;
        if (left > Long / 2) return true;
        if (!memory.TryHold(path, Long, Stopped, spent: true)) return false;
        _held = true;
        return memory.TryRead(path, out left) && left > Long / 2;
    }

    public override void Revert(IGameMemory memory)
    {
        if (_held) Insist(() => memory.TryRelease(path, Stopped));
        _held = false;
    }

    public override void Forget() => _held = false;
}

/// <summary>Gives back what a value loses, without raising it: from the moment the mod is on, it can only grow.</summary>
/// <param name="most">What fits: a value that the game lets go above it is not kept there.</param>
/// <param name="lowest">A smaller value is raised to this one.</param>
/// <param name="emptyIsDown">Zero or less means a player who is down, and stays.</param>
internal sealed class KeepFromFallingFeature(FeatureMetadata metadata, string path, double lowest, Func<IGameMemory, double?> most, bool emptyIsDown = true) : Feature(metadata)
{
    private double? _highest;

    public override bool Validate(IGameMemory memory) => memory.TryRead(path, out _);

    public override bool Apply(IGameMemory memory)
    {
        if (!memory.TryRead(path, out var current)) return false;
        if (emptyIsDown && current <= 0) { _highest = null; return true; }
        if (most(memory) is not { } full) return false;
        var floor = Math.Min(Math.Max(_highest ?? current, lowest), full);
        _highest = Math.Max(floor, current);
        return current >= floor || (memory.TryWrite(path, floor) && memory.TryRead(path, out current) && current >= floor);
    }

    public override void Revert(IGameMemory memory) => _highest = null;
    public override void Forget() => _highest = null;
}
