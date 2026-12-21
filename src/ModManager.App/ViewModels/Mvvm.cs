using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace ModManager.App.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        Raise(name);
        return true;
    }
}

/// <summary>A command whose CanExecute is re-asked whenever WPF re-checks commands.</summary>
public sealed class Command : ICommand
{
    private readonly Func<object?, Task> _run;
    private readonly Func<object?, bool>? _canRun;

    public Command(Action run, Func<bool>? canRun = null)
        : this(_ => { run(); return Task.CompletedTask; }, canRun == null ? null : _ => canRun()) { }

    public Command(Func<Task> run, Func<bool>? canRun = null)
        : this(_ => run(), canRun == null ? null : _ => canRun()) { }

    public Command(Func<object?, Task> run, Func<object?, bool>? canRun = null)
    {
        _run = run;
        _canRun = canRun;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canRun?.Invoke(parameter) ?? true;

    public async void Execute(object? parameter) => await _run(parameter);
}
