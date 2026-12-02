using System.Globalization;
using Iplik.App.Infrastructure;
using Iplik.Core.Graph;
using Iplik.Core.Index;

namespace Iplik.App.ViewModels;

/// <summary>
/// Kozmos (bağlantı haritası). Grafik ve yerleşim arka planda hesaplanır; yeni istek eskisini iptal eder.
/// Pencere kapanınca <see cref="Release"/> ile veriler bırakılır.
/// </summary>
public sealed class KozmosViewModel : ObservableObject
{
    public const int MaxNodes = 2000;

    private readonly Func<VaultSnapshot> _snapshot;
    private readonly IUiDispatcher _ui;
    private readonly BackgroundRunner _background;
    private CancellationTokenSource? _cts;
    private bool _isLocal;
    private int _depth = 2;
    private bool _hideGhosts;
    private bool _onlyLinked;
    private string _tag = string.Empty;
    private string _folder = string.Empty;
    private string? _centerPath;
    private string _status = string.Empty;
    private bool _isBusy;

    public KozmosViewModel(Func<VaultSnapshot> snapshot, IUiDispatcher ui, BackgroundRunner background, string? centerPath)
    {
        _snapshot = snapshot;
        _ui = ui;
        _background = background;
        _centerPath = centerPath;
        _isLocal = centerPath is not null;
    }

    public bool IsLocal
    {
        get => _isLocal;
        set
        {
            if (Set(ref _isLocal, value))
            {
                Raise(nameof(IsGlobal));
            }
        }
    }

    public bool IsGlobal
    {
        get => !_isLocal;
        set => IsLocal = !value;
    }

    public int Depth
    {
        get => _depth;
        set => Set(ref _depth, Math.Clamp(value, 1, 3));
    }

    public bool HideGhosts
    {
        get => _hideGhosts;
        set => Set(ref _hideGhosts, value);
    }

    public bool OnlyLinked
    {
        get => _onlyLinked;
        set => Set(ref _onlyLinked, value);
    }

    public string Tag
    {
        get => _tag;
        set => Set(ref _tag, value ?? string.Empty);
    }

    public string Folder
    {
        get => _folder;
        set => Set(ref _folder, value ?? string.Empty);
    }

    public string? CenterPath
    {
        get => _centerPath;
        set => Set(ref _centerPath, value);
    }

    public GraphModel Model { get; private set; } = GraphModel.Empty;

    public GraphLayout? Layout { get; private set; }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    /// <summary>Yeni grafik ve yerleşim hazır (arayüz iş parçacığında).</summary>
    public event Action? LayoutReady;

    public GraphFilter Filter => new(
        IncludeGhosts: !HideGhosts,
        OnlyLinked: OnlyLinked,
        Tag: string.IsNullOrWhiteSpace(Tag) ? null : Tag.Trim().TrimStart('#'),
        Folder: string.IsNullOrWhiteSpace(Folder) ? null : Folder.Trim());

    /// <summary>Grafiği yeniden kurar ve yerleştirir (arka planda).</summary>
    public void Refresh()
    {
        _cts?.Cancel();
        var cts = new CancellationTokenSource();
        _cts = cts;
        var snapshot = _snapshot();
        var filter = Filter;
        bool local = IsLocal && CenterPath is not null;
        string? center = CenterPath;
        int depth = Depth;
        IsBusy = true;
        Status = "Yerleştiriliyor…";
        _background(() =>
        {
            try
            {
                var model = local ? GraphModel.Local(snapshot, center!, depth, filter) : GraphModel.Global(snapshot, filter, MaxNodes);
                var layout = ForceLayout.Compute(model, cancellationToken: cts.Token);
                _ui.Post(() =>
                {
                    if (cts.IsCancellationRequested)
                    {
                        return;
                    }

                    Model = model;
                    Layout = layout;
                    IsBusy = false;
                    Status = Describe(model, local);
                    LayoutReady?.Invoke();
                });
            }
            catch (OperationCanceledException)
            {
                // Yeni istek geldi.
            }
        });
    }

    public static string Describe(GraphModel model, bool local)
    {
        if (model.Nodes.Count == 0)
        {
            return local ? "Not bulunamadı veya süzgeçle eşleşmedi." : "Gösterilecek not yok.";
        }

        int notes = model.Nodes.Count(n => !n.IsGhost);
        int ghosts = model.Nodes.Count - notes;
        string text = string.Create(CultureInfo.InvariantCulture, $"{notes} not, {model.Edges.Count} bağlantı");
        if (ghosts > 0)
        {
            text += $", {ghosts} henüz yazılmamış";
        }

        if (model.Truncated)
        {
            text += $" — en çok bağlantılı {model.Nodes.Count} düğüm gösteriliyor (toplam {model.TotalNodes})";
        }

        return text;
    }

    /// <summary>Pencere kapandı: bekleyen işi iptal et, verileri bırak.</summary>
    public void Release()
    {
        _cts?.Cancel();
        Model = GraphModel.Empty;
        Layout = null;
    }
}
