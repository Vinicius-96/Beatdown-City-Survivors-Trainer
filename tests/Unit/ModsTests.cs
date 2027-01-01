using System.Xml.Linq;
using Trainer.Core.Hotkeys;
using Trainer.Core.ModManagement;
using Trainer.Games.BeatdownCitySurvivors;

namespace Trainer.Tests.Unit;

public sealed class ModsTests : IDisposable
{
    private static readonly string[] Granting = ["InfiniteHealth", "AbilityReady", "InfiniteMoney", "InfiniteTokens", "InfiniteRerolls"];
    private readonly FakeGame _game = new();
    private readonly ListLog _log = new();
    private readonly FeatureManager _mods;

    public ModsTests()
    {
        _mods = new FeatureManager(Mods.Create(), new RunGuard(), _log);
        _mods.Attach(_game);
    }

    public void Dispose() => _mods.Dispose();

    public static TheoryData<string> All => [.. Mods.Create().Select(f => f.Metadata.Id)];

    private double Value(string id) => _mods.Features.Single(f => f.Metadata.Id == id).Value;
    private bool IsOn(string id) => _mods.Features.Single(f => f.Metadata.Id == id).IsEnabled;

    [Fact]
    public void Offers_nine_mods_per_card_all_off()
    {
        Assert.Equal([9, 9], _mods.Features.GroupBy(f => f.Metadata.Category).Select(g => g.Count()));
        Assert.Equal(Enumerable.Range(1, 9).Select(HotkeyGesture.Num).Concat(Enumerable.Range(1, 9).Select(HotkeyGesture.Ctrl)), _mods.Features.Select(f => f.Metadata.Hotkey));
        Assert.All(_mods.Features, f => Assert.False(f.IsEnabled));
        Assert.All(_mods.Features.Where(f => f.Metadata.Type == FeatureType.Multiplier), f => Assert.Equal(Enumerable.Range(1, 10).Select(n => (double)n), f.Metadata.Values));
        Assert.Equal(0, _game.Writes);
    }

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("en-US")]
    public void Has_every_text_in_both_languages(string language)
    {
        var folder = Path.Combine(Root.Folder, "src", "Games", "BeatdownCitySurvivors", "Localization");
        var keys = XDocument.Load(Path.Combine(folder, $"Strings.{language}.xaml")).Root!.Elements()
            .Where(e => e.Value.Trim().Length > 0).Select(e => e.Attributes().Single(a => a.Name.LocalName == "Key").Value).ToList();
        var needed = _mods.Features.SelectMany(f => new[] { f.Metadata.NameKey, f.Metadata.SummaryKey, f.Metadata.DescriptionKey }).Concat(Characters.All.Select(c => c.NameKey)).Concat(_mods.Features.Select(f => f.Metadata.Category).Distinct());
        Assert.Equal(needed.OrderBy(k => k, StringComparer.Ordinal), keys.OrderBy(k => k, StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Turning_a_mod_off_brings_back_every_value(string id)
    {
        var before = _game.Snapshot();
        Assert.True(_mods.Enable(id));
        Assert.True(IsOn(id));
        Assert.NotEqual(before, _game.Snapshot());
        for (var i = 0; i < 20; i++) _mods.Tick();
        var writes = _game.Writes;
        for (var i = 0; i < 20; i++) _mods.Tick();
        Assert.Equal(writes, _game.Writes); // nothing left to change, nothing written
        _mods.Disable(id);
        if (!Granting.Contains(id)) Assert.Equal(before, _game.Snapshot());
    }

    [Theory]
    [InlineData("DamageMultiplier", Stat.WeaponDamage)]
    [InlineData("DamageMultiplier", Stat.MeleeDamage)]
    [InlineData("MoneyMultiplier", Stat.Coins)]
    [InlineData("XpMultiplier", Stat.Xp)]
    [InlineData("Luck", Stat.Luck)]
    [InlineData("PickupRange", Stat.PickupRange)]
    public void Multipliers_multiply_the_result_of_the_game(string id, int stat)
    {
        _game[Paths.RunBonus(stat)] = 0.3;
        _game.AddTemporary(stat, 0.25);
        _game.AddTemporary(Stat.MaxHealth, 0.5); // belongs to something else
        var before = _game.Factor(stat);
        foreach (var times in new[] { 2, 10, 5 })
        {
            Assert.True(_mods.SetValue(id, times));
            Close.To(before * times, _game.Factor(stat));
        }
        Assert.True(_mods.SetValue(id, 1));
        Assert.Equal(before, _game.Factor(stat));
        Assert.False(IsOn(id));
    }

    [Fact]
    public void An_upgrade_taken_with_the_mod_on_keeps_counting()
    {
        _mods.SetValue("DamageMultiplier", 3);
        _game[Paths.RunBonus(Stat.WeaponDamage)] = 0.5;
        _game.AddTemporary(Stat.WeaponDamage, 0.1);
        _mods.Tick();
        Close.To(3 * (1 + 0.2 + 0.5 + 0.1), _game.Factor(Stat.WeaponDamage));
        _game[Paths.TemporaryCount] = 0; // the temporary bonus ends
        _mods.Tick();
        Close.To(3 * 1.7, _game.Factor(Stat.WeaponDamage));
        _mods.Disable("DamageMultiplier");
        Close.To(1.7, _game.Factor(Stat.WeaponDamage));
        Assert.Equal(0, _game[Paths.CharacterBonus(Stat.WeaponDamage)]);
    }

    [Fact]
    public void Damage_and_one_hit_share_the_same_values()
    {
        _mods.SetValue("DamageMultiplier", 5);
        _mods.Enable("OneHitKill");
        Close.To(1.2 * 5 * Mods.OneHit, _game.Factor(Stat.WeaponDamage));
        Close.To(1.2 * 5 * Mods.OneHit, _game.Factor(Stat.MeleeDamage));
        _mods.Disable("DamageMultiplier");
        Close.To(1.2 * Mods.OneHit, _game.Factor(Stat.WeaponDamage));
        _mods.Disable("OneHitKill");
        Close.To(1.2, _game.Factor(Stat.WeaponDamage));
    }

    [Fact]
    public void Attack_speed_and_no_reload_never_go_below_the_shortest_reload()
    {
        _mods.SetValue("AttackSpeed", 4);
        Close.To(0.94 / 4, _game.Factor(Stat.WeaponCooldown));
        _mods.Enable("NoReload");
        Close.To(0.94 * Mods.ShortestReload, _game.Factor(Stat.WeaponCooldown));
        _mods.Disable("NoReload");
        Close.To(0.94 / 4, _game.Factor(Stat.WeaponCooldown));
        _mods.Disable("AttackSpeed");
        Close.To(0.94, _game.Factor(Stat.WeaponCooldown));
        Assert.True(_game.Factor(Stat.WeaponCooldown) > 0);
    }

    [Fact]
    public void Movement_speed_uses_the_bonus_that_the_game_multiplies()
    {
        _game[Paths.CharacterBonus(Stat.MoveSpeed)] = 1.1;
        _mods.SetValue("MoveSpeed", 3);
        Close.To(3.3, _game.Bonus(Stat.MoveSpeed));
        _mods.Disable("MoveSpeed");
        Assert.Equal((double)1.1f, _game[Paths.CharacterBonus(Stat.MoveSpeed)]);
    }

    [Fact]
    public void The_shop_is_free_whatever_the_run_adds()
    {
        _game[Paths.RunBonus(Stat.ShopPrice)] = 0.7; // the shop does not look at it
        Close.To(0.8, _game.Factor(Stat.ShopPrice, player: false));
        _mods.Enable("FreeShop");
        Assert.Equal(0, 1000 * _game.Factor(Stat.ShopPrice, player: false), 3);
        _mods.Disable("FreeShop");
        Close.To(0.8, _game.Factor(Stat.ShopPrice, player: false));
    }

    /// <summary>Seen in the real game: weapons at the shop cost tokens, which no bonus makes cheaper.</summary>
    [Fact]
    public void The_shop_gives_back_the_tokens_it_takes()
    {
        _game[Paths.Tokens] = 0;
        _mods.Enable("FreeShop");
        Assert.Equal(2, _game[Paths.Tokens]); // the dearest item costs 2, and there were none
        _game[Paths.Tokens] -= 2;
        _mods.Tick();
        Assert.Equal(2, _game[Paths.Tokens]);

        _game[Paths.Tokens] += 3; // found in the run
        _mods.Tick();
        _game[Paths.Tokens] -= 1;
        _mods.Tick();
        Assert.Equal(5, _game[Paths.Tokens]);

        _mods.Disable("FreeShop");
        _game[Paths.Tokens] -= 1;
        _mods.Tick();
        Assert.Equal(4, _game[Paths.Tokens]);
        _mods.Enable("FreeShop"); // what was spent meanwhile is not given back
        Assert.Equal(4, _game[Paths.Tokens]);
    }

    [Fact]
    public void Invincibility_covers_hits_and_what_burns_poisons_and_bleeds()
    {
        _game[Paths.RunBonus(Stat.FireReceived)] = 0.5;
        _mods.Enable("Invincibility");
        Assert.True(_game[Paths.Invulnerable] > 1000);
        foreach (var stat in new[] { Stat.FireReceived, Stat.ShockReceived, Stat.PoisonReceived }) Close.To(0, _game.Factor(stat));
        Assert.True(_game.Bonus(Stat.BleedReduction) > 1000);

        _game[Paths.Invulnerable] = 0.2; // a dash starts the countdown again
        _mods.Tick();
        Assert.True(_game[Paths.Invulnerable] > 1000);
        _game[Paths.Invulnerable] -= 5;  // and the game keeps counting
        var writes = _game.Writes;
        _mods.Tick();
        Assert.Equal(writes, _game.Writes);

        _mods.Disable("Invincibility");
        Assert.Equal(-1, _game[Paths.Invulnerable]);
        Close.To(1.5, _game.Factor(Stat.FireReceived));
        Assert.Equal(0, _game.Bonus(Stat.BleedReduction));
    }

    [Fact]
    public void Invincibility_gives_back_the_point_that_poison_always_takes()
    {
        _mods.Enable("Invincibility");
        _game[Paths.Health] = 99; // from 100
        _mods.Tick();
        Assert.Equal(100, _game[Paths.Health]);
        _game[Paths.Health] = 120; // healed by an item
        _mods.Tick();
        Assert.Equal(120, _game[Paths.Health]);
        _game[Paths.Health] = 0; // down for another reason
        _mods.Tick();
        Assert.Equal(0, _game[Paths.Health]);
        _game[Paths.Health] = 2; // back, almost without health
        _mods.Tick();
        Assert.Equal(10, _game[Paths.Health]);
        _mods.Disable("Invincibility");
        _game[Paths.Health] = 5;
        _mods.Tick();
        Assert.Equal(5, _game[Paths.Health]);
    }

    /// <summary>Seen in the real game: an upgrade raised the health above the full one, and it was kept there.</summary>
    [Fact]
    public void Invincibility_does_not_keep_more_health_than_fits()
    {
        _mods.Enable("Invincibility");
        _game[Paths.Health] = 169.4; // 154 fit
        _mods.Tick();
        _game[Paths.Health] = 154;   // the game corrects itself
        var writes = _game.Writes;
        _mods.Tick();
        Assert.Equal(154, _game[Paths.Health]);
        Assert.Equal(writes, _game.Writes);
    }

    /// <summary>Seen in the real game: at 2x, slowed time stayed at half speed after the ability had ended.</summary>
    [Fact]
    public void Doubled_speed_notices_the_end_of_slowed_time()
    {
        _mods.SetValue("GameSpeed", 2);
        _game[Paths.TimeScale] = 0.5; // the ability starts
        _mods.Tick();
        _game[Paths.TimeScale] = 1;   // and ends
        _mods.Tick();
        Close.To(2, _game[Paths.TimeScale]);
        _mods.Disable("GameSpeed");
        Assert.Equal(1, _game[Paths.TimeScale]);
    }

    [Fact]
    public void Infinite_health_fills_up_to_the_health_with_every_upgrade()
    {
        _mods.Enable("InfiniteHealth");
        Close.To(154, _game[Paths.Health]);
        _game[Paths.Health] = 3;
        _game[Paths.RunBonus(Stat.MaxHealth)] = 0.6;
        _mods.Tick();
        Close.To(220, _game[Paths.Health]);
    }

    [Fact]
    public void Infinite_health_does_not_touch_a_player_who_is_down()
    {
        _mods.Enable("InfiniteHealth");
        foreach (var down in new[] { 0.0, -12 })
        {
            _game[Paths.Health] = down;
            for (var i = 0; i < 30; i++) _mods.Tick();
            Assert.Equal(down, _game[Paths.Health]);
        }
        Assert.True(IsOn("InfiniteHealth")); // ready for a revival
        _game[Paths.Health] = 50;
        _mods.Tick();
        Close.To(154, _game[Paths.Health]);
    }

    [Theory]
    [InlineData("InfiniteMoney", Paths.Money, 999)]
    [InlineData("InfiniteTokens", Paths.Tokens, 10)]
    [InlineData("InfiniteRerolls", Paths.Rerolls, 9)]
    [InlineData("InfiniteRerolls", Paths.Banishes, 9)]
    [InlineData("AbilityReady", Paths.AbilityCharges, 2)]
    public void Resources_only_go_up_to_their_floor(string id, string path, double floor)
    {
        _mods.Enable(id);
        Assert.Equal(floor, _game[path]);
        _game[path] = floor + 500; // earned by playing
        _mods.Tick();
        Assert.Equal(floor + 500, _game[path]);
        _game[path] = floor - 1;
        _mods.Tick();
        Assert.Equal(floor, _game[path]);
        _mods.Disable(id);
        Assert.Equal(floor, _game[path]);
    }

    [Fact]
    public void Game_speed_follows_the_ability_that_slows_time()
    {
        _mods.SetValue("GameSpeed", 4);
        Close.To(4, _game[Paths.TimeScale]);
        _game[Paths.TimeScale] = 0.5;
        _mods.Tick();
        Close.To(2, _game[Paths.TimeScale]);
        _game[Paths.TimeScale] = 1;
        _mods.Tick();
        Close.To(4, _game[Paths.TimeScale]);
        _mods.Disable("GameSpeed");
        Assert.Equal(1, _game[Paths.TimeScale]);
    }

    [Fact]
    public void Any_order_of_switches_ends_with_the_values_of_the_game()
    {
        var random = new Random(7);
        var ids = _mods.Features.Where(f => !Granting.Contains(f.Metadata.Id)).ToList();
        for (var round = 0; round < 3; round++)
        {
            var before = _game.Snapshot();
            for (var i = 0; i < 60; i++)
            {
                var mod = ids[random.Next(ids.Count)];
                if (mod.Metadata.Type == FeatureType.Multiplier) Assert.True(_mods.SetValue(mod.Metadata.Id, random.Next(1, 11)));
                else _mods.Toggle(mod.Metadata.Id);
                _mods.Tick();
            }
            _mods.ResetAll();
            Assert.Equal(before, _game.Snapshot());
            _game[Paths.RunBonus(Stat.WeaponDamage)] += 0.15; // an upgrade between rounds
        }
    }

    [Theory]
    [InlineData(3)]  // back at the base
    [InlineData(9)]  // game over
    [InlineData(10)] // loading
    public void The_end_of_the_run_turns_everything_off(int state)
    {
        var before = _game.Snapshot();
        foreach (var mod in _mods.Features.Where(f => !Granting.Contains(f.Metadata.Id))) Assert.True(_mods.Enable(mod.Metadata.Id));
        _game[Paths.GameState] = state;
        for (var i = 0; i < 5; i++) _mods.Tick();
        Assert.Equal(0, _mods.ActiveCount);
        Assert.Equal(GuardResult.NoActiveRun, _mods.Readiness);
        before[Paths.GameState] = state;
        Assert.Equal(before, _game.Snapshot());
        Assert.False(_mods.Enable("InfiniteHealth"));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)] // choosing an upgrade
    [InlineData(8)] // paused
    public void Mods_can_be_used_during_the_whole_run(int state)
    {
        _game[Paths.GameState] = state;
        Assert.True(_mods.Enable("DamageMultiplier"));
        Assert.Equal(2, Value("DamageMultiplier")); // the switch starts at 2x
        _mods.Tick();
        Assert.True(IsOn("DamageMultiplier"));
        _mods.Disable("DamageMultiplier");
        Assert.Equal(0, _game[Paths.CharacterBonus(Stat.WeaponDamage)]);
    }

    [Fact]
    public void Nothing_works_without_a_player()
    {
        _game.Unreadable = path => path.StartsWith("PlayerController");
        Assert.All(_mods.Features, f => Assert.False(_mods.Enable(f.Metadata.Id)));
        Assert.Equal(0, _game.Writes);
    }

    [Fact]
    public void A_failed_read_does_not_end_the_run_nor_multiply_twice()
    {
        _mods.SetValue("DamageMultiplier", 10);
        var random = new Random(3);
        for (var i = 0; i < 300; i++)
        {
            _game.Unreadable = i % 3 == 0 ? _ => random.Next(6) == 0 : _ => false;
            _mods.Tick();
        }
        Assert.True(IsOn("DamageMultiplier"));
        Close.To(12, _game.Factor(Stat.WeaponDamage));
        _mods.Disable("DamageMultiplier");
        Close.To(1.2, _game.Factor(Stat.WeaponDamage));
    }

    [Fact]
    public void A_mod_that_the_game_refuses_stays_off_and_the_others_work()
    {
        _game.Unwritable = path => path == Paths.CharacterBonus(Stat.MeleeDamage);
        var before = _game.Snapshot();
        Assert.False(_mods.Enable("DamageMultiplier"));
        Assert.False(IsOn("DamageMultiplier"));
        Assert.Equal(before, _game.Snapshot()); // the half that worked was undone
        Assert.True(_mods.Enable("Luck"));
    }
}

internal static class Root
{
    /// <summary>Folder of the project, found from where the tests run.</summary>
    public static string Folder { get; } = Find();

    private static string Find()
    {
        var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Directory.Build.props"))) folder = folder.Parent ?? throw new DirectoryNotFoundException();
        return folder.FullName;
    }
}
