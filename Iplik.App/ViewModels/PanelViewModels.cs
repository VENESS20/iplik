using System.Collections.ObjectModel;
using Iplik.App.Infrastructure;
using Iplik.Core.Index;
using Iplik.Core.Search;

namespace Iplik.App.ViewModels;

/// <summary>Arka plan işi çalıştırıcı (testlerde eşzamanlı).</summary>
public delegate Task BackgroundRunner(Action work);

/// <summary>Hızlı geçiş (<c>Ctrl+O</c>) katmanı.</summary>
public sealed class QuickSwitcherViewModel : ObservableObject
{
    private readonly Func<VaultSnapshot> _snapshot;
    private readonly Func<IReadOnlyList<string>> _recent;
    private bool _isOpen;
    private string _query = string.Empty;
    private int _selectedIndex;

    public QuickSwitcherViewModel(Func<VaultSnapshot> snapshot, Func<IReadOnlyList<string>> recent)
    {
        _snapshot = snapshot;
        _recent = recent;
    }

    public bool IsOpen
    {
        get => _isOpen;
        set => Set(ref _isOpen, value);
    }

    public string Query
    {
        get => _query;
        set
        {
            if (Set(ref _query, value ?? string.Empty))
            {
                Refresh();
            }
        }
    }

    public ObservableCollection<NameHit> Results { get; } = new();

    public int SelectedIndex
    {
        get => _selectedIndex;
        set => Set(ref _selectedIndex, value);
    }

    /// <summary>Sonuç yoksa Enter yeni not oluşturur.</summary>
    public bool WillCreate => Results.Count == 0 && Query.Trim().Length > 0;

    public void Open()
    {
        _query = string.Empty;
        Raise(nameof(Query));
        Refresh();
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    public void Move(int delta)
    {
        if (Results.Count > 0)
        {
            SelectedIndex = (SelectedIndex + delta + Results.Count) % Results.Count;
        }
    }

    public NameHit? Selected => SelectedIndex >= 0 && SelectedIndex < Results.Count ? Results[SelectedIndex] : null;

    public void Refresh()
    {
        Results.Clear();
        foreach (var hit in QuickSwitcher.Match(_snapshot(), Query, 20, _recent()))
        {
            Results.Add(hit);
        }

        SelectedIndex = Results.Count > 0 ? 0 : -1;
        Raise(nameof(WillCreate));
    }
}

public sealed record SearchLineItem(string Path, int Line, string Text);

public sealed class SearchResultItem
{
    public SearchResultItem(SearchHit hit)
    {
        Path = hit.Note.Path;
        Title = hit.Note.Name;
        Folder = hit.Note.Folder;
        Lines = hit.Lines.Select(l => new SearchLineItem(hit.Note.Path, l.Line, l.Text)).ToList();
    }

    public string Path { get; }

    public string Title { get; }

    public string Folder { get; }

    public IReadOnlyList<SearchLineItem> Lines { get; }
}

/// <summary>
/// Tam metin arama paneli (<c>Ctrl+Shift+F</c>). Yazdıkça 150 ms sonra arka planda arar; eski arama iptal edilir.
/// </summary>
public sealed class SearchViewModel : ObservableObject, IDisposable
{
    private readonly Func<VaultSnapshot> _snapshot;
    private readonly IUiDispatcher _ui;
    private readonly BackgroundRunner _background;
    private readonly IDebouncer _debouncer;
    private CancellationTokenSource? _cts;
    private string _query = string.Empty;
    private string _status = string.Empty;

    public SearchViewModel(Func<VaultSnapshot> snapshot, IUiDispatcher ui, IDebouncerFactory timers, BackgroundRunner background)
    {
        _snapshot = snapshot;
        _ui = ui;
        _background = background;
        _debouncer = timers.Create(TimeSpan.FromMilliseconds(150), Run);
    }

    public string Query
    {
        get => _query;
        set
        {
            if (Set(ref _query, value ?? string.Empty))
            {
                _debouncer.Trigger();
            }
        }
    }

    public ObservableCollection<SearchResultItem> Results { get; } = new();

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    /// <summary>Sorguyu hemen çalıştırır (örn. etikete tıklanınca).</summary>
    public void RunNow(string query)
    {
        _query = query;
        Raise(nameof(Query));
        _debouncer.Cancel();
        Run();
    }

    public void Run()
    {
        _cts?.Cancel();
        var cts = new CancellationTokenSource();
        _cts = cts;
        string query = Query;
        var snapshot = _snapshot();
        if (string.IsNullOrWhiteSpace(query))
        {
            Results.Clear();
            Status = string.Empty;
            return;
        }

        Status = "Aranıyor…";
        _background(() =>
        {
            try
            {
                var hits = VaultSearch.Run(snapshot, query, 200, cts.Token);
                _ui.Post(() =>
                {
                    if (cts.IsCancellationRequested)
                    {
                        return;
                    }

                    Results.Clear();
                    foreach (var h in hits)
                    {
                        Results.Add(new SearchResultItem(h));
                    }

                    Status = hits.Count == 0 ? "Sonuç yok" : $"{hits.Count} not";
                });
            }
            catch (OperationCanceledException)
            {
                // yeni arama başladı
            }
        });
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _debouncer.Dispose();
    }
}
