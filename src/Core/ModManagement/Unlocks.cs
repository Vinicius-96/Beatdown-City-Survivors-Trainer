using Trainer.Core.ProcessManagement;

namespace Trainer.Core.ModManagement;

/// <summary><see cref="Unknown"/>: no game, or it has not loaded the progress yet.</summary>
public enum UnlockState { Unknown, Locked, Unlocked }

/// <summary>
/// Something that the game keeps in the progress of the player, such as a character. Unlike a mod it is not
/// undone: the game saves it by itself.
/// </summary>
/// <param name="Path">Where the game keeps its state; null if it is unlocked from the start.</param>
public sealed record Unlockable(string Id, string? Path, double Locked, double Unlocked, double MostUnlocked)
{
    public string NameKey => $"Unlock.{Id}";

    public UnlockState Read(IGameMemory? memory)
    {
        if (memory is null) return UnlockState.Unknown;
        if (Path is null) return UnlockState.Unlocked;
        if (!memory.TryRead(Path, out var value)) return UnlockState.Unknown;
        return value == Locked ? UnlockState.Locked : value > Locked && value <= MostUnlocked ? UnlockState.Unlocked : UnlockState.Unknown;
    }

    /// <summary>Writes only over the exact value of something locked, and checks the result.</summary>
    public bool Unlock(IGameMemory memory) =>
        Path is not null && Read(memory) == UnlockState.Locked
        && memory.TryWrite(Path, Unlocked) && Read(memory) == UnlockState.Unlocked;
}
