using Trainer.Core.Configuration;
using Trainer.Core.GameDetection;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Games.BeatdownCitySurvivors;

namespace Trainer.Tests.Unit;

/// <summary>Every way in which the trainer can end while mods are on.</summary>
public sealed class ClosingTests : IDisposable
{
    private const string Name = "games/Test.restore";
    private static readonly DetectedGame Run = new(42, Program.PackageFamily, new Version(1, 0, 7, 0), "game.exe", 1000);
    private static readonly string[] Temporary = [.. Mods.Create().Select(f => f.Metadata.Id).Except(["InfiniteHealth", "AbilityReady", "InfiniteMoney", "InfiniteTokens", "InfiniteRerolls"])];
    private readonly TemporaryFolder _folder = new();
    private readonly FakeGame _game = new();
    private readonly ListLog _log = new();
    private readonly SettingsStore _store;

    public ClosingTests() => _store = new SettingsStore(_folder.Path, _log);
    public void Dispose() => _folder.Dispose();

    private FeatureManager Trainer(IEnumerable<string> on)
    {
        var mods = new FeatureManager(Mods.Create(), new RunGuard(), _log);
        mods.Attach(new RestoreJournal(_store, Name, _log).Open(_game, Run));
        foreach (var id in on) Assert.True(mods.Enable(id), id);
        return mods;
    }

    [Fact]
    public void Closing_normally_brings_everything_back_and_leaves_no_note()
    {
        var before = _game.Snapshot();
        var trainer = Trainer(Temporary);
        Assert.True(_store.Exists(Name));
        trainer.Dispose();
        Assert.Equal(before, _game.Snapshot());
        Assert.False(_store.Exists(Name));
    }

    [Fact]
    public void Granted_resources_are_never_noted()
    {
        using var trainer = Trainer(["InfiniteHealth", "AbilityReady", "InfiniteMoney", "InfiniteTokens", "InfiniteRerolls"]);
        Assert.False(_store.Exists(Name));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)] // killed while the game is paused
    public void After_a_forced_close_the_next_trainer_brings_everything_back(int state)
    {
        _game[Paths.GameState] = state;
        var before = _game.Snapshot();
        Trainer(Temporary); // killed: nothing runs
        Assert.NotEqual(before, _game.Snapshot());
        using var next = Trainer([]);
        Assert.Equal(before, _game.Snapshot());
        Assert.False(_store.Exists(Name));
    }

    [Fact]
    public void The_guard_brings_everything_back_at_once()
    {
        var before = _game.Snapshot();
        using var guard = new RestoreGuard(_store, Name, _game, _ => Run.StartedAt, _log);
        Trainer(Temporary);
        guard.Watch();
        var writes = _game.Writes;
        guard.Watch();
        Assert.Equal(writes, _game.Writes); // it only reads while the trainer runs
        guard.Finish(() => false);
        Assert.Equal(before, _game.Snapshot());
        Assert.False(_store.Exists(Name));
    }

    [Fact]
    public void The_guard_leaves_the_work_to_a_trainer_that_is_back()
    {
        using var guard = new RestoreGuard(_store, Name, _game, _ => Run.StartedAt, _log);
        Trainer(["Luck"]);
        var on = _game.Snapshot();
        guard.Finish(() => true);
        Assert.Equal(on, _game.Snapshot());
    }

    [Fact]
    public void What_the_game_has_replaced_meanwhile_is_left_alone()
    {
        Trainer(["DamageMultiplier", "GameSpeed"]);
        _game[Paths.TimeScale] = 0.5; // the game slowed time after the trainer was killed
        using var next = Trainer([]);
        Assert.Equal(0.5, _game[Paths.TimeScale]);
        Assert.Equal(0, _game[Paths.CharacterBonus(Stat.WeaponDamage)]);
    }

    [Fact]
    public void Invincibility_ends_even_though_the_game_kept_counting()
    {
        Trainer(["Invincibility"]);
        _game[Paths.Invulnerable] -= 90;
        using var next = Trainer([]);
        Assert.Equal(-1, _game[Paths.Invulnerable]);
    }

    [Fact]
    public void Another_run_of_the_game_is_not_touched()
    {
        Trainer(["Luck"]);
        var values = _game.Snapshot();
        new RestoreJournal(_store, Name, _log).Open(_game, Run with { StartedAt = 2000 });
        Assert.Equal(values, _game.Snapshot());
        Assert.False(_store.Exists(Name));
    }

    [Fact]
    public void A_value_out_of_reach_is_brought_back_when_it_returns()
    {
        var trainer = Trainer(["Invincibility"]);
        _game.Unreadable = path => path == Paths.Invulnerable;
        trainer.Disable("Invincibility");
        Assert.True(_store.Exists(Name));
        _game.Unreadable = _ => false;
        for (var i = 0; i < 3; i++) trainer.Tick();
        Assert.Equal(-1, _game[Paths.Invulnerable]);
        Assert.False(_store.Exists(Name));
        trainer.Dispose();
    }
}
