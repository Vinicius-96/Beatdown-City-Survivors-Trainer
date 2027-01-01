namespace Trainer.Games.BeatdownCitySurvivors;

/// <summary>Where the game keeps each value.</summary>
internal static class Paths
{
    public const string GameState = "GameManager.gameState";
    public const string Rerolls = "GameManager.Instance.rerollsRemaining";
    public const string Banishes = "GameManager.Instance.banishesRemaining";

    /// <summary>The game copies it to the engine in every frame of a run.</summary>
    public const string TimeScale = "CobraPlayerController.timeScaleMod";

    private const string Player = "PlayerController.Instance.";
    public const string Health = Player + "_health";
    public const string MaxHealthBase = Player + "maxHealthBase";
    public const string Money = Player + "_money";
    public const string Tokens = Player + "_upgradeTokens";
    public const string AbilityCharges = Player + "AbilityCharges";
    public const string MaxAbilityCharges = Player + "MaxAbilityCharges";

    /// <summary>Seconds without taking hits; negative when stopped.</summary>
    public const string Invulnerable = Player + "invulnTimer.triggerTimeRemaining";

    public static string CharacterMission(string character) => $"MissionTracker.status.unlock{character}.state";

    public const string TemporaryCount = Player + "tempUpgrades._size";
    public static string TemporaryStat(int index) => $"{Player}tempUpgrades[{index}].stat";
    public static string TemporaryAmount(int index) => $"{Player}tempUpgrades[{index}].amount";

    // The bonuses of the player are the sum of four tables. The first follows the upgrades taken in the run.
    public static string RunBonus(int stat) => $"UpgradeManager.cachedPassiveUpgradeStats[{stat}]";
    public static string PlayerBonus(int stat) => $"UpgradeManager.cachedPlayerPermanentUpgradeStats[{stat}]";
    public static string ShopBonus(int stat) => $"UpgradeManager.cachedFarooqPermanentUpgradeStats[{stat}]";

    /// <summary>Only changes at the base, so it is the one the mods use. It never goes to the save.</summary>
    public static string CharacterBonus(int stat) => $"UpgradeManager.cachedCharacterPermanentUpgradeStats[{stat}]";
}

/// <summary>PassiveUpgradeStat of the game.</summary>
internal static class Stat
{
    public const int WeaponDamage = 2, MaxHealth = 4, WeaponCooldown = 6, PickupRange = 12, Luck = 13, Coins = 14, Xp = 16, MeleeDamage = 17,
        FireReceived = 27, ShockReceived = 29, PoisonReceived = 30, DashCooldown = 63, ShopPrice = 67, MoveSpeed = 109, BleedReduction = 119;
}
