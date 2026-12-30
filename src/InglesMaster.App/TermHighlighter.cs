using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using InglesMaster.Core;

namespace InglesMaster.App;

/// <summary>
/// Se coloca encima de un cuadro de texto, en la misma celda, y marca lo que tiene significado.
/// No recibe el ratón: los clics y la selección siguen llegando al texto.
/// </summary>
public sealed class TermHighlighter : FrameworkElement
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(
        nameof(Target), typeof(TextBox), typeof(TermHighlighter),
        new PropertyMetadata(null, (d, e) => ((TermHighlighter)d).Attach((TextBox)e.NewValue)));

    private IReadOnlyList<(int Start, int Length)> _terms = [];

    public TermHighlighter() => IsHitTestVisible = false;

    public TextBox? Target
    {
        get => (TextBox?)GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    private void Attach(TextBox box)
    {
        box.TextChanged += (_, _) => Find(box);
        box.SizeChanged += (_, _) => Redraw();
        box.IsVisibleChanged += (_, _) => Redraw();
        box.Loaded += (_, _) => Redraw();
        box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => Redraw()));
        Find(box);
    }

    private void Find(TextBox box)
    {
        _terms = Glossary.FindTerms(box.Text);
        Redraw();
    }

    // Las posiciones de las letras solo se conocen cuando el texto ya está colocado.
    private void Redraw() => Dispatcher.BeginInvoke(InvalidateVisual, DispatcherPriority.Loaded);

    protected override void OnRender(DrawingContext drawing)
    {
        if (Target is not { IsVisible: true } box)
            return;

        // Lo que se ha desplazado fuera de la zona de texto no se dibuja.
        var content = box.Template?.FindName("PART_ContentHost", box) as FrameworkElement ?? box;
        var visible = new Rect(content.TranslatePoint(new Point(), this), content.RenderSize);
        var origin = box.TranslatePoint(new Point(), this);
        var fill = (Brush)FindResource("TermHighlight");

        drawing.PushClip(new RectangleGeometry(visible));

        foreach (var (start, length) in _terms)
        {
            if (start + length > box.Text.Length)
                continue;

            // Un tramo puede partirse entre dos líneas: se dibuja un rectángulo por cada una.
            var line = Rect.Empty;
            for (var i = start; i < start + length; i++)
            {
                var left = box.GetRectFromCharacterIndex(i);
                var right = box.GetRectFromCharacterIndex(i, trailingEdge: true);
                if (left.IsEmpty || right.IsEmpty)
                    continue;

                var letter = new Rect(left.TopLeft, right.BottomRight);
                if (!line.IsEmpty && Math.Abs(line.Top - letter.Top) > 1)
                {
                    Draw(line);
                    line = Rect.Empty;
                }

                line.Union(letter);
            }

            Draw(line);
        }

        drawing.Pop();

        void Draw(Rect area)
        {
            if (area.IsEmpty)
                return;

            area.Offset(origin.X, origin.Y);
            area.Inflate(2, 0);
            drawing.DrawRoundedRectangle(fill, null, area, 4, 4);
        }
    }
}
