using Trainer.Core.Configuration;
using Trainer.Core.GameDetection;
using Trainer.Core.Hotkeys;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;
using Trainer.Core.Sounds;
using Trainer.Games.BeatdownCitySurvivors;
using Trainer.Native.Interop;

namespace Trainer.Tests.Unit;

public sealed class SessionTests : IDisposable
{
    private readonly FakeGame _memory = new();
    private readonly ListLog _log = new();
    private readonly Detector _detector = new() { Game = new DetectedGame(42, Program.PackageFamily, new Version(1, 0, 7, 0), "game.exe", 1000) };
    private readonly List<SoundCue> _sounds = [];
    private readonly TrainerSession _session;
    private Func<int, IGameMemory> _open;

    public SessionTests()
    {
        _open = _memory.Open;
        _session = new TrainerSession(_detector, new Factory(id => _open(id)), Program.Catalog, new FeatureManager(Mods.Create(), new RunGuard(), _log), _log,
            TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(2), unlockables: Characters.All);
        _ = new SoundCues(_session, cue => { lock (_sounds) _sounds.Add(cue); });
    }

    public void Dispose() => _session.DisposeAsync().Wait();

    private static void Until(Func<bool> condition) => Assert.True(SpinWait.SpinUntil(condition, 5000));
    private void Connect() { _session.Start(); Until(() => _session is { State: ConnectionState.Connected, Readiness: GuardResult.Ready }); }
    private SoundCue[] Sounds() { lock (_sounds) return [.. _sounds]; }

    [Fact]
    public void Connects_when_the_game_opens_and_waits_again_when_it_closes()
    {
        var game = _detector.Game;
        _detector.Game = null;
        _session.Start();
        Until(() => _session.State == ConnectionState.WaitingForGame);
        _detector.Game = game;
        Until(() => _session.State == ConnectionState.Connected);
        _session.Toggle("Luck");
        _detector.Game = null;
        _memory.Alive = false;
        Until(() => _session.State == ConnectionState.WaitingForGame);
        Assert.Equal(0, _session.ActiveCount);
        _memory.Alive = true;
        _detector.Game = game! with { ProcessId = 43 };
        Until(() => _session.State == ConnectionState.Connected);
        Assert.Equal(0, _session.ActiveCount); // nothing comes back by itself
        Until(() => Sounds().Length == 4);
        Assert.Equal([SoundCue.Connected, SoundCue.ModOn, SoundCue.Disconnected, SoundCue.Connected], Sounds());
    }

    [Fact]
    public void Refuses_an_unknown_version_without_opening_its_memory()
    {
        _detector.Game = _detector.Game! with { PackageVersion = new Version(99, 0, 0, 0) }; // never a real one
        _session.Start();
        Until(() => _session.State == ConnectionState.IncompatibleVersion);
        Assert.Equal(0, _memory.Opened);
    }

    [Fact]
    public void The_version_shown_comes_from_the_open_game_even_when_refused()
    {
        var game = _detector.Game;
        _detector.Game = null;
        _session.Start();
        Until(() => _session.State == ConnectionState.WaitingForGame);
        Assert.Null(_session.GameVersion);
        _detector.Game = game! with { PackageVersion = new Version(99, 0, 0, 0) };
        Until(() => _session.State == ConnectionState.IncompatibleVersion);
        Assert.Equal(new Version(99, 0, 0, 0), _session.GameVersion);
        _detector.Game = null;
        Until(() => _session.GameVersion is null);
        _detector.Game = game;
        Until(() => _session.State == ConnectionState.Connected);
        Assert.Equal(new Version(1, 0, 7, 0), _session.GameVersion);
        _session.Disconnect();
        Assert.Null(_session.GameVersion);
    }

    [Fact]
    public void Any_locked_character_can_be_chosen()
    {
        var missions = Characters.All.Where(c => c.Path is not null).ToList();
        Assert.Equal(32, missions.Count);
        foreach (var character in missions) _memory[character.Path!] = 0;
        Connect();
        Assert.All(missions, c => Assert.True(_session.Unlock(c.Id)));
        Assert.All(_session.ReadUnlocks(), state => Assert.Equal(UnlockState.Unlocked, state));
    }

    private UnlockState State(string id) => _session.ReadUnlocks()[Characters.All.ToList().FindIndex(c => c.Id == id)];

    [Fact]
    public void Unlocks_only_the_chosen_character_and_for_good()
    {
        _memory[Paths.CharacterMission("Doseone")] = _memory[Paths.CharacterMission("Kenny")] = 0;
        Assert.Equal(UnlockState.Unknown, State("Doseone")); // no game yet
        Assert.False(_session.Unlock("Doseone"));
        Connect();
        Assert.Equal((UnlockState.Locked, UnlockState.Locked, UnlockState.Unlocked), (State("Doseone"), State("Kenny"), State("Lisa")));
        var expected = _memory.Snapshot();
        expected[Paths.CharacterMission("Doseone")] = 2; // what the game itself writes
        Assert.True(_session.Unlock("Doseone"));
        Assert.Equal(expected, _memory.Snapshot());
        Assert.False(_session.Unlock("Doseone")); // already done: nothing to write
        _session.ResetAll();
        _session.Disconnect();
        Assert.Equal(expected, _memory.Snapshot());
    }

