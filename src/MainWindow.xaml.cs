using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ScreenRecorderLib;
using Forms = System.Windows.Forms;

namespace VhpRecorder;

public partial class MainWindow : Window
{
    private enum Phase { Ready, Countdown, Starting, Running, Paused, Saving }
    private Phase phase;
    private readonly PreferencesData config = PreferencesData.Load();
    private readonly Stopwatch elapsed = new();
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly Forms.NotifyIcon tray = new();
    private readonly Forms.ToolStripMenuItem trayPause = new("Tạm dừng");
    private readonly Forms.ToolStripMenuItem trayStop = new("Dừng và lưu");
    private Recorder? recorder;
    private ScreenRect? crop;
    private bool initialized, keyRecord, keyPause, exitAfterSave, selecting, closing;
    private string currentPath = "", lastSaved = "", recordHint = "", pauseHint = "";
    private nint handle;
    private CancellationTokenSource? countdown;
    private const int RecordId = 101, PauseId = 102;
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hWnd, int id);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint hWnd, uint affinity);
    private DriveInfo? recordingDrive;
    private long nextSpaceCheck;
    private bool diskLimit;

    public MainWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F1) return;
            e.Handled = true;
            try { OpenItem(Path.Combine(AppContext.BaseDirectory, "HUONG-DAN.txt")); }
            catch (Exception ex) { Warn(ex.Message); }
        };
        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
        Rates.ItemsSource = PreferencesData.Frames.Select(x => $"{x} FPS");
        Rates.SelectedIndex = config.Rate;
        Quality.ItemsSource = new[] { "Tiết kiệm", "Cân bằng", "Cao" };
        Quality.SelectedIndex = config.Quality;
        Delays.ItemsSource = PreferencesData.Seconds.Select(x => x == 0 ? "Tắt" : $"{x} giây");
        Delays.SelectedIndex = config.Delay;
        CursorOn.IsChecked = config.Cursor;
        ClicksOn.IsChecked = config.Clicks;
        AutoHide.IsChecked = config.Minimize;
        Hardware.IsChecked = config.Hardware;
        SystemOn.IsChecked = config.SystemOn;
        MicOn.IsChecked = config.MicOn;
        SavePath.Text = config.Folder;
        SavePath.ToolTip = config.Folder;
        tick.Tick += (_,_) => UpdateClock();
        Loaded += (_,_) =>
        {
            if (initialized) return;
            initialized = true;
            RefreshSources();
            ChangePhase(Phase.Ready);
        };
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)?.AddHook(WindowMessage);
        keyRecord = RegisterHotKey(handle, RecordId, 0x4006, 0x78);
        keyPause = RegisterHotKey(handle, PauseId, 0x4006, 0x79);
        recordHint = keyRecord ? "Ctrl + Shift + F9" : "Phím F9 đang bận";
        pauseHint = keyPause ? "Ctrl + Shift + F10" : "Phím F10 đang bận";
        Shortcut.Text = recordHint;
        HotkeyHelp.Text = $"Quay / dừng: {recordHint}      •      Tạm dừng / tiếp tục: {pauseHint}";
        using var ico = Application.GetResourceStream(new Uri("VHP.ico", UriKind.Relative))!.Stream;
        tray.Icon = new System.Drawing.Icon(ico,32,32);
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Mở VHP - Quay Màn Hình", null, (_,_) => Restore());
        tray.ContextMenuStrip.Items.Add(trayPause);
        tray.ContextMenuStrip.Items.Add(trayStop);
        trayPause.Click += (_,_) => TogglePause();
        trayStop.Click += (_,_) => StopRecording();
        tray.MouseClick += (_,a) => { if (a.Button == Forms.MouseButtons.Left) Restore(); };
    }
    private nint WindowMessage(nint hwnd, int msg, nint param, nint data, ref bool handled)
    {
        if (msg == 0x312 && IsEnabled && !selecting && !closing)
        {
            handled = true;
            if ((int)param == RecordId) MainAction();
            if ((int)param == PauseId) TogglePause();
        }
        return 0;
    }

    private void RefreshSources()
    {
        try
        {
            var monitor = (DisplayList.SelectedItem as MonitorChoice)?.Screen.DeviceName ?? config.Monitor;
            var screens = Forms.Screen.AllScreens.Select((s,i) => new MonitorChoice(s, i+1)).ToList();
            DisplayList.ItemsSource = screens;
            DisplayList.SelectedItem = screens.Find(s => s.Screen.DeviceName == monitor) ??
                screens.Find(s => s.Screen.Primary) ?? screens.FirstOrDefault();
            var playback = Recorder.GetSystemAudioLoopbackDevices().Select(d=>new Device(d.FriendlyName,d.DeviceName));
            var capture = Recorder.GetSystemAudioCaptureDevices().Select(d=>new Device(d.FriendlyName,d.DeviceName));
            FillAudio(Outputs, SystemOn, playback, config.Output);
            FillAudio(Inputs, MicOn, capture, config.Input);
            if (Single.IsChecked == true) RefreshWindows();
            UpdateSummary();
        }
        catch (Exception e) { Warn("Không đọc được thiết bị. Kiểm tra thiết bị và các tính năng đa phương tiện của Windows.\n" + e.Message); }
    }

    private static void FillAudio(ComboBox box, CheckBox toggle, IEnumerable<Device> devices, string? saved)
    {
        var previous = (box.SelectedItem as Device)?.Id ?? saved;
        var list = devices.ToList();
        bool available = list.Count > 0;
        list.Insert(0, new(available ? "Mặc định của Windows" : "Không có thiết bị", ""));
        box.ItemsSource = list;
        var match = list.Find(d => d.Id == previous);
        box.SelectedItem = match ?? list[0];
        toggle.IsEnabled = available;
        if (!available || (!string.IsNullOrEmpty(previous) && match == null)) toggle.IsChecked = false;
        box.IsEnabled = toggle.IsChecked == true;
    }
    private void RefreshWindows()
    {
        var previous = (WindowList.SelectedItem as WindowChoice)?.Handle;
        var windows = Recorder.GetWindows()
            .Where(w=>w.Pid != Environment.ProcessId && w.Handle != handle && !IsIconic(w.Handle) && !string.IsNullOrWhiteSpace(w.Title))
            .OrderBy(w=>w.Title).Select(w => new WindowChoice(w.Title,w.Handle)).ToList();
        if (windows.Count == 0) windows.Add(new("Không có cửa sổ phù hợp. Hãy mở cửa sổ rồi làm mới.",0));
        WindowList.ItemsSource = windows;
        WindowList.SelectedItem = windows.Find(w=>w.Handle == previous) ?? windows[0];
    }
    private void AudioClick(object sender, RoutedEventArgs e)
    {
        Outputs.IsEnabled = SystemOn.IsChecked == true;
        Inputs.IsEnabled = MicOn.IsChecked == true;
    }
    private void ReadOptions()
    {
        config.Monitor = (DisplayList.SelectedItem as MonitorChoice)?.Screen.DeviceName;
        config.Rate = Rates.SelectedIndex;
        config.Quality = Quality.SelectedIndex;
        config.Delay = Delays.SelectedIndex;
        config.Cursor = CursorOn.IsChecked == true;
        config.Clicks = ClicksOn.IsChecked == true;
        config.Minimize = AutoHide.IsChecked == true;
        config.Hardware = Hardware.IsChecked == true;
        config.SystemOn = SystemOn.IsChecked == true;
        config.MicOn = MicOn.IsChecked == true;
        config.Input = (Inputs.SelectedItem as Device)?.Id;
        config.Output = (Outputs.SelectedItem as Device)?.Id;
    }
    private void SaveSettings()
    {
        if (!initialized) return;
        ReadOptions();
        try { config.Save(); }
        catch (Exception e) { Warn("Không lưu được cài đặt.\n" + e.Message); }
    }
    private void TogglePrefs(object sender, RoutedEventArgs e)
    {
        bool open = Preferences.Visibility != Visibility.Visible;
        Sources.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        Preferences.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Gear.Background = open ? Brushes.AliceBlue : Brushes.Transparent;
        if (!open) SaveSettings();
    }
    private void RefreshClick(object sender, RoutedEventArgs e) => RefreshSources();
    private void ModeChanged(object sender, RoutedEventArgs e)
    {
        if (!initialized) return;
        DisplayList.Visibility = Single.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
        WindowList.Visibility = Single.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SelectArea.Visibility = Area.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (Single.IsChecked == true)
        {
            try { RefreshWindows(); } catch (Exception ex) { Warn(ex.Message); }
        }
        UpdateSummary();
    }
    private void DisplayChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized) return;
        crop = null;
        SelectArea.Content = "Khoanh vùng";
        UpdateSummary();
    }
    private void SummaryChanged(object sender, SelectionChangedEventArgs e) => UpdateSummary();
    private void UpdateSummary()
    {
        if (!initialized) return;
        var b = (DisplayList.SelectedItem as MonitorChoice)?.Screen.Bounds;
        string size = Single.IsChecked == true ? "Cửa sổ" : Area.IsChecked == true ?
            (crop == null ? "Chưa chọn vùng" : $"{crop.Width} × {crop.Height}") : $"{b?.Width} × {b?.Height}";
        Summary.Text = $"MP4    •    {Rates.SelectedItem}    •    {size}";
    }
    private void SelectClick(object sender, RoutedEventArgs e) => PickRegion();
    private bool PickRegion()
    {
        if (DisplayList.SelectedItem is not MonitorChoice display) return false;
        selecting = true;
        try
        {
            var picker = new RegionPicker(display.Screen.Bounds);
            Hide();
            if (picker.ShowDialog() != true) return false;
            crop = picker.Selection;
            SelectArea.Content = "Chọn lại vùng";
            UpdateSummary();
            return true;
        }
        finally { Show(); Restore(); selecting = false; }
    }
    private RecordingSourceBase BuildSource()
    {
        if (Single.IsChecked == true)
        {
            if (WindowList.SelectedItem is not WindowChoice w || !IsWindow(w.Handle) || IsIconic(w.Handle))
                throw new InvalidOperationException("Hãy mở cửa sổ cần quay, làm mới danh sách và chọn lại.");
            GetWindowThreadProcessId(w.Handle, out var pid);
#if !SMOKE
            if (pid == Environment.ProcessId) throw new InvalidOperationException("Hãy chọn cửa sổ khác.");
#endif
            return new WindowRecordingSource(w.Handle) { IsCursorCaptureEnabled = config.Cursor };
        }
        if (DisplayList.SelectedItem is not MonitorChoice monitor ||
            !Forms.Screen.AllScreens.Any(s=>s.DeviceName == monitor.Screen.DeviceName && s.Bounds == monitor.Screen.Bounds))
            throw new InvalidOperationException("Màn hình đã thay đổi. Hãy làm mới danh sách và chọn lại.");
        var source = new DisplayRecordingSource(monitor.Screen.DeviceName)
        {
            RecorderApi = RecorderApi.DesktopDuplication, IsCursorCaptureEnabled = config.Cursor
        };
        if (Area.IsChecked == true) source.SourceRect = crop ?? throw new InvalidOperationException("Hãy chọn vùng quay.");
        return source;
    }

    private void ActionClick(object sender, RoutedEventArgs e) => MainAction();
    private async void MainAction()
    {
        if (!initialized || selecting || closing) return;
        if (phase == Phase.Countdown) { countdown?.Cancel(); return; }
        if (phase is Phase.Running or Phase.Paused) { StopRecording(); return; }
        if (phase != Phase.Ready) return;
        try
        {
            if (Area.IsChecked == true && crop == null && !PickRegion()) return;
            if (Preferences.IsVisible) TogglePrefs(this,new RoutedEventArgs());
            ReadOptions();
            Directory.CreateDirectory(config.Folder);
            string root = Path.GetPathRoot(config.Folder)!;
            recordingDrive = root.StartsWith(@"\\") ? null : new DriveInfo(root);
            nextSpaceCheck = 0;
            diskLimit = false;
            if (recordingDrive is { IsReady: true, AvailableFreeSpace: < 104857600 })
                throw new IOException("Ổ lưu video còn dưới 100 MB. Hãy chọn thư mục khác.");
            BuildSource();
            Saved.Visibility = Visibility.Collapsed;
            Restore();
            using var delay = new CancellationTokenSource();
            countdown = delay;
            ChangePhase(Phase.Countdown);
            for (int i=PreferencesData.Seconds[config.Delay]; i>0; i--)
            {
                Status.Text = $"Bắt đầu sau {i} giây";
                await Task.Delay(1000, delay.Token);
            }
            countdown = null;
            ChangePhase(Phase.Starting);
            SetWindowDisplayAffinity(handle, 0x11);
            if (config.Minimize) WindowState = WindowState.Minimized;
            await Task.Delay(320);
            if (exitAfterSave)
            {
                ChangePhase(Phase.Ready);
                Close();
                return;
            }
            var opts = Recording.Options(config, BuildSource());
            currentPath = Path.Combine(config.Folder, $"VHP_{DateTime.Now:yyyy-MM-dd_HH-mm-ss_fff}.mp4");
            if (File.Exists(currentPath)) throw new IOException("Tên tệp đã tồn tại. Hãy thử lại.");
            var session = Recorder.CreateRecorder(opts);
            recorder = session;
            session.OnStatusChanged += (_,a) =>
            {
                var status = a.Status;
                Dispatcher.InvokeAsync(() =>
                {
                    if (recorder != session || phase == Phase.Saving) return;
                    if (status == RecorderStatus.Recording)
                    {
                        ChangePhase(Phase.Running);
                        if (exitAfterSave) StopRecording();
                    }
                    else if (status == RecorderStatus.Paused) ChangePhase(Phase.Paused);
                    else if (status == RecorderStatus.Finishing) ChangePhase(Phase.Saving);
                });
            };
            session.OnRecordingComplete += (_,a) => Dispatcher.InvokeAsync(() => Finish(session,null));
            session.OnRecordingFailed += (_,a) =>
            {
                string failure = a.Error ?? "Không thể ghi video.";
                Dispatcher.InvokeAsync(() => Finish(session,failure));
            };
            session.Record(currentPath);
        }
        catch (OperationCanceledException) { countdown = null; if (!closing) ChangePhase(Phase.Ready); }
        catch (Exception ex) { countdown = null; Finish(recorder,ex.Message); }
    }
    private void PauseClick(object sender, RoutedEventArgs e) => TogglePause();
    private void TogglePause()
    {
        try
        {
            if (phase == Phase.Running) recorder?.Pause();
            else if (phase == Phase.Paused) recorder?.Resume();
        }
        catch (Exception e) { Warn(e.Message); }
    }
    private void StopRecording()
    {
        if (phase is not (Phase.Running or Phase.Paused)) return;
        var before = phase;
        ChangePhase(Phase.Saving);
        try { recorder!.Stop(); }
        catch (Exception e) { exitAfterSave = false; ChangePhase(before); Warn(e.Message); }
    }
    private void Finish(Recorder? session, string? failure)
    {
        if (recorder != session) return;
        recorder = null;
        session?.Dispose();
        SetWindowDisplayAffinity(handle,0);
        var recorded = elapsed.Elapsed;
        ChangePhase(Phase.Ready);
        Restore();
        if (failure == null)
        {
            try
            {
                var info = new FileInfo(currentPath);
                if (!info.Exists || info.Length < 1024) failure = "Video trống hoặc chưa ghi xong.";
                else
                {
                    lastSaved = info.FullName;
                    SavedText.Text = $"Đã lưu {info.Name}   •   {info.Length / 1048576.0:0.0} MB";
                    SavedText.ToolTip = lastSaved;
                    Saved.Visibility = Visibility.Visible;
                    ClockText.Text = FormatTime(recorded);
                    Status.Text = "Đã lưu video";
                }
            }
            catch (Exception e) { failure = e.Message; }
        }
        if (failure != null)
        {
            exitAfterSave = false;
            Warn("Không thể hoàn tất bản quay.\n" + failure + "\n\nKiểm tra nguồn hình, âm thanh, nơi lưu hoặc thử tắt mã hóa phần cứng.");
        }
        if (diskLimit && failure == null && !exitAfterSave)
            Warn("Đã tự dừng và lưu video vì ổ đĩa sắp hết chỗ trống.");
        if (exitAfterSave) Close();
    }

    private void ChangePhase(Phase next)
    {
#if SMOKE
        File.AppendAllText("test.log",$"Phase {next} {recordHint} {initialized}\n");
#endif
        phase = next;
        bool idle = next == Phase.Ready;
        bool active = next is Phase.Running or Phase.Paused;
        Sources.IsEnabled = Preferences.IsEnabled = Gear.IsEnabled = idle;
        PauseButton.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        ActionButton.IsEnabled = idle || active || next == Phase.Countdown;
        ActionText.Text = next switch { Phase.Ready=>"Bắt đầu quay", Phase.Countdown=>"Hủy", Phase.Starting=>"Đang mở…", Phase.Saving=>"Đang lưu…", _=>"Dừng và lưu" };
        RecordSymbol.CornerRadius = new CornerRadius(idle ? 6 : 2);
        Status.Text = next switch { Phase.Ready=>"Sẵn sàng", Phase.Countdown=>"Chuẩn bị", Phase.Running=>"Đang quay", Phase.Paused=>"Đã tạm dừng", Phase.Saving=>"Đang lưu video", _=>"Đang khởi động" };
        Lamp.Fill = next switch { Phase.Ready=>new SolidColorBrush(Color.FromRgb(87,229,180)), Phase.Running=>Brushes.Tomato, _=>Brushes.Gold };
        trayPause.Text = next == Phase.Paused ? "Tiếp tục" : "Tạm dừng";
        PauseButton.Content = trayPause.Text;
        trayPause.Enabled = trayStop.Enabled = active;
        tray.Visible = active || next == Phase.Saving;
        Shortcut.Text = active ? $"Dừng: {recordHint}   •   {trayPause.Text}: {(keyPause ? "Ctrl+Shift+F10" : "phím bận")}" : recordHint;
        if (idle) { elapsed.Reset(); tick.Stop(); }
        else if (next == Phase.Running) { elapsed.Start(); tick.Start(); }
        else elapsed.Stop();
        UpdateClock();
    }
    private static string FormatTime(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    private void UpdateClock()
    {
        string time = FormatTime(elapsed.Elapsed);
        ClockText.Text = time;
        Title = phase == Phase.Ready ? "VHP - Quay Màn Hình" : $"{Status.Text} {time} - VHP";
        if (tray.Visible) tray.Text = Title;
        if (phase != Phase.Running || recordingDrive == null || Environment.TickCount64 < nextSpaceCheck) return;
        nextSpaceCheck = Environment.TickCount64 + 3000;
        try
        {
            if (recordingDrive.AvailableFreeSpace >= 64L * 1024 * 1024) return;
            diskLimit = true;
            StopRecording();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            StopRecording();
        }
    }
    private void Warn(string text)
    {
#if SMOKE
        File.AppendAllText("test.log",text + "\n");
        Environment.Exit(2);
#endif
        Restore();
        MessageBox.Show(this,text,"VHP - Quay Màn Hình",MessageBoxButton.OK,MessageBoxImage.Warning);
    }
    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(config.Folder); OpenItem(config.Folder); }
        catch (Exception ex) { Warn(ex.Message); }
    }
    private void PlayFile(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(lastSaved)) throw new IOException("Video đã được di chuyển hoặc xóa.");
            OpenItem(lastSaved);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
    private static void OpenItem(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    private void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Chọn nơi lưu video", InitialDirectory = config.Folder };
        if (dialog.ShowDialog(this) == true)
        {
            config.Folder = dialog.FolderName;
            SavePath.ToolTip = SavePath.Text = config.Folder;
            SaveSettings();
        }
    }
    private void Restore()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
    private void MinimizeApp(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseApp(object sender, RoutedEventArgs e) => Close();
    private void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && e.OriginalSource is not Button) DragMove();
    }
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (phase == Phase.Countdown) countdown?.Cancel();
        else if (phase != Phase.Ready)
        {
            e.Cancel = true;
            exitAfterSave = true;
            StopRecording();
            return;
        }
        closing = true;
        SaveSettings();
        if (keyRecord) UnregisterHotKey(handle,RecordId);
        if (keyPause) UnregisterHotKey(handle,PauseId);
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();
    }

    private void DrawWave(object sender, SizeChangedEventArgs e)
    {
        var canvas = (Canvas)sender;
        canvas.Children.Clear();
        double width = canvas.ActualWidth, h = canvas.ActualHeight;
        if (width <= 0 || h <= 0) return;
        for (int j=0; j<28; j++)
        {
            double k = j/27.0;
            var curve = new StreamGeometry();
            using (var pen = curve.Open())
            {
                for (int i=0; i<=200; i++)
                {
                    double t=i/200.0;
                    double y=.55 + .14*Math.Sin(9*t-2*k) + (.09+.2*k)*Math.Sin(t*15+3*k+.5)*Math.Sin(t*3.14);
                    Point p = new(width*(.29+.71*t), h*y);
                    if (i==0) pen.BeginFigure(p,false,false); else pen.LineTo(p,true,false);
                }
            }
            curve.Freeze();
            var brush = new LinearGradientBrush();
            brush.StartPoint = new(0,0); brush.EndPoint = new(1,0);
            brush.GradientStops.Add(new(Color.FromArgb(0,38,148,255),0));
            brush.GradientStops.Add(new(Color.FromArgb((byte)(160-75*k),40,(byte)(185-80*k),255),.35));
            brush.GradientStops.Add(new(Color.FromArgb(100,76,111,254),.56));
            brush.GradientStops.Add(new(Color.FromArgb(0,60,110,255),.82));
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = curve, Stroke = brush, StrokeThickness = .85 });
        }
    }
}
