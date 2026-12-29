using System.Windows;
using System.Windows.Media;
using Moji.Core;

namespace Moji.App;

public sealed class NativeIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(NativeIcon), new FrameworkPropertyMetadata("Document", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(nameof(Foreground), typeof(Brush), typeof(NativeIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Brush? Foreground { get => (Brush?)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    private static readonly Dictionary<string, Geometry> Paths = IconPaths.Data.ToDictionary(p => p.Key, p => { var geometry = Geometry.Parse(p.Value); geometry.Freeze(); return geometry; });
    protected override void OnRender(DrawingContext dc)
    {
        var brush = Foreground ?? Ui.Resource("Ink");
        var size = Math.Min(ActualWidth,ActualHeight); dc.PushTransform(new TranslateTransform((ActualWidth-size)/2,(ActualHeight-size)/2));
        dc.PushTransform(new ScaleTransform(size/24,size/24));
        var pen = new Pen(brush, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(Kind=="PinFilled"?brush:null, pen, Paths.GetValueOrDefault(Kind,Paths["Document"])); dc.Pop();
        dc.Pop();
    }
    public static string ForNotebook(Notebook book)=>IconPaths.Data.ContainsKey(book.Icon)?book.Icon:ForMode(book.Mode);
    public static string ForMode(NoteMode mode) => mode switch { NoteMode.Prompt => "Prompt", NoteMode.Password => "Lock", _ => "Document" };
}

public sealed class NotebookCover : FrameworkElement
{
    public NoteMode Mode { get; set; }
    public string CoverColor { get; set; } = "#75876D";
    public string CoverColorEnd { get; set; } = "";
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 44 || ActualHeight < 44) return;
        var first = NotebookAppearance.Parse(CoverColor);
        var last = string.IsNullOrWhiteSpace(CoverColorEnd) ? first : NotebookAppearance.Parse(CoverColorEnd);
        var ink = NotebookAppearance.Mix(NotebookAppearance.Mix(first, last, .5), Colors.Black, .16);
        var face = new Rect(1, 1, ActualWidth - 2, ActualHeight - 9);
        var radius = Math.Min(16, face.Width * .098);
        var edge = new SolidColorBrush(ink);

        // The paper edge, binding and bookmark scale independently from the cover title.
        dc.DrawRoundedRectangle(edge, null, new Rect(1, 8, face.Width, face.Height), radius, radius);
        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(219, 222, 232), Colors.White, 90),
            null, new Rect(3, 6, face.Width - 4, face.Height), radius, radius);
        var color = new LinearGradientBrush(
            NotebookAppearance.Mix(first, Colors.White, .78),
            NotebookAppearance.Mix(last, Colors.White, .40), new Point(.18, 0), new Point(.8, 1));
        dc.DrawRoundedRectangle(color, new Pen(new SolidColorBrush(Color.FromArgb(105, ink.R, ink.G, ink.B)), 1), face, radius, radius);
        dc.PushClip(new RectangleGeometry(face, radius, radius));
        var spine = new LinearGradientBrush(Color.FromArgb(64, ink.R, ink.G, ink.B), Color.FromArgb(22, 255, 255, 255), 0);
        dc.DrawRectangle(spine, null, new Rect(1, 0, 12, face.Height + 1));
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(105, ink.R, ink.G, ink.B)), 1),
            new Point(12, 0), new Point(12, ActualHeight));
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(185, 255, 255, 255)), 1),
            new Point(13, 0), new Point(13, ActualHeight));
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)), 1),
            new Rect(2, 2, face.Width - 2, face.Height - 2), radius - 1, radius - 1);
        var x = face.Right - 31;
        var tab = Geometry.Parse(FormattableString.Invariant($"M{x},0 h13 v29 l-6.5,-5 -6.5,5 Z"));
        dc.DrawGeometry(edge, null, tab);
        dc.Pop();
    }
}
