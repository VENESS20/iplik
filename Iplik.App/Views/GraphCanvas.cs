using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Iplik.App.Services;
using Iplik.Core.Graph;

namespace Iplik.App.Views;

/// <summary>
/// Kozmos çizim yüzeyi: tek bir görselde (OnRender) bütün kenarlar tek geometri olarak, düğümler daire olarak
/// çizilir. Animasyon yoktur; yalnız kullanıcı etkileşiminde (kaydırma, yakınlaştırma, sürükleme, üzerine gelme)
/// yeniden çizilir. Fare tekerleği yakınlaştırır, boş alanı sürüklemek kaydırır, düğümü sürüklemek taşır,
/// düğüme tıklamak notu açar.
/// </summary>
public sealed class GraphCanvas : FrameworkElement
{
    private static readonly Color[] GroupColors =
    {
        Color.FromRgb(0x4C, 0x8B, 0xF5), Color.FromRgb(0xE0, 0x8A, 0x2E), Color.FromRgb(0x3F, 0xB9, 0x8E), Color.FromRgb(0xD9, 0x5B, 0x7A),
        Color.FromRgb(0x9B, 0x7B, 0xE8), Color.FromRgb(0xC9, 0xB0, 0x2C), Color.FromRgb(0x2E, 0xB5, 0xC9), Color.FromRgb(0xA0, 0x7A, 0x55),
    };

    private GraphModel _model = GraphModel.Empty;
    private double[] _x = Array.Empty<double>();
    private double[] _y = Array.Empty<double>();
    private Brush[] _groupBrushes = Array.Empty<Brush>();
    private double _scale = 1;
    private double _offX;
    private double _offY;
    private int _hover = -1;
    private int _dragNode = -1;
    private Point _dragStart;
    private Point _lastMouse;
    private bool _panning;
    private bool _moved;
    private Palette _palette = Palette.Light;