    [Fact]
    public void Unlocks_every_locked_character_but_never_what_it_does_not_know()
    {
        _memory[Paths.CharacterMission("Cat3")] = 0;
        _memory[Paths.CharacterMission("Kenny")] = 7; // not a state of the game
        Connect();
        var before = _memory.Snapshot();
        Assert.Equal((UnlockState.Locked, UnlockState.Unknown), (State("Cat3"), State("Kenny")));
        Assert.All(new[] { "Kenny", "Lisa", "Jeff", "nobody" }, id => Assert.False(_session.Unlock(id)));
        Assert.Equal(before, _memory.Snapshot());
        before[Paths.CharacterMission("Cat3")] = 2;
        Assert.True(_session.Unlock("Cat3"));
        Assert.Equal(before, _memory.Snapshot());
        _memory[Paths.CharacterMission("Kenny")] = 0;
        _memory.Unwritable = _ => true;
        Assert.False(_session.Unlock("Kenny"));
        Assert.Equal(UnlockState.Locked, State("Kenny"));
    }

    [Fact]
    public void The_list_has_every_character_of_the_game()
    {
        Assert.Equal(35, Characters.All.Select(c => c.Id).Distinct().Count());
        Assert.Equal(["Lisa", "Brad", "Bruce"], Characters.All.Where(c => c.Path is null).Select(c => c.Id));
    }

    [Fact]
    public void Keeps_trying_while_the_game_is_starting()
    {
        var attempts = 0;
        _open = id => ++attempts < 3 ? throw new NotSupportedException() : _memory;
        Connect();
        Assert.Equal(3, attempts);
    }

    [Fact]
    public void Disconnecting_brings_the_values_back_and_waits_for_the_player()
    {
        Connect();
        var before = _memory.Snapshot();
        _session.SetValue("DamageMultiplier", 7);
        _session.Toggle("Invincibility");
        _session.Disconnect();
        Assert.Equal(before, _memory.Snapshot());
        Assert.Equal(ConnectionState.Disconnected, _session.State);
        Thread.Sleep(50);
        Assert.Equal(ConnectionState.Disconnected, _session.State);
        _session.Reconnect();
        Until(() => _session.State == ConnectionState.Connected);
        Assert.Equal(0, _session.ActiveCount);
    }

    [Fact]
    public void Reset_turns_everything_off_with_one_sound_and_stays_connected()
    {
        Connect();
        _session.ResetAll(); // nothing is on: no sound
        _session.Toggle("Luck");
        _session.Toggle("FreeShop");
        _session.ResetAll();
        Assert.Equal(ConnectionState.Connected, _session.State);
        Assert.Equal(0, _session.ActiveCount);
        Until(() => Sounds().Length == 4);
        Assert.Equal([SoundCue.Connected, SoundCue.ModOn, SoundCue.ModOn, SoundCue.Reset], Sounds());
    }

    [Fact]
    public void Unlocking_a_character_has_its_own_sound_and_a_refused_one_has_none()
    {
        _memory[Paths.CharacterMission("Doseone")] = 0;
        _session.Unlock("Doseone"); // no game yet
        Connect();
        _session.Unlock("Doseone");
        _session.Unlock("Doseone"); // already done
        Until(() => Sounds().Length >= 2);
        Thread.Sleep(50);
        Assert.Equal([SoundCue.Connected, SoundCue.CharacterUnlocked], Sounds());
    }

