using Trainer.Core.Logging;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Games.BeatdownCitySurvivors;

namespace Trainer.Tests.Unit;

/// <summary>The values of a run and the formulas that the game applies to them.</summary>
internal sealed class FakeGame : GameMemory, IGameMemoryFactory
{
    public static readonly ImageIdentity Known = new(0x6A598945, 0x47A0000);
    private readonly object _gate = new();
    private readonly Dictionary<string, double> _values = [];
    private readonly HashSet<string> _whole = [Paths.GameState, Paths.Money, Paths.Tokens, Paths.Rerolls, Paths.Banishes, Paths.AbilityCharges, Paths.MaxAbilityCharges, Paths.TemporaryCount];

    public FakeGame()
    {
        this[Paths.GameState] = 6;
        this[Paths.Rerolls] = this[Paths.Banishes] = 3;
        this[Paths.TimeScale] = 1;
        this[Paths.Health] = 100;
        this[Paths.MaxHealthBase] = 110;
        this[Paths.Money] = 25;
        this[Paths.Tokens] = 4;
        this[Paths.AbilityCharges] = 0;
        this[Paths.MaxAbilityCharges] = 2;
        this[Paths.Invulnerable] = -1;
        this[Paths.TemporaryCount] = 0;
        for (var stat = 0; stat < 120; stat++)
            foreach (var path in Tables(stat)) this[path] = stat == Stat.MoveSpeed ? 1 : 0;
        // As seen in the real game.
        foreach (var stat in new[] { Stat.WeaponDamage, Stat.MeleeDamage, Stat.PickupRange, Stat.Luck, Stat.Coins }) this[Paths.PlayerBonus(stat)] = 0.2;
        this[Paths.PlayerBonus(Stat.MaxHealth)] = 0.4;
        this[Paths.PlayerBonus(Stat.WeaponCooldown)] = -0.06;
        this[Paths.PlayerBonus(Stat.Xp)] = 0.08;
        this[Paths.ShopBonus(Stat.ShopPrice)] = -0.2;
        this[Paths.CharacterBonus(3)] = 10;
        foreach (var character in Characters.All) if (character.Path is { } path) this[path] = 2;
    }

    public bool Alive { get; set; } = true;
    public override bool IsAlive => Alive;
    public override ImageIdentity Image { get; } = Known;
    public int Writes { get; private set; }
    public int Opened { get; private set; }

    /// <summary>Asked before each access; true makes it fail.</summary>
    public Func<string, bool> Unreadable { get; set; } = _ => false;
    public Func<string, bool> Unwritable { get; set; } = _ => false;

    /// <summary>What the game itself does with a value; it keeps whole numbers or single precision.</summary>
    public double this[string path]
    {
        get { lock (_gate) return _values[path]; }
        set { lock (_gate) _values[path] = _whole.Contains(path) || path.EndsWith(".stat") || path.EndsWith(".state") ? Math.Truncate(value) : (float)value; }
    }

    public Dictionary<string, double> Snapshot() { lock (_gate) return new(_values); }

    public override bool TryRead(string path, out double value)
    {
        value = 0;
        path = path.TrimStart('~');
        lock (_gate) return !Unreadable(path) && _values.TryGetValue(path, out value);
    }

    public override bool TryWrite(string path, double value)
    {
        path = path.TrimStart('~');
        lock (_gate)
        {
            if (Unreadable(path) || Unwritable(path) || !_values.ContainsKey(path)) return false;
            if (path.EndsWith(".stat") || path == Paths.GameState) throw new InvalidOperationException("The game's own types are only read");
            this[path] = value;
            Writes++;
            return true;
        }
    }

    public IGameMemory Open(int processId) { Opened++; return this; }
    public override void Dispose() { }

    public static string[] Tables(int stat) => [Paths.RunBonus(stat), Paths.PlayerBonus(stat), Paths.ShopBonus(stat), Paths.CharacterBonus(stat)];

    /// <summary>UpgradeManager.Get.</summary>
    public double Bonus(int stat, bool player = true)
    {
        var tables = Tables(stat).Skip(player ? 0 : 1).Select(path => (float)this[path]);
        if (stat == Stat.MoveSpeed) return tables.Aggregate(1f, (a, b) => a * b);
        var sum = tables.Aggregate(0f, (a, b) => a + b);
        for (var i = 0; player && i < this[Paths.TemporaryCount]; i++)
            if (this[Paths.TemporaryStat(i)] == stat) sum += (float)this[Paths.TemporaryAmount(i)];
        return sum;
    }

    public double Factor(int stat, bool player = true) => 1 + Bonus(stat, player);

    public void AddTemporary(int stat, double amount)
    {
        var index = (int)this[Paths.TemporaryCount];
        this[Paths.TemporaryStat(index)] = stat;
        this[Paths.TemporaryAmount(index)] = amount;
        this[Paths.TemporaryCount] = index + 1;
    }
}

internal sealed class ListLog : ILog
{
    private readonly List<string> _lines = [];
    public string[] Lines { get { lock (_lines) return [.. _lines]; } }
    public void Write(LogLevel level, string source, string message, Exception? error = null) { lock (_lines) _lines.Add($"{level} {source} {message} {error}"); }
}

internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "trainer-" + Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose() => Directory.Delete(Path, true);
}

internal static class Close
{
    /// <summary>The game keeps single precision, so results are compared with that in mind.</summary>
    public static void To(double expected, double actual) => Assert.True(Math.Abs(expected - actual) <= 2e-4 * Math.Max(1, Math.Abs(expected)), $"expected {expected}, got {actual}");
}
