# VHP - Quay Màn Hình

![Logo](branding/VHP%20-%20Quay%20Màn%20Hình.png)

Ứng dụng WPF dành cho Windows x64. Bản quyền © VHP Media • lienhe@vhphuoc.io.vn • SĐT 0988474228

![Giao diện](branding/Giao-dien.png)

## Sử dụng

**[Tải bản EXE cho Windows x64](https://github.com/virusphuoc-blip/VHP-Quay-Man-Hinh/releases/latest/download/VHP-Quay-Man-Hinh-win-x64.exe)** · [Xem các phiên bản](https://github.com/virusphuoc-blip/VHP-Quay-Man-Hinh/releases)

Mở tệp EXE trên Windows 10/11 x64 có Media Foundation. EXE chứa .NET Desktop Runtime, thư viện Visual C++ x64 và ScreenRecorderLib. Lần chạy đầu cần khoảng 150 MB trống trong thư mục tạm để tự giải nén. Phiên bản Windows N thiếu tính năng đa phương tiện cần Media Feature Pack của Windows.

Chọn toàn màn hình, một cửa sổ hoặc vùng cần quay. Bật tiếng máy tính, micro hoặc cả hai. Video MP4 mặc định nằm trong thư mục `Videos\VHP` của người dùng.

| Phím tắt | Chức năng |
| --- | --- |
| Ctrl + Shift + F9 | Bắt đầu, hủy đếm ngược hoặc dừng và lưu |
| Ctrl + Shift + F10 | Tạm dừng hoặc tiếp tục |

Nhấn F1 trong cửa sổ chính để mở [hướng dẫn](HUONG-DAN.txt). Các thông báo giấy phép nằm trong thư mục `Notices` cạnh bản hướng dẫn được giải nén.

## Biên dịch

Máy biên dịch dùng .NET SDK 10 x64 và bộ tệp Visual C++ x64 từ thư mục Redist của Visual Studio Build Tools. Chạy `./publish.ps1` để tự tìm các tệp này qua vswhere, khôi phục gói NuGet, biên dịch và đóng gói. Có thể truyền `-CrtDir` hoặc đặt biến `VHP_CRT_DIR` trỏ tới thư mục `x64\Microsoft.VC143.CRT`. Kịch bản kiểm tra đầu ra chỉ gồm một tệp EXE tự chứa. Mã nguồn ứng dụng ở `src`. Dùng `dotnet run --project src` để phát triển.

- `MainWindow.xaml` và `MainWindow.xaml.cs` quản lý giao diện, trạng thái ghi, phím tắt và biểu tượng khay hệ thống.
- `Recording.cs` cấu hình ScreenRecorderLib 7.0.1, mã hóa H.264 qua Media Foundation, âm thanh máy tính và micro.
- `RegionPicker.cs` chuyển tọa độ vùng chọn sang pixel của màn hình đích.
- `branding` lưu logo gốc, ảnh PNG, SVG và ICO. Nếu cần xuất lại biểu tượng, cài gói Python `resvg-py` và chạy `python branding/export.py`.

## Kiểm thử

Chạy `./tests/run.ps1` trên máy Windows với màn hình chính và thiết bị phát âm thanh hoạt động. Thử nghiệm hiện một cửa sổ mẫu màu xanh, phát âm báo ngắn và thu âm thanh máy tính, tắt micro. Nên đóng nội dung riêng tư và tắt âm các ứng dụng khác khi thử. Tệp thử chỉ nằm trong `build/test`. Kiểm tra thêm MP4 bằng công cụ phân tích video nếu cần. Chỉ phát hành bản từ `publish.ps1`.

Ứng dụng sử dụng ScreenRecorderLib 7.0.1 theo giấy phép MIT.