    [Fact]
    public void The_list_of_characters_tells_when_it_opens_and_only_then()
    {
        var characters = new Trainer.UI.ViewModels.CharactersViewModel(_session);
        var opened = 0;
        characters.Opened += () => opened++;
        characters.OpenCommand.Execute(null);
        characters.OpenCommand.Execute(null); // already open
        characters.CloseCommand.Execute(null);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void Knows_the_package_by_its_full_name()
    {
        Assert.Equal((Program.PackageFamily, new Version(1, 0, 7, 0)), PackagedGameDetector.Parse("NuchallengerLLC.203282BAF8B26_1.0.7.0_x64__37yyt105ky0x2"));
        Assert.Null(PackagedGameDetector.Parse("anything"));
    }

    [Fact]
    public void A_hotkey_in_use_does_not_stop_the_others()
    {
        var registrar = new Registrar { Busy = HotkeyGesture.Num(1) };
        using var hotkeys = new HotkeyManager(registrar, _log);
        foreach (var mod in _session.Features) hotkeys.Bind(mod.Metadata.Id, mod.Metadata.Hotkey);
        hotkeys.SetActive(true);
        Assert.Equal(26, registrar.Taken.Count); // 9 numbers, and 9 with Ctrl in both rows, less the busy one
        Assert.Equal(["Num 1"], hotkeys.Conflicts);
        Assert.Equal("Invincibility", hotkeys.Resolve(2));
        hotkeys.SetActive(false);
        Assert.Empty(registrar.Taken);
    }

    [Fact]
    public void The_game_is_chosen_among_the_processes_of_its_package()
    {
        DetectedGame Named(int id, string name) => new(id, "Family", new Version(1, 0), name);
        DetectedGame game = Named(7, "BDC Survivors.exe"), handler = Named(3, "UnityCrashHandler64.exe");
        Assert.Equal(game, PackagedGameDetector.Choose([handler, game], "BDC Survivors.exe"));
        Assert.Equal(game, PackagedGameDetector.Choose([game, handler], "bdc survivors.exe"));
        Assert.Equal(handler, PackagedGameDetector.Choose([handler], "BDC Survivors.exe"));
        Assert.Equal(handler, PackagedGameDetector.Choose([handler, game], null));
        Assert.Null(PackagedGameDetector.Choose([], "BDC Survivors.exe"));
    }

    [Fact]
    public void Ctrl_works_with_both_rows_of_numbers()
    {
        var registrar = new Registrar();
        using var hotkeys = new HotkeyManager(registrar, _log);
        foreach (var mod in _session.Features) hotkeys.Bind(mod.Metadata.Id, mod.Metadata.Hotkey);
        hotkeys.SetActive(true);
        string? Pressed(HotkeyModifiers modifiers, uint key) => registrar.Taken.Where(t => t.Value == (modifiers, key)).Select(t => hotkeys.Resolve(t.Key)).SingleOrDefault();
        foreach (var digit in Enumerable.Range(1, 9))
        {
            var mod = _session.Features[8 + digit].Metadata.Id;
            Assert.Equal(mod, Pressed(HotkeyModifiers.Control, (uint)(0x30 + digit)));
            Assert.Equal(mod, Pressed(HotkeyModifiers.Control, (uint)(0x60 + digit)));
            Assert.Equal(_session.Features[digit - 1].Metadata.Id, Pressed(HotkeyModifiers.None, (uint)(0x60 + digit)));
        }
        hotkeys.SetActive(false);
        Assert.Empty(registrar.Taken);
    }

    [Fact]
    public void A_damaged_settings_file_goes_back_to_the_defaults()
    {
        using var folder = new TemporaryFolder();
        var store = new SettingsStore(folder.Path, _log);
        store.Save("settings", new GlobalSettings { Language = "pt-BR" });
        Assert.Equal("pt-BR", store.Load<GlobalSettings>("settings").Language);
        File.WriteAllText(Path.Combine(folder.Path, "settings.json"), "{\"Language\": \"pt");
        Assert.Null(store.Load<GlobalSettings>("settings").Language);
    }

    [Fact]
    public void The_native_core_travels_inside_and_is_written_again_if_changed()
    {
        var root = Path.Combine(Path.GetTempPath(), "trainer-native-test"); // the loaded file cannot be deleted, so the folder stays
        var original = NativeLibraryFile.Read();
        var path = NativeLibraryFile.PathOf(original, root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path)) File.WriteAllText(path, "something else");
        NativeLibraryFile.Load(root);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Throws<NotSupportedException>(() => new NativeGameMemoryFactory().Open(System.Diagnostics.Process.GetCurrentProcess().Id));
    }

    /// <summary>The trainer ends right after its last sound, so that one must not be cut.</summary>
    [Fact]
    public void The_sound_of_closing_is_played_to_its_end()
    {
        if (waveOutGetNumDevs() == 0) return; // no sound device: nothing to wait for
        using var sounds = new Trainer.UI.Services.SoundPlayerService(new ListLog());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        sounds.PlayToEnd(SoundCue.Disconnected);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0.5, 3);
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern uint waveOutGetNumDevs();

    private sealed class Detector : IGameDetector
    {
        public DetectedGame? Game { get; set; }
        public DetectedGame? Find() => Game;
    }

    private sealed class Factory(Func<int, IGameMemory> open) : IGameMemoryFactory
    {
        public IGameMemory Open(int processId) => open(processId);
    }

    private sealed class Registrar : IHotkeyRegistrar
    {
        public HotkeyGesture Busy { get; set; }
        public Dictionary<int, (HotkeyModifiers, uint)> Taken { get; } = [];
        public bool Register(int id, HotkeyGesture gesture)
        {
            if (gesture == Busy) return false;
            Taken.Add(id, (gesture.Modifiers, gesture.VirtualKey));
            return true;
        }
        public void Unregister(int id) => Taken.Remove(id);
    }
}
