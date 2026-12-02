using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Iplik.App.Infrastructure;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(name);
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public RelayCommand(Action execute)
        : this(_ => execute())
    {
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => _execute(parameter);

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Arayüz iş parçacığına iş gönderme (testlerde anında çalışır).</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

public sealed class ImmediateDispatcher : IUiDispatcher
{
    public static readonly ImmediateDispatcher Instance = new();

    public void Post(Action action) => action();
}

public sealed class WpfDispatcher : IUiDispatcher
{
    private readonly System.Windows.Threading.Dispatcher _dispatcher;

    public WpfDispatcher(System.Windows.Threading.Dispatcher dispatcher) => _dispatcher = dispatcher;

    public void Post(Action action)
    {
        if (_dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            _dispatcher.BeginInvoke(action);
        }
    }
}

/// <summary>
/// Tek seferlik geciktirici (debounce). Yalnız <see cref="Trigger"/> çağrılınca kurulur, süre dolunca BİR kez
/// çalışır ve durur: boştayken hiçbir zamanlayıcı çalışmaz (hafiflik kuralı).
/// </summary>
public interface IDebouncer : IDisposable
{
    void Trigger();

    /// <summary>Bekleyen iş varsa hemen çalıştırır.</summary>
    void Flush();

    void Cancel();

    bool IsPending { get; }
}

public interface IDebouncerFactory
{
    IDebouncer Create(TimeSpan delay, Action action);
}

/// <summary>WPF: <see cref="System.Windows.Threading.DispatcherTimer"/>, tetiklenince durdurulur.</summary>
public sealed class DispatcherDebouncerFactory : IDebouncerFactory
{
    public IDebouncer Create(TimeSpan delay, Action action) => new DispatcherDebouncer(delay, action);

    private sealed class DispatcherDebouncer : IDebouncer
    {
        private readonly System.Windows.Threading.DispatcherTimer _timer;
        private readonly Action _action;

        public DispatcherDebouncer(TimeSpan delay, Action action)
        {
            _action = action;
            _timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = delay };
            _timer.Tick += (_, _) => Fire();
        }

        public bool IsPending => _timer.IsEnabled;

        public void Trigger()
        {
            _timer.Stop();
            _timer.Start();
        }

        public void Flush()
        {
            if (_timer.IsEnabled)
            {
                Fire();
            }
        }

        public void Cancel() => _timer.Stop();

        public void Dispose() => _timer.Stop();

        private void Fire()
        {
            _timer.Stop();
            _action();
        }
    }
}

/// <summary>Testler için elle ilerletilen geciktirici.</summary>
public sealed class ManualDebouncerFactory : IDebouncerFactory
{
    public List<ManualDebouncer> Created { get; } = new();

    public IDebouncer Create(TimeSpan delay, Action action)
    {
        var d = new ManualDebouncer(delay, action);
        Created.Add(d);
        return d;
    }

    /// <summary>Bekleyen bütün işleri çalıştırır.</summary>
    public void FireAll()
    {
        foreach (var d in Created.ToList())
        {
            d.Flush();
        }
    }

    public sealed class ManualDebouncer : IDebouncer
    {
        private readonly Action _action;

        public ManualDebouncer(TimeSpan delay, Action action)
        {
            Delay = delay;
            _action = action;
        }

        public TimeSpan Delay { get; }

        public bool IsPending { get; private set; }

        public int TriggerCount { get; private set; }

        public void Trigger()
        {
            IsPending = true;
            TriggerCount++;
        }

        public void Flush()
        {
            if (IsPending)
            {
                IsPending = false;
                _action();
            }
        }

        public void Cancel() => IsPending = false;

        public void Dispose() => IsPending = false;
    }
}