    public GraphCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        ToolTipService.SetInitialShowDelay(this, 200);
    }

    /// <summary>Düğüme tıklandı (not yolu; hayaletse hedef adı ve true).</summary>
    public event Action<GraphNode>? NodeClicked;

    public void SetGraph(GraphModel model, GraphLayout layout, Palette palette)
    {
        _model = model;
        _x = (double[])layout.X.Clone();
        _y = (double[])layout.Y.Clone();
        _palette = palette;
        var groups = model.Nodes.Select(n => n.Group).Distinct(StringComparer.Ordinal).OrderBy(g => g, StringComparer.Ordinal).ToList();
        _groupBrushes = model.Nodes.Select(n =>
        {
            if (n.IsGhost)
            {
                return Freeze(new SolidColorBrush(palette.Ghost));
            }

            return Freeze(new SolidColorBrush(GroupColors[groups.IndexOf(n.Group) % GroupColors.Length]));
        }).ToArray();
        _hover = -1;
        _dragNode = -1;
        _panning = false;
        Fit();
    }

    public void Clear()
    {
        _model = GraphModel.Empty;
        _x = Array.Empty<double>();
        _y = Array.Empty<double>();
        _groupBrushes = Array.Empty<Brush>();
        _hover = -1;
        _dragNode = -1;
        _panning = false;
        InvalidateVisual();
    }

    /// <summary>Bütün grafiği görünür alana sığdırır.</summary>
    public void Fit()
    {
        if (_x.Length == 0 || ActualWidth <= 0 || ActualHeight <= 0)
        {
            InvalidateVisual();
            return;
        }

        double minX = _x.Min(), maxX = _x.Max(), minY = _y.Min(), maxY = _y.Max();
        double w = Math.Max(maxX - minX, 1), h = Math.Max(maxY - minY, 1);
        _scale = Math.Min((ActualWidth - 80) / w, (ActualHeight - 80) / h);
        _scale = Math.Clamp(_scale, 0.05, 4);
        _offX = (ActualWidth - (w * _scale)) / 2 - (minX * _scale);
        _offY = (ActualHeight - (h * _scale)) / 2 - (minY * _scale);
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (sizeInfo.PreviousSize.Width <= 0)
        {
            Fit();
        }
    }

    private double Radius(int i) => 3 + (1.6 * Math.Sqrt(_model.Nodes[i].Degree));

    private Point Screen(int i) => new((_x[i] * _scale) + _offX, (_y[i] * _scale) + _offY);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(_palette.Zemin), null, new Rect(RenderSize));
        int n = _model.Nodes.Count;
        if (n == 0 || _x.Length != n)
        {
            return;
        }

        var edgeColor = _palette.Ghost;
        var edgePen = new Pen(new SolidColorBrush(Color.FromArgb(110, edgeColor.R, edgeColor.G, edgeColor.B)), 1);
        edgePen.Freeze();
        var highlightPen = new Pen(new SolidColorBrush(_palette.Link), 1.6);
        highlightPen.Freeze();

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            foreach (var e in _model.Edges)
            {
                if (e.From == _hover || e.To == _hover)
                {
                    continue;
                }

                ctx.BeginFigure(Screen(e.From), false, false);
                ctx.LineTo(Screen(e.To), true, false);
            }
        }

        geometry.Freeze();
        dc.DrawGeometry(null, edgePen, geometry);

        if (_hover >= 0)
        {
            foreach (var e in _model.Edges.Where(e => e.From == _hover || e.To == _hover))
            {
                dc.DrawLine(highlightPen, Screen(e.From), Screen(e.To));
            }
        }

        var ring = new Pen(new SolidColorBrush(_palette.Yazi), 2);
        ring.Freeze();
        var ghostPen = new Pen(new SolidColorBrush(_palette.Ghost), 1.2);
        ghostPen.Freeze();
        double zoom = Math.Clamp(Math.Sqrt(_scale), 0.5, 1.6);
        for (int i = 0; i < n; i++)
        {
            var p = Screen(i);
            if (p.X < -20 || p.Y < -20 || p.X > ActualWidth + 20 || p.Y > ActualHeight + 20)
            {
                continue;
            }

            double r = Radius(i) * zoom;
            var node = _model.Nodes[i];
            if (node.IsGhost)
            {
                dc.DrawEllipse(null, ghostPen, p, r, r);
            }
            else
            {
                dc.DrawEllipse(_groupBrushes[i], i == _model.CenterIndex || i == _hover ? ring : null, p, r, r);
            }
        }

        bool allLabels = n <= 80 || _scale >= 2.2;
        var labelBrush = new SolidColorBrush(_palette.Yazi);
        var dimBrush = new SolidColorBrush(_palette.Soluk);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (int i = 0; i < n; i++)
        {
            bool important = i == _hover || i == _model.CenterIndex;
            if (!allLabels && !important)
            {
                continue;
            }

            var p = Screen(i);
            if (p.X < -100 || p.Y < -20 || p.X > ActualWidth + 100 || p.Y > ActualHeight + 20)
            {
                continue;
            }

            var node = _model.Nodes[i];
            var text = new FormattedText(node.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), important ? 13 : 11, node.IsGhost ? dimBrush : labelBrush, dpi);
            dc.DrawText(text, new Point(p.X - (text.Width / 2), p.Y + (Radius(i) * zoom) + 2));
        }
    }

    private int HitTest(Point screen)
    {
        int best = -1;
        double bestD = double.MaxValue;
        double zoom = Math.Clamp(Math.Sqrt(_scale), 0.5, 1.6);
        for (int i = 0; i < _model.Nodes.Count && i < _x.Length; i++)
        {
            var p = Screen(i);
            double d = (p - screen).Length;
            if (d <= (Radius(i) * zoom) + 4 && d < bestD)
            {
                best = i;
                bestD = d;
            }
        }

        return best;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        double factor = e.Delta > 0 ? 1.15 : 1 / 1.15;
        double newScale = Math.Clamp(_scale * factor, 0.03, 12);
        _offX = p.X - ((p.X - _offX) * newScale / _scale);
        _offY = p.Y - ((p.Y - _offY) * newScale / _scale);
        _scale = newScale;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        _dragStart = _lastMouse = e.GetPosition(this);
        _moved = false;
        _dragNode = HitTest(_dragStart);
        _panning = _dragNode < 0;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (IsMouseCaptured)
        {
            var delta = p - _lastMouse;
            _lastMouse = p;
            if ((p - _dragStart).Length > 3)
            {
                _moved = true;
            }

            if (_dragNode >= 0 && _dragNode < _x.Length)
            {
                _x[_dragNode] += delta.X / _scale;
                _y[_dragNode] += delta.Y / _scale;
            }
            else if (_panning)
            {
                _offX += delta.X;
                _offY += delta.Y;
            }

            InvalidateVisual();
            return;
        }

        int hover = HitTest(p);
        if (hover != _hover)
        {
            _hover = hover;
            ToolTip = hover >= 0 ? Describe(_model.Nodes[hover]) : null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        if (!_moved && _dragNode >= 0 && _dragNode < _model.Nodes.Count)
        {
            NodeClicked?.Invoke(_model.Nodes[_dragNode]);
        }

        _dragNode = -1;
        _panning = false;
        e.Handled = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_hover >= 0 && !IsMouseCaptured)
        {
            _hover = -1;
            InvalidateVisual();
        }
    }

    private static string Describe(GraphNode n)
        => n.IsGhost
            ? $"{n.Label}\nHenüz yazılmamış · tıklayınca oluşturulur"
            : $"{n.Label}\n{n.Path}\n{n.Backlinks} geri bağlantı · {n.Degree} komşu";

    private static Brush Freeze(Brush b)
    {
        b.Freeze();
        return b;
    }
}
