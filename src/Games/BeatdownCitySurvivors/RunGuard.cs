using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;

namespace Trainer.Games.BeatdownCitySurvivors;

/// <summary>Mods only work in a run. The game has no ranking, no daily or online mode and no mark for modified runs.</summary>
public sealed class RunGuard : ISessionGuard
{
    /// <summary>GameManager.GameState: playing, in a menu of the run (level up, shop) and paused.</summary>
    private static readonly double[] InRun = [6, 7, 8];

    public GuardResult Check(IGameMemory memory) =>
        memory.TryRead(Paths.GameState, out var state) && InRun.Contains(state) && memory.TryRead(Paths.Health, out _)
            ? GuardResult.Ready : GuardResult.NoActiveRun;

    public bool MarkModified(IGameMemory memory) => true;
}
