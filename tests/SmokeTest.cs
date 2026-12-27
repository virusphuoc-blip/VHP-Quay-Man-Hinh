using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Media;
using ScreenRecorderLib;

namespace VhpRecorder;
internal static class SmokeTest
{
    [STAThread]
    public static void Main()
    {
        var app = new App();
        app.InitializeComponent();

        app.Startup += (_,_) => {
        app.Dispatcher.InvokeAsync(async () => { await Task.Delay(500); var main = (MainWindow)app.MainWindow;
            try { await main.RunTest(); }
            catch (Exception ex) { File.AppendAllText("test.log",ex.ToString()); Environment.Exit(1); }
        });
        }; app.Run();
    }
}

public partial class MainWindow
{
    void Snapshot(string name)
    {
        UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(this);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bitmap));
        using var f = File.Create(name+".png");
        enc.Save(f);
    }
    public async Task RunTest()
    {
        await Task.Delay(500);
        void Log(string msg) => File.AppendAllText("test.log",DateTime.Now.ToString("HH:mm:ss.fff")+" "+msg+"\n");
        Log($"Loaded {ActualWidth}x{ActualHeight} recordKey={keyRecord} pauseKey={keyPause}");
        SystemOn.IsChecked = true;
        MicOn.IsChecked = false;
        Outputs.SelectedIndex = 0;
        AudioClick(this,new());
        config.Folder = Directory.GetCurrentDirectory();
        SavePath.Text = @"C:\Users\VHP\Videos\VHP";
        Snapshot("Main");
        TogglePrefs(this,new());
        await Task.Delay(250);
        Snapshot("Options");
        initialized=false;
        TogglePrefs(this,new());
        initialized=true;
        Log($"Hint {recordHint} {Shortcut.Text} {Shortcut.ActualWidth} by {Shortcut.ActualHeight}");
        if (Environment.GetCommandLineArgs().Contains("layout")) { initialized = false; Close(); return; }

        Rates.SelectedIndex = 2;
        Delays.SelectedIndex=1;
        bool handled=false;
        WindowMessage(handle,0x312,RecordId,0,ref handled);
        await Until(Phase.Countdown);
        MainAction();
        await Until(Phase.Ready);
        var panel = new TextBlock { Text="VHP • THỬ QUAY", FontSize=38, Foreground=Brushes.White,
            VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center };
        var sample = new Window { Title = "VHP Test", Width=720, Height=440, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
            Left=20,Top=20,Topmost=true, Background=Brushes.RoyalBlue, Content=panel };
        sample.Show();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(100) };
        int count=0;
        timer.Tick += (_,_) => panel.Text = "VHP • TEST    " + (++count);
        timer.Start();
        await Task.Delay(300);
        var hwnd = new WindowInteropHelper(sample).Handle;
        Log("Selecting"); Single.IsChecked=true; Log("Selected");
        WindowList.ItemsSource = new WindowChoice[]{new("VHP Test",hwnd)};
        WindowList.SelectedIndex = 0;
        Delays.SelectedIndex=0;
        AutoHide.IsChecked=true;
        async Task Until(Phase p)
        {
            for(int i=0;i<120 && phase!=p;i++) await Task.Delay(100);
            Log($"Wanted {p} actual {phase} t={elapsed.Elapsed.TotalSeconds} {currentPath}");
            if (phase!=p) throw new InvalidOperationException("Timeout");
        }
        MainAction();
        await Until(Phase.Running);
        await Task.Delay(650);
        using var testTone = new SoundPlayer("tone.wav");
        testTone.Play();
        await Task.Delay(1250);
        WindowMessage(handle,0x312,PauseId,0,ref handled);
        await Until(Phase.Paused);
        await Task.Delay(900);
        TogglePause();
        await Until(Phase.Running);
        await Task.Delay(1600);
        WindowMessage(handle,0x312,RecordId,0,ref handled);
        await Until(Phase.Ready);
        Snapshot("Saved");
        DisplayList.SelectedItem = DisplayList.Items.OfType<MonitorChoice>().First(s=>s.Screen.Primary);
        SystemOn.IsChecked = false;
        Full.IsChecked = true;
        sample.Left=0;
        sample.Top=0;
        sample.Width=SystemParameters.PrimaryScreenWidth;
        sample.Height=SystemParameters.PrimaryScreenHeight;
        await Task.Delay(400);
        var selected = (MonitorChoice)DisplayList.SelectedItem;
        var bounds = selected.Screen.Bounds;
        var bottom = sample.PointToScreen(new Point(sample.ActualWidth,sample.ActualHeight));
        if (bottom.X < bounds.Width || bottom.Y < bounds.Height) throw new Exception("Screen not covered.");
        MainAction();
        await Until(Phase.Running);
        await Task.Delay(1200);
        StopRecording();
        await Until(Phase.Ready);
        Area.IsChecked=true;
        var select = new RegionPicker(bounds);
        select.ContentRendered += async (_,_) => {
            await Task.Delay(150);
            Log($"Picker {select.ActualWidth} {select.ActualHeight}");
            select.TestDrag();
        };
        if (select.ShowDialog()!=true || select.Selection?.Width!=640 || select.Selection.Height!=360)
            throw new Exception("Picker failed");
        crop = select.Selection;
        Rates.SelectedIndex = 0;
        MainAction();
        await Until(Phase.Running);
        await Task.Delay(1800);
        initialized = false;
        Close();
        await Until(Phase.Ready);
        timer.Stop();
        Log("PASS");
        sample.Close();
    }
}
internal sealed partial class RegionPicker
{
    public void TestDrag()
    {
        start = new Point(60*ActualWidth/bounds.Width,60*ActualHeight/bounds.Height);
        Update(new Point(700.1*ActualWidth/bounds.Width,420.1*ActualHeight/bounds.Height));
        DialogResult = true;
    }
}
