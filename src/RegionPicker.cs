using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using ScreenRecorderLib;

namespace VhpRecorder;

internal sealed partial class RegionPicker : Window
{
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    private readonly System.Drawing.Rectangle bounds;
    private readonly Border frame = new() { BorderBrush = Brushes.DeepSkyBlue, BorderThickness = new(2) };
    private readonly TextBlock hint = new()
    {
        Text = "Kéo chuột để chọn vùng quay   •   Esc để hủy", FontSize = 16, Padding = new(14,8,14,8),
        Background = new SolidColorBrush(Color.FromRgb(17,33,64)), Foreground = Brushes.White
    };
    private readonly Canvas layer = new();
    private Point? start;
    public ScreenRect? Selection { get; private set; }

    public RegionPicker(System.Drawing.Rectangle target)
    {
        bounds = target;
        AllowsTransparency = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = new SolidColorBrush(Color.FromArgb(1,0,0,0));
        Cursor = Cursors.Cross;
        Content = layer;
        layer.Children.Add(frame);
        layer.Children.Add(hint);
        Canvas.SetTop(hint, 20);
        Canvas.SetLeft(hint, 20);
        SourceInitialized += (_,_) => Place();
        Loaded += (_,_) => { Place(); Activate(); };
        SizeChanged += (_,_) => Paint(Rect.Empty);
        PreviewKeyDown += (_,e) => { if (e.Key == Key.Escape) DialogResult = false; };
        MouseRightButtonDown += (_,_) => DialogResult = false;
        MouseLeftButtonDown += (_,e) => { start = e.GetPosition(layer); CaptureMouse(); };
        MouseMove += (_,e) => { if (start != null) Update(e.GetPosition(layer)); };
        MouseLeftButtonUp += (_,e) =>
        {
            if (start == null) return;
            Update(e.GetPosition(layer));
            start = null;
            ReleaseMouseCapture();
            if (Selection != null) DialogResult = true;
            else hint.Text = "Chọn vùng tối thiểu 64 × 64 px   •   Esc để hủy";
        };
    }

    private void Place() => SetWindowPos(new WindowInteropHelper(this).Handle, -1, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0);
    private void Paint(Rect r)
    {
        var mask = new GeometryGroup { FillRule = FillRule.EvenOdd };
        mask.Children.Add(new RectangleGeometry(new Rect(0,0,ActualWidth,ActualHeight)));
        if (!r.IsEmpty) mask.Children.Add(new RectangleGeometry(r));
        layer.Background = new DrawingBrush(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(112,7,19,42)),null,mask));
    }
    private void Update(Point point)
    {
        var r = new Rect(start!.Value, new Point(Math.Clamp(point.X,0,ActualWidth),Math.Clamp(point.Y,0,ActualHeight)));
        Paint(r);
        Canvas.SetLeft(frame,r.X); Canvas.SetTop(frame,r.Y);
        frame.Width = r.Width; frame.Height = r.Height;
        var sx = bounds.Width / ActualWidth;
        var sy = bounds.Height / ActualHeight;
        int x = (int)(r.X*sx) & ~1, y = (int)(r.Y*sy) & ~1;
        int width = (int)(r.Width*sx) & ~1, height = (int)(r.Height*sy) & ~1;
        Selection = width >= 64 && height >= 64 ? new ScreenRect(x,y,width,height) : null;
        hint.Text = $"{width} × {height} px   •   Esc để hủy";
        Canvas.SetLeft(hint, Math.Max(0,Math.Min(r.X,ActualWidth-250)));
        Canvas.SetTop(hint, r.Y > 48 ? r.Y-45 : r.Y+6);
    }
}
