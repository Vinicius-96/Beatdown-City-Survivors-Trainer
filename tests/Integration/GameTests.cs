using Trainer.Core.GameDetection;
using Trainer.Core.Logging;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Games.BeatdownCitySurvivors;
using Trainer.Native.Interop;
using Xunit.Abstractions;

namespace Trainer.Tests.Integration;

/// <summary>Needs the real game open; skipped, never passed, without it. Only reads.</summary>
public sealed class GameFactAttribute : FactAttribute
{
    public GameFactAttribute()
    {
        if (Game.Find() is null) Skip = "The game is closed";
    }
}

/// <summary>
/// Changes the real game for a second per mod. Only with the permission of the owner (TRAINER_WRITE_TESTS=1),
/// in a normal run and with the trainer closed.
/// </summary>
public sealed class WritingFactAttribute : FactAttribute
{
    public WritingFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("TRAINER_WRITE_TESTS") != "1") Skip = "Not authorized: TRAINER_WRITE_TESTS is not set";
        else if (Mutex.TryOpenExisting(RestoreGuard.MutexName(Program.Id), out _)) Skip = "The trainer is open";
        else if (Game.Find() is not { } game) Skip = "The game is closed";
        else
        {
            using var memory = new NativeGameMemoryFactory().Open(game.ProcessId);
            if (new RunGuard().Check(memory) != GuardResult.Ready) Skip = "No run is on";
        }
    }
}

internal static class Game
{
    public static DetectedGame? Find() => Program.Definition.CreateDetector().Find();
}

public sealed class GameTests(ITestOutputHelper output)
{
    private static readonly int[] Stats = [Stat.WeaponDamage, Stat.MeleeDamage, Stat.MaxHealth, Stat.WeaponCooldown, Stat.PickupRange, Stat.Luck, Stat.Coins, Stat.Xp,
        Stat.FireReceived, Stat.ShockReceived, Stat.PoisonReceived, Stat.DashCooldown, Stat.ShopPrice, Stat.MoveSpeed, Stat.BleedReduction];

    private static readonly string[] Everything =
    [
        Paths.GameState, Paths.Rerolls, Paths.Banishes, Paths.TimeScale, Paths.Health, Paths.MaxHealthBase, Paths.Money, Paths.Tokens,
        Paths.AbilityCharges, Paths.MaxAbilityCharges, Paths.Invulnerable, Paths.TemporaryCount,
        .. Stats.SelectMany(stat => new[] { Paths.RunBonus(stat), Paths.PlayerBonus(stat), Paths.ShopBonus(stat), Paths.CharacterBonus(stat) }),
    ];

    [GameFact]
    public void Every_character_of_the_list_is_known_by_the_game()
    {
        using var memory = new NativeGameMemoryFactory().Open(Game.Find()!.ProcessId);
        foreach (var character in Characters.All)
        {
            var state = character.Read(memory);
            output.WriteLine($"{character.Id}: {state}");
            Assert.NotEqual(UnlockState.Unknown, state);
        }
    }

    [GameFact]
    public void The_installed_game_is_the_version_that_was_checked()
    {
        var game = Game.Find()!;
        using var memory = new NativeGameMemoryFactory().Open(game.ProcessId);
        Assert.NotNull(Program.Catalog.Match(game, memory.Image));
        var installed = InstalledPackage.Find(Program.PackageFamily);
        Assert.Equal(game.PackageVersion, installed!.Version);
        Assert.True(File.Exists(Path.Combine(installed.Folder, Program.Definition.CoverFile)));
    }

    [GameFact]
    public void Every_value_is_found_by_name()
    {
        using var memory = new NativeGameMemoryFactory().Open(Game.Find()!.ProcessId);
        foreach (var path in Everything) Assert.True(memory.TryRead(path, out _), path);
        Assert.False(memory.TryRead("GameManager.Instance.doesNotExist", out _));
    }

    [WritingFact]
    public void Every_mod_works_for_a_second_and_leaves_nothing_behind()
    {
        using var memory = new NativeGameMemoryFactory().Open(Game.Find()!.ProcessId);
        var log = new Lines(output);
        using var mods = new FeatureManager(Mods.Create(), new RunGuard(), log);
        mods.Attach(memory);
        string[] temporary = [Paths.TimeScale, .. Stats.Select(Paths.CharacterBonus)];
        List<string> problems = [];
        foreach (var mod in mods.Features)
        {
            var before = temporary.ToDictionary(path => path, path => Read(memory, path));
            var on = mod.Metadata.Type == FeatureType.Multiplier ? mods.SetValue(mod.Metadata.Id, 3) : mods.Enable(mod.Metadata.Id);
            for (var i = 0; i < 30; i++) { Thread.Sleep(33); mods.Tick(); }
            if (!on || !mod.IsEnabled) problems.Add($"{mod.Metadata.Id} did not stay on");
            var changed = string.Join(", ", temporary.Where(p => before[p] != Read(memory, p)).Select(p => $"{p}: {before[p]} -> {Read(memory, p)}"));
            mods.Disable(mod.Metadata.Id);
            var left = temporary.Where(p => before[p] != Read(memory, p)).ToList();
            output.WriteLine($"{mod.Metadata.Id}: {(on ? "on" : "refused")}; {changed}{(left.Count > 0 ? "; LEFT " + string.Join(", ", left) : "")}");
            problems.AddRange(left.Select(p => $"{mod.Metadata.Id} left {p}"));
        }
        if (Read(memory, Paths.Invulnerable) > 60) problems.Add("still invincible");
        Assert.Empty(problems);
    }

    private static double Read(IGameMemory memory, string path) => memory.TryReadSteady(path, out var value) ? value : double.NaN;

    private sealed class Lines(ITestOutputHelper output) : ILog
    {
        public void Write(LogLevel level, string source, string message, Exception? error = null) => output.WriteLine($"  {level} {message} {error?.Message}");
    }
}
