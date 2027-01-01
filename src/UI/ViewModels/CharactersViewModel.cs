using System.Windows.Input;
using System.Windows.Threading;
using Trainer.Core.ModManagement;
using Trainer.Core.ProcessManagement;

namespace Trainer.UI.ViewModels;

public sealed class CharacterViewModel(Unlockable item) : ObservableObject
{
    private UnlockState _state;

    public string Id => item.Id;
    public string NameKey => item.NameKey;
    public string StateKey => $"Characters.State.{State}";
    public bool CanChoose => State == UnlockState.Locked;
    public UnlockState State
    {
        get => _state;
        set { if (Set(ref _state, value)) { Raise(nameof(StateKey)); Raise(nameof(CanChoose)); } }
    }
}

/// <summary>The panel with every character, where the player chooses one to unlock.</summary>
public sealed class CharactersViewModel : ObservableObject
{
    private readonly ITrainerController _controller;
    private readonly DispatcherTimer _timer;
    private CharacterViewModel? _selected;
    private string? _result;
    private bool _isOpen;

    public CharactersViewModel(ITrainerController controller)
    {
        _controller = controller;
        Items = [.. controller.Unlockables.Select(u => new CharacterViewModel(u))];
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Refresh(); // the game may open, close or unlock one by itself
        OpenCommand = new RelayCommand(_ => IsOpen = true);
        CloseCommand = new RelayCommand(_ => IsOpen = false);
        UnlockCommand = new RelayCommand(_ => Unlock());
    }

    public event Action? Opened;
    public IReadOnlyList<CharacterViewModel> Items { get; }
    public bool HasItems => Items.Count > 0;
    public ICommand OpenCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand UnlockCommand { get; }
    public bool CanUnlock => Selected is { CanChoose: true };

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (!Set(ref _isOpen, value)) return;
            (Selected, _result) = (null, null);
            _timer.IsEnabled = value;
            if (!value) return;
            Refresh();
            Opened?.Invoke();
        }
    }

    public CharacterViewModel? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            if (value is not null) _result = null;
            Raise(nameof(CanUnlock));
            Raise(nameof(MessageKey));
        }
    }

    public string MessageKey => "Characters.Message." + (
        Items.Any(i => i.State == UnlockState.Unknown) ? "Waiting"
        : _result ?? (Items.Any(i => i.CanChoose) ? "Choose" : "None"));

    private void Unlock()
    {
        if (Selected is not { CanChoose: true } chosen) return;
        var result = _controller.Unlock(chosen.Id) ? "Done" : "Failed";
        Selected = null;
        _result = result;
        Refresh();
    }

    private void Refresh()
    {
        foreach (var (item, state) in Items.Zip(_controller.ReadUnlocks(), (item, state) => (item, state))) item.State = state;
        if (Selected is { CanChoose: false }) Selected = null;
        Raise(nameof(CanUnlock));
        Raise(nameof(MessageKey));
    }
}
