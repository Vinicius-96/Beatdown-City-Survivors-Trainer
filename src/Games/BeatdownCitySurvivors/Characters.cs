using Trainer.Core.ModManagement;

namespace Trainer.Games.BeatdownCitySurvivors;

/// <summary>
/// Every playable character, in the order of the game. Each one is the reward of a mission, whose state is
/// MissionTracker.UnlockState: 0 locked, 1 ready to unlock, 2 unlocked and 3 unlocked and already seen.
/// From 1 on, the game lets the player choose the character. It loads the states once, when it starts, and
/// saves them when a menu of the base is closed and when a run is cashed out.
/// </summary>
internal static class Characters
{
    public static IReadOnlyList<Unlockable> All { get; } =
    [
        FromStart("Lisa"), FromStart("Brad"), FromStart("Bruce"), Mission("Julie"), Mission("Cat1"), Mission("Shibuya"),
        Mission("Heather"), Mission("Abbey"), Mission("Gene"), Mission("Farooq"), Mission("Cobra"),
        Mission("Aisha"), Mission("Antonio"), Mission("Rhonda"), Mission("Wendy"), Mission("Ox"), Mission("Rhea"),
        Mission("Cat2"), Mission("Cat3"), Mission("Cat4"), Mission("Cat5"), Mission("Elucid"), Mission("BillyWoods"), Mission("Jimmy"),
        Mission("Cavalier"), Mission("Sharif"), Mission("PremRock"), Mission("Castro"), Mission("Kenny"), Mission("Jeff"), Mission("Skech"), Mission("KTheI"), Mission("Seven"),
        Mission("Mike"), Mission("Doseone"),
    ];

    private static Unlockable FromStart(string id) => new(id, null, 0, 2, 3);
    private static Unlockable Mission(string id) => new(id, Paths.CharacterMission(id), 0, 2, 3);
}
