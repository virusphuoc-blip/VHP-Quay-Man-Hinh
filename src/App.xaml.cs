using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace VhpRecorder;

public partial class App : Application
{
#if PORTABLE_BUILD
    public App()
    {
        // IncludeAllContentForSelfExtract places the CRT beside the extracted assembly.
        // Preload by absolute path before WPF constructs the recorder window.
        try
        {
            string[] libraries = ["vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "concrt140.dll"];
            foreach (string name in libraries)
                NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, name));
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException)
        {
            MessageBox.Show("Không thể mở thư viện tích hợp. Hãy kiểm tra quyền ghi thư mục tạm và sao chép lại tệp EXE.\n\n" +
                ex.Message, "VHP - Quay Màn Hình", MessageBoxButton.OK, MessageBoxImage.Error);
            Environment.Exit(1);
        }
    }
#endif
}
