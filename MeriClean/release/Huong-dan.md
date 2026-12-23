# MeriClean

Ứng dụng Windows bằng tiếng Việt để tìm file trùng và rà soát ảnh/video source dùng dựng clip đã lâu không chỉnh sửa. Chương trình chạy trên máy, không tải nội dung file lên mạng.

## Mở ứng dụng

Mở **`release\MeriClean.exe`**. Không cần cài đặt hay chạy bằng quyền quản trị. Bản này dành cho Windows 10/11 có .NET Framework 4.x.

## Cách sử dụng

1. Chọn ổ đĩa hoặc thư mục muốn rà soát. Danh sách ổ hiển thị dung lượng, loại phân vùng và thông tin ổ vật lý khi Windows cung cấp được.
2. Chọn các chế độ cần dùng: **file trùng** và/hoặc **video / ảnh cũ**. Kiểm tra danh sách phần mở rộng ảnh/video; có thể sửa danh sách để phù hợp với source của bạn.
3. Bắt đầu quét; có thể hủy nếu cần. Chờ quét hoàn tất trước khi dọn.
4. Xem đường dẫn, dung lượng và lần chỉnh sửa cuối của từng kết quả. Không có file nào được chọn sẵn. Với nhóm file trùng, giữ ít nhất một bản.
5. Chọn những file đã kiểm tra rồi dùng thao tác **chuyển vào Thùng rác** và xác nhận danh sách.

**“Source cũ”** trong bản này là file có phần mở rộng nằm trong danh sách bạn chọn và có lần chỉnh sửa cuối cách đây **hơn 2 năm theo lịch**. Ngày tạo file không được dùng. Ví dụ, quét ngày 21/12/2026 thì file sửa trước ngày 21/12/2024 tại thời điểm tương ứng mới đủ điều kiện. Tuổi file không chứng minh rằng file đã hết giá trị sử dụng.

**File trùng** được xác định bằng dung lượng, SHA-256 rồi so sánh trực tiếp nội dung. Tên giống nhau hoặc mã băm giống nhau riêng lẻ chưa đủ để kết luận.

## Dọn và khôi phục

Ứng dụng chỉ hỗ trợ chuyển file trên **ổ cục bộ loại Fixed** vào Thùng rác Windows. Không xóa vĩnh viễn; nếu Windows không thể đưa file vào Thùng rác, ứng dụng báo lỗi hoặc bỏ qua. Việc quét không tự xóa file, không chạy theo lịch và không tự dọn khi khởi động.

Mở **Recycle Bin / Thùng rác** trên Desktop, chọn file rồi **Restore / Khôi phục** khi muốn lấy lại. Chuyển file vào Thùng rác thường **chưa giải phóng dung lượng ngay**. Sau khi kiểm tra các file cần giữ, bạn có thể tự quản lý Thùng rác bằng Windows.

## Giới hạn của bản đầu

- Một ổ vật lý có thể có nhiều phân vùng, ví dụ C: và D:. Đếm phân vùng không phải đếm số ổ vật lý.
- Windows có thể không cung cấp đủ thông tin SSD/HDD, đặc biệt với một số bộ chuyển USB hoặc RAID. Khi đó ứng dụng hiển thị chưa xác định.
- Thư mục hệ thống, thư mục ứng dụng, liên kết tượng trưng/junction và file có hard link được bỏ qua để tránh quét vòng lặp hoặc tính nhầm bản sao. Các vị trí không có quyền truy cập cũng có thể bị bỏ qua.
- File trong vùng bỏ qua không xuất hiện trong kết quả. Lượt quét bị hủy sẽ không cung cấp danh sách có thể dọn; cần quét lại để có kết quả đầy đủ.
- Đường dẫn quá dài có thể bị bỏ qua; chức năng dọn hiện chỉ hỗ trợ đường dẫn dài tối đa 259 ký tự.
- Chương trình rà soát từng file; chưa hiểu quan hệ giữa source và dự án Premiere, After Effects, DaVinci Resolve hoặc phần mềm dựng khác. Hãy kiểm tra dự án trước khi chọn source để dọn.
- Quét nhiều ổ, video lớn hoặc file trên ổ chậm có thể mất thời gian. Giữ ứng dụng mở cho đến khi tác vụ kết thúc.

## Build từ mã nguồn

Mở PowerShell tại thư mục `MeriClean` và chạy:

```powershell
.\build.ps1
```

Script dùng compiler C# có sẵn trong .NET Framework tại thư mục Windows; không cần tải thư viện hay cài .NET SDK. Kết quả là `release\MeriClean.exe`.

Mã nguồn nằm trong `src`, kiểm thử trong `Tests`. Chạy kiểm thử bằng:

```powershell
.\test.ps1
```

Các kiểm thử mặc định dùng dữ liệu giả lập riêng trong `Tests\fixtures` và `test-output\fixture`, không rà soát dữ liệu cá nhân và không chuyển file vào Thùng rác. Bộ kiểm thử khóa file có 9 phép kiểm tra: chặn sửa/xóa bản giữ lại, chặn sửa file đang chuẩn bị dọn, phát hiện nội dung đã đổi dù giữ nguyên thời gian sửa, và giải phóng khóa khi gặp lỗi.

Bộ kiểm thử hiện có 99 phép kiểm tra: scanner (29), dịch vụ Windows (23), khóa bảo vệ khi dọn (9), và đồng bộ chọn file/bảo vệ bản giữ lại trên giao diện (38). Kiểm thử giao diện tạo form ẩn với dữ liệu giả lập, không mở lượt quét thật.

Kiểm thử tích hợp Thùng rác là tùy chọn:

```powershell
.\test.ps1 -IncludeRecycleIntegration
```

Lệnh này tự tạo một file `.txt` rất nhỏ trong `test-output\fixture`, đặt mốc sửa cũ, quét và kiểm tra khóa file rồi chuyển chính file thử đó vào Thùng rác. Khi thành công, file thử được giữ trong Thùng rác Windows; không có file cá nhân nào được dùng. Nếu môi trường hạn chế quyền truy cập Thùng rác, kiểm thử báo chưa thành công và giữ nguyên file thử, không xóa vĩnh viễn.

Tái tạo icon nếu cần:

```powershell
.\tools\Create-Icon.ps1
```
