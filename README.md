# AERO Beta 0.2

Ứng dụng Windows x64 theo dõi RAM/VRAM và thử nghiệm nén dữ liệu với giao diện Aero Flow.

## Tải Windows

[Tải AERO Beta 0.2 cho Windows x64](downloads/AERO-0.2-Windows-x64.exe)

Sau khi tải, chạy tệp EXE. Có thể dùng nút Download raw file trên GitHub.

## Sử dụng

Mở AERO-Beta-0.2-portable.exe từ một thư mục có quyền ghi. Lần đầu chương trình tạo thư mục AERO-Beta-0.2-runtime và AERO-Beta-0.2-data bên cạnh tệp chạy. Giữ các thư mục này ở cùng vị trí khi dùng.

- Tổng quan hiển thị RAM hệ thống, VRAM riêng do Windows báo cáo và lịch sử 5 phút.
- Làm việc cập nhật mỗi 3 giây. Chơi game cập nhật mỗi 8 giây. Tạm dừng ngừng bộ hẹn giờ.
- Khi bật tự chuyển, một cửa sổ toàn màn hình sẽ kích hoạt chế độ game. Video hoặc ứng dụng toàn màn hình cũng có thể kích hoạt chế độ này. Chọn chế độ thủ công sẽ tắt tự chuyển.
- Hoạt động cho phép thử dữ liệu mẫu hoặc tệp tối đa 64 MiB với LZ4, Zstandard, XPRESS, XPRESS Huffman, LZMS và bộ thử GPU Direct3D 11. Kết quả được khôi phục và so sánh với dữ liệu gốc.
- Đóng cửa sổ sẽ ẩn vào khay theo mặc định. Nhấp đúp biểu tượng khay để mở lại. Có thể thoát từ khay hoặc Cài đặt.
- Cài đặt được lưu trong thư mục dữ liệu cạnh tệp chạy.

## Giới hạn

AERO chỉ nén dữ liệu mà ứng dụng nhận và quản lý trong phòng thử. AERO không nén hay thay đổi RAM/VRAM thuộc game hoặc ứng dụng khác. Chế độ nền theo dõi tài nguyên và điều chỉnh chu kỳ lấy mẫu. Không có cam kết tăng FPS hoặc giảm mức sử dụng RAM toàn hệ thống. Bộ nén GPU thử nghiệm dùng biểu diễn thưa 32 bit, có thể làm dữ liệu khó nén lớn hơn. Nếu Windows không cung cấp bộ đếm GPU, giao diện hiển thị chưa có số liệu.

## Biên dịch

Cần Windows x64, .NET SDK 10 trở lên và Visual Studio C++ Build Tools có Windows SDK. Chạy build.ps1 từ PowerShell. Bộ biên dịch C++ được tìm bằng Visual Studio Installer hoặc có thể đặt đường dẫn vcvars64.bat qua biến AERO_VCVARS. Tệp portable được tạo trong thư mục dự án. Quá trình khôi phục NuGet cần kết nối mạng.

## Kiểm tra

Chạy tệp portable với tham số --self-test theo sau là đường dẫn tệp báo cáo có quyền ghi. Báo cáo gồm 75 phép thử CPU, 15 phép thử GPU và thông tin bộ nhớ. Mã thoát 0 báo kiểm tra đạt. Cần GPU hỗ trợ Direct3D 11 để kiểm tra GPU đạt.

## Thư viện

Giấy phép của K4os.Compression.LZ4, ZstdSharp và .NET được lưu trong AeroBeta/Notices và nhúng vào ứng dụng. Có thể xem trong Cài đặt. Giấy phép cho mã nguồn riêng của AERO chưa được lựa chọn.

## Tình trạng thử nghiệm

Bản beta đã được thử trên máy Windows có NVIDIA GeForce GTX 1060 6 GB. Chưa xác nhận trên mọi cấu hình Windows 10/11 hoặc trong các game thực tế. Tệp chạy chưa được ký bằng chứng thư phát hành.
