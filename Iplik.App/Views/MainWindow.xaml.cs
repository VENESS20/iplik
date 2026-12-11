using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using Iplik.App.Editing;
using Iplik.App.ViewModels;
using Iplik.Core.Index;
using Iplik.Core.Parsing;
using Iplik.Core.Search;
using Iplik.Core.Text;

namespace Iplik.App.Views;

/// <summary>
/// Ana pencere. Tek bir AvalonEdit düzenleyicisi vardır; her sekmenin kendi <see cref="TextDocument"/>'i
/// (geri alma geçmişiyle) burada tutulur. Pencere kapatılınca hepsi bırakılır.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly App _app;
    private readonly Dictionary<NoteTabViewModel, TextDocument> _documents = new();
    private MarkdownColorizer _colorizer;
    private readonly LineContextCache _lineCache = new();
    private readonly LivePreviewGenerator _livePreview;
    private HashSet<int> _rawLines = new();
    private readonly System.Windows.Threading.DispatcherTimer _statsTimer;
    private CompletionWindow? _completion;
    private bool _completionIsTag;
    private bool _syncing;
    private bool _closed;
    private KozmosWindow? _kozmos;
    private NoteTabViewModel? _shownTab;

    public MainWindow(MainViewModel vm, App app)
    {
        InitializeComponent();
        _vm = vm;
        _app = app;
        DataContext = vm;
        Icon = Iplik.App.Services.AppIcon.CreateImageSource(32);


        Editor.Options.EnableHyperlinks = false;
        Editor.Options.EnableEmailHyperlinks = false;
        Editor.Options.HighlightCurrentLine = false;
        Editor.TextArea.FocusVisualStyle = null;
        Editor.Options.ConvertTabsToSpaces = false;
        _colorizer = CreateColorizer();
        Editor.TextArea.TextView.LineTransformers.Add(_colorizer);
        _livePreview = new LivePreviewGenerator(_lineCache, n => _rawLines.Contains(n), ToggleTaskAt, () => _app.Palette);
        Editor.TextArea.TextView.ElementGenerators.Add(_livePreview);
        Editor.TextArea.Caret.PositionChanged += (_, _) => UpdateRawLines();
        Editor.TextArea.SelectionChanged += (_, _) => UpdateRawLines();
        ApplyEditorSettings();
        Editor.TextChanged += OnEditorTextChanged;
        _statsTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _statsTimer.Tick += (_, _) =>
        {
            _statsTimer.Stop();
            UpdateStats();
        };
        Editor.TextArea.TextEntered += OnTextEntered;
        Editor.TextArea.PreviewMouseLeftButtonDown += OnEditorMouseDown;

        vm.PropertyChanged += OnVmPropertyChanged;
        vm.Tabs.CollectionChanged += OnTabsChanged;
        vm.GoToLineRequested += OnGoToLine;
        vm.QuickSwitcher.PropertyChanged += OnQuickSwitcherChanged;
        PreviewKeyDown += OnWindowKey;
        Closed += OnClosed;

        ShowTab(vm.ActiveTab);
    }

    // ------------------------------------------------------------------ sekme ↔ düzenleyici

    private void ShowTab(NoteTabViewModel? tab)
    {
        if (_shownTab is not null)
        {
            _shownTab.PropertyChanged -= OnTabPropertyChanged;
        }

        _shownTab = tab;
        CloseCompletion();
        if (tab is null)
        {
            EmptyState.Visibility = Visibility.Visible;
            Editor.Visibility = Visibility.Collapsed;
            Reader.Visibility = Visibility.Collapsed;
            Title = "İplik";
            return;
        }

        tab.PropertyChanged += OnTabPropertyChanged;
        EmptyState.Visibility = Visibility.Collapsed;
        if (!_documents.TryGetValue(tab, out var doc))
        {
            doc = new TextDocument(tab.Text);
            doc.UndoStack.ClearAll();
            _documents[tab] = doc;
        }

        _syncing = true;
        Editor.Document = doc;
        _syncing = false;
        _rawLines = new HashSet<int> { Editor.TextArea.Caret.Line };
        UpdateMode(tab);
        Title = tab.Title + " – İplik";
        Editor.TextArea.TextView.Redraw();
        UpdateStats();
    }

    private void UpdateMode(NoteTabViewModel tab)
    {
        if (tab.ReadMode)
        {
            Reader.Document = ReadViewRenderer.Render(tab.Text, _vm.Settings.FontSize, OpenReadLink, line => tab.ToggleTaskLine(line), _app.Palette);
            Reader.Visibility = Visibility.Visible;
            Editor.Visibility = Visibility.Collapsed;
            ModeButton.Content = "\uE70F";
            ModeButton.ToolTip = "Düzenlemeye dön (Ctrl+E)";
        }
        else
        {
            Reader.Visibility = Visibility.Collapsed;
            Reader.Document = null;
            Editor.Visibility = Visibility.Visible;
            ModeButton.Content = "\uE890";
            ModeButton.ToolTip = "Okuma görünümü (Ctrl+E)";
            Editor.Focus();
        }
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_syncing || _closed || _shownTab is null)
        {
            return;
        }

        // Yalnız sekmenin KENDİ belgesindeki değişiklikler sekmeye yazılır (belge değiştirme olayları değil).
        if (!_documents.TryGetValue(_shownTab, out var doc) || !ReferenceEquals(doc, Editor.Document))
        {
            return;
        }

        _syncing = true;
        _shownTab.Text = Editor.Document.Text;
        _syncing = false;
        UpdateCompletion();
        _statsTimer.Stop();
        _statsTimer.Start();
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not NoteTabViewModel tab || tab != _shownTab)
        {
            return;
        }

        if (e.PropertyName == nameof(NoteTabViewModel.Text) && !_syncing)
        {
            // Diskten yeniden yüklendi veya okuma görünümünde görev çevrildi.
            if (_documents.TryGetValue(tab, out var doc) && doc.Text != tab.Text)
            {
                _syncing = true;
                int caret = Editor.CaretOffset;
                doc.Text = tab.Text;
                Editor.CaretOffset = Math.Min(caret, doc.TextLength);
                _syncing = false;
            }

            if (tab.ReadMode)
            {
                UpdateMode(tab);
            }
        }
        else if (e.PropertyName == nameof(NoteTabViewModel.ReadMode))
        {
            UpdateMode(tab);
        }
        else if (e.PropertyName == nameof(NoteTabViewModel.Title))
        {
            Title = tab.Title + " – İplik";
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ActiveTab))
        {
            ShowTab(_vm.ActiveTab);
        }
        else if (e.PropertyName == nameof(MainViewModel.Snapshot))
        {
            Editor.TextArea.TextView.Redraw(); // hayalet/çözülmüş bağlantı renkleri
        }
    }

    private void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var tab in _documents.Keys.Where(t => !_vm.Tabs.Contains(t)).ToList())
        {
            _documents.Remove(tab);
        }
    }

    private void OnGoToLine(NoteTabViewModel tab, int line)
    {
        if (tab != _shownTab)
        {
            ShowTab(tab);
        }

        Dispatcher.BeginInvoke(() =>
        {
            if (_closed || tab != _shownTab)
            {
                return;
            }

            if (tab.ReadMode)
            {
                tab.ReadMode = false;
            }

            int number = Math.Clamp(line + 1, 1, Editor.Document.LineCount);
            var docLine = Editor.Document.GetLineByNumber(number);
            Editor.CaretOffset = docLine.Offset;
            Editor.ScrollTo(number, 0);
            Editor.Focus();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    // ------------------------------------------------------------------ bağlantılar

    private void OnEditorMouseDown(object sender, MouseButtonEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || _shownTab is null)
        {
            return;
        }

        var pos = Editor.GetPositionFromPoint(e.GetPosition(Editor));
        if (pos is null)
        {
            return;
        }

        var line = Editor.Document.GetLineByNumber(pos.Value.Line);
        var link = EditorText.LinkAt(Editor.Document.GetText(line), pos.Value.Column - 1);
        if (link is not null)
        {
            e.Handled = true;
            _vm.SaveAll();
            _vm.OpenLink(link, _shownTab.Path);
        }
    }

    private void OpenReadLink(string url)
    {
        if (_shownTab is null)
        {
            return;
        }

        LinkRef link;
        if (url.StartsWith(ReadViewRenderer.Scheme, StringComparison.Ordinal))
        {
            string rest = url[ReadViewRenderer.Scheme.Length..];
            int hash = rest.IndexOf("%23", StringComparison.Ordinal);
            string target = ReadViewRenderer.SafeUnescape(hash >= 0 ? rest[..hash] : rest);
            string? heading = hash >= 0 ? ReadViewRenderer.SafeUnescape(rest[(hash + 3)..]) : null;
            link = new LinkRef(LinkSyntax.Wiki, false, target, heading, null, default, 0);
        }
        else
        {
            int hash = url.IndexOf('#');
            string path = ReadViewRenderer.SafeUnescape(hash >= 0 ? url[..hash] : url);
            if (!Iplik.Core.Vault.VaultPath.HasNoteExtension(path))
            {
                return;
            }

            link = new LinkRef(LinkSyntax.Markdown, false, Iplik.Core.Vault.VaultPath.StripNoteExtension(path), hash >= 0 ? ReadViewRenderer.SafeUnescape(url[(hash + 1)..]) : null, null, default, 0);
        }

        _vm.OpenLink(link, _shownTab.Path);
    }

    // ------------------------------------------------------------------ tamamlama

    private void OnTextEntered(object sender, TextCompositionEventArgs e)
    {
        if (_completion is not null || _shownTab is null)
        {
            return;
        }

        var caret = Editor.TextArea.Caret;
        var line = Editor.Document.GetLineByNumber(caret.Line);
        string text = Editor.Document.GetText(line);
        int column = caret.Offset - line.Offset;
        if (e.Text == "[" && EditorText.TryGetLinkQuery(text, column, out int start, out _))
        {
            OpenCompletion(line.Offset + start, isTag: false);
        }
        else if (e.Text == "#" && EditorText.TryGetTagQuery(text, column, out int tagStart, out _) && column > 1)
        {
            OpenCompletion(line.Offset + tagStart, isTag: true);
        }
    }

    private void OpenCompletion(int startOffset, bool isTag)
    {
        _completionIsTag = isTag;
        _completion = new CompletionWindow(Editor.TextArea)
        {
            StartOffset = startOffset,
            CloseWhenCaretAtBeginning = false,
            MinWidth = 280,
        };
        _completion.CompletionList.IsFiltering = false;
        _completion.Closed += (_, _) => _completion = null;
        if (!FillCompletion())
        {
            _completion = null;
            return;
        }

        _completion.Show();
    }

    private void UpdateCompletion()
    {
        if (_completion is null)
        {
            return;
        }

        if (!FillCompletion())
        {
            CloseCompletion();
        }
    }

    private bool FillCompletion()
    {
        if (_completion is null)
        {
            return false;
        }

        var caret = Editor.TextArea.Caret;
        var line = Editor.Document.GetLineByNumber(caret.Line);
        string text = Editor.Document.GetText(line);
        int column = caret.Offset - line.Offset;
        var items = _completion.CompletionList.CompletionData;
        items.Clear();
        if (_completionIsTag)
        {
            if (!EditorText.TryGetTagQuery(text, column, out _, out string query))
            {
                return false;
            }

            string folded = TurkishText.Fold(query);
            foreach (var tag in _vm.Snapshot.Tags().Where(t => TurkishText.Fold(t.Name).Contains(folded, StringComparison.Ordinal)).Take(30))
            {
                items.Add(new SuggestionData("#" + tag.Name, tag.Name, $"{tag.NoteCount} not", closeLink: false, tag.NoteCount));
            }
        }
        else
        {
            if (!EditorText.TryGetLinkQuery(text, column, out _, out string query))
            {
                return false;
            }

            var hits = QuickSwitcher.Match(_vm.Snapshot, query, 15, _vm.RecentPaths);
            foreach (var hit in hits)
            {
                string insert = QuickSwitcher.LinkTextFor(_vm.Snapshot, hit.Note);
                string display = hit.MatchedAlias is null ? hit.Note.Name : $"{hit.MatchedAlias} → {hit.Note.Name}";
                items.Add(new SuggestionData(display, insert, hit.Note.Path, closeLink: true, hit.Score));
            }

            if (query.Trim().Length > 0 && !hits.Any(h => TurkishText.EqualsCase(h.Note.Name, query.Trim())))
            {
                items.Add(new SuggestionData($"Yeni not: {query.Trim()}", query.Trim(), "Henüz yok; bağlantıya tıklayınca oluşturulur", closeLink: true, 0));
            }
        }

        if (items.Count == 0)
        {
            return false;
        }

        _completion.CompletionList.SelectedItem = items[0];
        return true;
    }

    private void CloseCompletion()
    {
        _completion?.Close();
        _completion = null;
    }

    // ------------------------------------------------------------------ klavye

    private void OnWindowKey(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (mods == ModifierKeys.Control)
        {
            switch (key)
            {
                case Key.N:
                    _vm.NewNote();
                    e.Handled = true;
                    break;
                case Key.O:
                    OpenQuickSwitcher();
                    e.Handled = true;
                    break;
                case Key.E:
                    _vm.ToggleReadMode();
                    e.Handled = true;
                    break;
                case Key.S:
                    _vm.ActiveTab?.Save();
                    e.Handled = true;
                    break;
                case Key.W:
                    if (_vm.ActiveTab is not null)
                    {
                        _vm.CloseTab(_vm.ActiveTab);
                    }

                    e.Handled = true;
                    break;
                case Key.Tab:
                    CycleTab(1);
                    e.Handled = true;
                    break;
                case Key.T:
                    _vm.OpenToday();
                    e.Handled = true;
                    break;
                case Key.G:
                    OpenKozmos();
                    e.Handled = true;
                    break;
            }
        }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Alt) && key == Key.Z)
        {
            _vm.UndoLast();
            e.Handled = true;
        }
        else if (mods == ModifierKeys.None && key == Key.F2)
        {
            if (Tree.IsKeyboardFocusWithin && SelectedNode is { } node)
            {
                RenameNode(node.Path, node.IsFolder);
            }
            else if (_vm.ActiveTab is { } tab)
            {
                RenameNode(tab.Path, isFolder: false);
            }

            e.Handled = true;
        }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (key == Key.F)
            {
                ShowSearchPanel();
                e.Handled = true;
            }
            else if (key == Key.Tab)
            {
                CycleTab(-1);
                e.Handled = true;
            }
        }
        else if (key == Key.Escape && _vm.QuickSwitcher.IsOpen)
        {
            _vm.QuickSwitcher.Close();
            e.Handled = true;
        }
    }

    private void CycleTab(int delta)
    {
        if (_vm.Tabs.Count == 0)
        {
            return;
        }

        int i = _vm.ActiveTab is null ? 0 : _vm.Tabs.IndexOf(_vm.ActiveTab);
        _vm.ActiveTab = _vm.Tabs[(i + delta + _vm.Tabs.Count) % _vm.Tabs.Count];
    }

    // ------------------------------------------------------------------ hızlı geçiş

    private void OpenQuickSwitcher()
    {
        _vm.SaveAll();
        _vm.ShowQuickSwitcher();
    }

    private void OnQuickSwitcherChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuickSwitcherViewModel.IsOpen))
        {
            if (_vm.QuickSwitcher.IsOpen)
            {
                Dispatcher.BeginInvoke(() => { QuickBox.Focus(); Keyboard.Focus(QuickBox); }, System.Windows.Threading.DispatcherPriority.Input);
            }
            else if (_vm.ActiveTab is not null && !_vm.ActiveTab.ReadMode)
            {
                Editor.Focus();
            }
        }
        else if (e.PropertyName == nameof(QuickSwitcherViewModel.SelectedIndex) && QuickList.SelectedItem is not null)
        {
            QuickList.ScrollIntoView(QuickList.SelectedItem);
        }
    }

    private void OnQuickKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _vm.QuickSwitcher.Move(1);
                e.Handled = true;
                break;
            case Key.Up:
                _vm.QuickSwitcher.Move(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                _vm.AcceptQuickSwitcher();
                e.Handled = true;
                break;
            case Key.Escape:
                _vm.QuickSwitcher.Close();
                e.Handled = true;
                break;
        }
    }

    private void OnQuickDoubleClick(object sender, MouseButtonEventArgs e) => _vm.AcceptQuickSwitcher();

    private void OnOverlayBackgroundClick(object sender, MouseButtonEventArgs e) => _vm.QuickSwitcher.Close();

    private void OnOverlayPanelClick(object sender, MouseButtonEventArgs e) => e.Handled = true;

    // ------------------------------------------------------------------ sol panel

    private void OnTreeMode(object sender, RoutedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.IsSearchVisible = false;
        }
    }

    private void OnSearchMode(object sender, RoutedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.IsSearchVisible = true;
        }

        Dispatcher.BeginInvoke(() => SearchBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void ShowSearchPanel()
    {
        SearchModeButton.IsChecked = true;
        SearchBox.SelectAll();
        Dispatcher.BeginInvoke(() => SearchBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void OnTreeClick(object sender, MouseButtonEventArgs e)
    {
        if (Tree.SelectedItem is TreeNode { IsFolder: false } node)
        {
            _vm.OpenNote(node.Path);
        }
    }

    private void OnTreeKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Tree.SelectedItem is TreeNode { IsFolder: false } node)
        {
            _vm.OpenNote(node.Path);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && Tree.SelectedItem is TreeNode { IsFolder: false } trashed)
        {
            _vm.TrashNote(trashed.Path);
            e.Handled = true;
        }
    }

    private void OnSearchResultClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path })
        {
            _vm.OpenNote(path);
        }
    }

    private void OnSearchLineClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SearchLineItem item })
        {
            _vm.OpenNote(item.Path, item.Line);
        }
    }

    private void OnTagClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TagCount tag })
        {
            SearchModeButton.IsChecked = true;
            _vm.SearchTag(tag);
        }
    }

    // ------------------------------------------------------------------ sağ panel

    private void OnBacklinkClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Backlink b })
        {
            _vm.OpenNote(b.Source.Path, b.Link.Line);
        }
    }

    private void OnMentionClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Mention m })
        {
            _vm.OpenNote(m.Source.Path, m.Line);
        }
    }

    private void OnLinkMention(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Mention m })
        {
            _vm.LinkMention(m);
        }
    }

    private void OnOutgoingClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: OutgoingItem item } && _vm.ActiveTab is not null)
        {
            if (item.Path is not null)
            {
                _vm.OpenNote(item.Path);
            }
            else
            {
                _vm.OpenLink(new LinkRef(LinkSyntax.Wiki, false, item.Display, null, null, default, 0), _vm.ActiveTab.Path);
            }
        }
    }

    private void OnHeadingClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Heading h } && _vm.ActiveTab is not null)
        {
            OnGoToLine(_vm.ActiveTab, h.Line);
        }
    }

    // ------------------------------------------------------------------ üst çubuk, sekmeler, çakışma

    private void OnNewNote(object sender, RoutedEventArgs e) => _vm.NewNote();

    private void OnQuickSwitch(object sender, RoutedEventArgs e) => OpenQuickSwitcher();

    private void OnSearch(object sender, RoutedEventArgs e) => ShowSearchPanel();

    private void OnToggleRead(object sender, RoutedEventArgs e) => _vm.ToggleReadMode();

    private void OnChangeVault(object sender, RoutedEventArgs e) => _app.ChangeVault();

    private void OnCloseTab(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NoteTabViewModel tab })
        {
            _vm.CloseTab(tab);
        }
    }

    private void OnTakeDisk(object sender, RoutedEventArgs e)
    {
        var tab = _vm.ActiveTab;
        if (tab is null)
        {
            return;
        }

        if (tab.IsDeletedOnDisk)
        {
            _vm.CloseTab(tab);
            return;
        }

        var answer = MessageBox.Show(this, "Bu nottaki kaydedilmemiş değişiklikleriniz atılacak ve diskteki sürüm yüklenecek. Devam edilsin mi?",
            "İplik", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Yes)
        {
            tab.TakeDisk();
        }
    }

    private void OnKeepMine(object sender, RoutedEventArgs e) => _vm.ActiveTab?.KeepMine();

    private void OnShowDiff(object sender, RoutedEventArgs e)
    {
        if (_vm.ActiveTab is { } tab)
        {
            new DiffWindow(tab.Title, tab.Diff()) { Owner = this }.ShowDialog();
        }
    }

    /// <summary>Durum çubuğundaki kelime ve karakter sayısı.</summary>
    private void UpdateStats()
    {
        string text = _shownTab?.Text ?? string.Empty;
        WordsRun.Text = $"{EditorText.CountWords(text):N0} kelime      {text.Length:N0} karakter";
    }

    // ------------------------------------------------------------------ canlı önizleme

    /// <summary>
    /// İmlecin ve seçimin olduğu satırlar ham (işaretleriyle) gösterilir; satır değişince yalnız etkilenen satırlar
    /// yeniden çizilir.
    /// </summary>
    private void UpdateRawLines()
    {
        var doc = Editor.Document;
        if (doc is null)
        {
            return;
        }

        var next = new HashSet<int> { Editor.TextArea.Caret.Line };
        var selection = Editor.TextArea.Selection;
        if (!selection.IsEmpty)
        {
            int from = Math.Min(selection.StartPosition.Line, selection.EndPosition.Line);
            int to = Math.Max(selection.StartPosition.Line, selection.EndPosition.Line);
            for (int n = from; n <= to && n <= doc.LineCount; n++)
            {
                if (n >= 1)
                {
                    next.Add(n);
                }
            }
        }

        if (next.SetEquals(_rawLines))
        {
            return;
        }

        var changed = new HashSet<int>(next);
        changed.SymmetricExceptWith(_rawLines);
        _rawLines = next;
        foreach (int n in changed)
        {
            if (n >= 1 && n <= doc.LineCount)
            {
                Editor.TextArea.TextView.Redraw(doc.GetLineByNumber(n));
            }
        }
    }

    /// <summary>Önizlemedeki görev kutusuna tıklandı: satırdaki "[ ]" ↔ "[x]".</summary>
    private void ToggleTaskAt(int lineIndex)
    {
        var doc = Editor.Document;
        if (lineIndex < 0 || lineIndex >= doc.LineCount)
        {
            return;
        }

        var line = doc.GetLineByNumber(lineIndex + 1);
        string? toggled = EditorText.ToggleTask(doc.GetText(line));
        if (toggled is not null)
        {
            doc.Replace(line.Offset, line.Length, toggled);
        }
    }

    // ------------------------------------------------------------------ ayarlar ve tema

    private MarkdownColorizer CreateColorizer()
        => new(target => _vm.Snapshot.Resolve(target, _vm.ActiveTab?.Path) is not null, _app.Palette, _lineCache);

    /// <summary>Yazı tipi, satır genişliği ve tema renklerini (ayarlar değişince) uygular.</summary>
    public void ApplyEditorSettings()
    {
        Editor.FontFamily = new System.Windows.Media.FontFamily(_vm.Settings.FontFamily);
        Editor.FontSize = _vm.Settings.FontSize;
        Editor.MaxWidth = _vm.Settings.MaxLineWidth > 0 ? _vm.Settings.MaxLineWidth + 48 : double.PositiveInfinity;
        Editor.TextArea.TextView.LineTransformers.Remove(_colorizer);
        _colorizer = CreateColorizer();
        Editor.TextArea.TextView.LineTransformers.Add(_colorizer);
        _livePreview.Enabled = _vm.Settings.LivePreview;
        var accent = _app.Palette.Vurgu;
        var selection = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x55, accent.R, accent.G, accent.B));
        selection.Freeze();
        Editor.TextArea.SelectionBrush = selection;
        Editor.TextArea.SelectionBorder = null;
        Editor.TextArea.SelectionForeground = null;
        Editor.TextArea.SelectionCornerRadius = 2;
        Editor.TextArea.Caret.CaretBrush = new System.Windows.Media.SolidColorBrush(_app.Palette.Yazi);
        Editor.TextArea.TextView.Redraw();
        if (_shownTab is { ReadMode: true })
        {
            UpdateMode(_shownTab);
        }
    }

    // ------------------------------------------------------------------ not işlemleri

    private void OnToday(object sender, RoutedEventArgs e) => _vm.OpenToday();

    private void OnKozmos(object sender, RoutedEventArgs e) => OpenKozmos();

    /// <summary>Kozmos'u açar (açıksa etkin notta yeniden ortalar).</summary>
    private void OpenKozmos()
    {
        if (_kozmos is not null)
        {
            _kozmos.Recenter(_vm.ActiveTab?.Path);
            _kozmos.Activate();
            return;
        }

        var kvm = new KozmosViewModel(() => _vm.Snapshot, new Iplik.App.Infrastructure.WpfDispatcher(Dispatcher), work => Task.Run(work), _vm.ActiveTab?.Path);
        _kozmos = new KozmosWindow(kvm, _app.Palette, node =>
        {
            if (node.Path is not null)
            {
                _vm.OpenNote(node.Path);
            }
            else
            {
                _vm.OpenLink(new LinkRef(LinkSyntax.Wiki, false, node.Label, null, null, default, 0), null);
            }

            Activate();
        });
        _kozmos.Closed += (_, _) => _kozmos = null;
        _kozmos.Show();
    }

    private void OnPrevDay(object sender, RoutedEventArgs e) => _vm.OpenAdjacentDaily(-1);

    private void OnNextDay(object sender, RoutedEventArgs e) => _vm.OpenAdjacentDaily(1);

    private void OnTemplate(object sender, RoutedEventArgs e) => NewFromTemplate(null);

    private void OnHistory(object sender, RoutedEventArgs e) => new TrashHistoryWindow(_vm, claudeFirst: false) { Owner = this }.ShowDialog();

    private void OnSettings(object sender, RoutedEventArgs e) => _app.OpenSettings(this);

    private TreeNode? SelectedNode => Tree.SelectedItem as TreeNode;

    private string SelectedFolder => SelectedNode is { } n ? (n.IsFolder ? n.Path : Iplik.Core.Vault.VaultPath.FolderOf(n.Path)) : string.Empty;

    private void OnTreeRightClick(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        while (source is not null and not TreeViewItem)
        {
            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        }

        if (source is TreeViewItem item)
        {
            item.IsSelected = true;
            item.Focus();
        }
    }

    private void OnTreeNewNote(object sender, RoutedEventArgs e) => _vm.NewNote(SelectedFolder);

    private void OnTreeTemplate(object sender, RoutedEventArgs e) => NewFromTemplate(SelectedFolder);

    private void OnTreeRename(object sender, RoutedEventArgs e)
    {
        if (SelectedNode is { } node)
        {
            RenameNode(node.Path, node.IsFolder);
        }
    }

    private void OnTreeTrash(object sender, RoutedEventArgs e)
    {
        if (SelectedNode is { IsFolder: false } node)
        {
            _vm.TrashNote(node.Path);
        }
    }

    private void RenameNode(string path, bool isFolder)
    {
        string initial = isFolder ? path : Iplik.Core.Vault.VaultPath.StripNoteExtension(path);
        string? input = InputDialog.Ask(this, isFolder ? "Klasörü yeniden adlandır / taşı" : "Yeniden adlandır / taşı",
            "Yeni ad. Başka bir klasöre taşımak için kasa köküne göre yolu yazın (örn. Arşiv/Ad). Bağlantılar güncellenir.", initial);
        if (input is null || input.Trim() == initial)
        {
            return;
        }

        string? error;
        var plan = isFolder ? _vm.PlanFolderRename(path, input, out error) : _vm.PlanRename(path, input, out error);
        if (plan is null)
        {
            MessageBox.Show(this, error ?? "Yeniden adlandırılamadı.", "İplik", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string question = $"{plan.FileCount} dosyada {plan.LinkCount} bağlantı yeni ada göre güncellenecek. "
                          + "İşlem tek adımda geri alınabilir (Ctrl+Alt+Z)." + Environment.NewLine + Environment.NewLine + "Devam edilsin mi?";
        if (plan.LinkCount > 0 && MessageBox.Show(this, question, "Yeniden adlandır", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _vm.ApplyRename(plan);
    }

    private void NewFromTemplate(string? folder)
    {
        var templates = _vm.Templates();
        if (templates.Count == 0)
        {
            _vm.Status = $"Şablon yok: '{_vm.Settings.TemplatesFolder}' klasörüne bir not koyun.";
            return;
        }

        var list = new ListBox { MinWidth = 320, MaxHeight = 360, DisplayMemberPath = "Name" };
        foreach (var t in templates)
        {
            list.Items.Add(t);
        }

        list.SelectedIndex = 0;
        var ok = new Button { Content = "Oluştur", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 10, 8, 0) };
        var cancel = new Button { Content = "Vazgeç", IsCancel = true, MinWidth = 80, Margin = new Thickness(0, 10, 0, 0) };
        var dialog = new Window
        {
            Title = "Şablondan yeni not",
            Owner = this,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = new StackPanel
            {
                Margin = new Thickness(14),
                Children = { list, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } } },
            },
        };
        ok.Click += (_, _) => dialog.DialogResult = true;
        list.MouseDoubleClick += (_, _) => dialog.DialogResult = true;
        if (dialog.ShowDialog() == true && list.SelectedItem is NoteEntry template)
        {
            _vm.NewFromTemplate(template, folder);
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        // ÖNCE düzenleyiciyi sekmeden ayır: aksi halde aşağıdaki boş belge ataması TextChanged ile
        // açık sekmeye "metin boşaldı" olarak gider ve kaydedilirdi (not içeriği silinirdi).
        _closed = true;
        _statsTimer.Stop();
        _kozmos?.Close();
        Editor.TextChanged -= OnEditorTextChanged;
        if (_shownTab is not null)
        {
            _shownTab.PropertyChanged -= OnTabPropertyChanged;
            _shownTab = null;
        }

        CloseCompletion();
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm.Tabs.CollectionChanged -= OnTabsChanged;
        _vm.GoToLineRequested -= OnGoToLine;
        _vm.QuickSwitcher.PropertyChanged -= OnQuickSwitcherChanged;
        _documents.Clear();
        _syncing = true;
        Editor.Document = new TextDocument();
    }
}
