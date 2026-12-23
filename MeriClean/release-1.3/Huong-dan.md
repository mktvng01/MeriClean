# MeriClean

Ứng dụng Windows bằng tiếng Việt để tìm file trùng và rà soát ảnh/video source dùng dựng clip đã lâu không chỉnh sửa. Chương trình chạy trên máy, không tải nội dung file lên mạng.

## Mở ứng dụng

Mở **`release-1.3\MeriClean.exe`**. Không cần cài đặt hay chạy bằng quyền quản trị. Bản này dành cho Windows 10/11 có .NET Framework 4.x.

## Cách sử dụng

1. Chọn ổ đĩa hoặc thư mục muốn rà soát. Danh sách ổ hiển thị dung lượng, loại phân vùng và thông tin ổ vật lý khi Windows cung cấp được.
2. Chọn **Video / ảnh cũ** nếu muốn lọc theo đuôi file và lần sửa cuối ngay trong lúc lập danh mục. File thiếu ngày hoặc có mốc Windows không hợp lệ được để trống và loại khỏi bộ lọc tuổi.
3. Nhấn **Bắt đầu quét**. App tự dừng sau khi duyệt hết hàng đợi thư mục. Kiểm tra tab **Mục chưa kiểm tra** nếu có phần thiếu quyền. Khi cần đối chiếu nội dung, vào **File trùng** và chọn **Tìm trùng từ danh mục**. App tạo bản sao danh mục để lưu kết quả riêng, cần thêm dung lượng trên ổ lưu danh mục.
4. Xem đường dẫn, dung lượng và lần chỉnh sửa cuối của từng kết quả. Không có file nào được chọn sẵn. Với nhóm file trùng, giữ ít nhất một bản.
5. Chọn những file đã kiểm tra rồi dùng thao tác **chuyển vào Thùng rác** và xác nhận danh sách.

**“Source cũ”** trong bản này là file có phần mở rộng nằm trong danh sách bạn chọn và có lần chỉnh sửa cuối cách đây **hơn 2 năm theo lịch**. Ngày tạo file không được dùng. Ví dụ, quét ngày 21/12/2026 thì file sửa trước ngày 21/12/2024 tại thời điểm tương ứng mới đủ điều kiện. Tuổi file không chứng minh rằng file đã hết giá trị sử dụng.

**File trùng** được nhóm theo dung lượng và SHA-256. Trong tác vụ tìm trùng riêng, mỗi file ứng viên được đọc nội dung tối đa một lần. Khi bạn xác nhận dọn, app so sánh từng byte với bản giữ lại. Tên giống nhau hoặc mã băm giống nhau riêng lẻ chưa đủ để kết luận.

## Dọn và khôi phục

Ứng dụng chỉ hỗ trợ chuyển file trên **ổ cục bộ loại Fixed** vào Thùng rác Windows. Không xóa vĩnh viễn; nếu Windows không thể đưa file vào Thùng rác, ứng dụng báo lỗi hoặc bỏ qua. Việc quét không tự xóa file, không chạy theo lịch và không tự dọn khi khởi động.

Mở **Recycle Bin / Thùng rác** trên Desktop, chọn file rồi **Restore / Khôi phục** khi muốn lấy lại. Chuyển file vào Thùng rác thường **chưa giải phóng dung lượng ngay**. Sau khi kiểm tra các file cần giữ, bạn có thể tự quản lý Thùng rác bằng Windows.

## Quét ổ lớn trong bản 1.3

App lưu danh mục từng lượt quét tại %LOCALAPPDATA%\MeriClean\Scans. Tab **Tất cả file** hiển thị 500 dòng mỗi trang. Tab **Mục chưa kiểm tra** ghi đường dẫn và lý do. Bạn có thể xuất danh mục và các mục này ra CSV.

Khi liệt kê, dung lượng là tổng kích thước file phát hiện. Trong lúc tìm file trùng, dòng chính vẫn hiện số file và tổng kích thước trong danh mục. Dòng phụ hiển thị lượng dữ liệu thực tế đã đọc để băm. File có kích thước duy nhất đã được loại khỏi nhóm trùng ngay khi lập danh mục.

Sau 10 giây chưa nhận được tiến độ, giao diện báo thời gian chờ. Có thể bấm **Dừng tác vụ** cả khi tiến trình quét bị kẹt. Nếu không nhận được tiến độ liên tục trong 15 phút, app dừng lượt quét và đánh dấu chưa hoàn tất. Bạn có thể mở lại danh mục đã lưu để xem các mục đã ghi. Một lượt quét mới sẽ duyệt lại từ đầu.

App duyệt file ẩn, đường dẫn dài và các thư mục hệ thống mà tài khoản Windows đọc được. Thư mục đang ghi chỉ mục, thư mục thiếu quyền và các liên kết được ghi rõ trong báo cáo. App không đi theo junction sang ổ khác. Khi không truy cập được thư mục, số file bên trong chưa xác định. Các file có hard link dùng chung dữ liệu được bảo vệ khi dọn. Chức năng dọn hỗ trợ đường dẫn tối đa 259 ký tự.

Vì team có thể sửa file trong khi quét, kết quả phản ánh các thời điểm đọc khác nhau. App kiểm tra lại file trước khi dọn. Dữ liệu video và ảnh cũ vẫn có thể đang được một dự án sử dụng.

## Nhật ký và sức khỏe ổ đĩa

MeriClean lưu nhật ký từ bản 1.3 tại %LOCALAPPDATA%\MeriClean\history.log. App hiển thị tối đa 3.000 dòng gần nhất lúc khởi động. Nút lưu nhật ký xuất toàn bộ lịch sử đã ghi. Các lượt cũ còn file catalog.sqlite có thể mở lại từ thư mục Scans.

Trong **Sức khỏe ổ đĩa**, chọn **Đọc lại chỉ số** để cập nhật. Mức hao mòn là thông số tuổi thọ đã sử dụng do SSD báo. Tốc độ đọc ghi và hàng đợi thể hiện tải tại lúc đo. Với RAID, trạng thái Windows áp dụng cho cả cụm. Dấu — biểu thị chỉ số chưa có dữ liệu. Tỷ lệ sức khỏe theo Sentinel chỉ xuất hiện khi Hard Disk Sentinel chia sẻ dữ liệu qua WMI và app ghép đúng thiết bị.

## Build từ mã nguồn

Mở PowerShell tại thư mục `MeriClean` và chạy:

```powershell
.\build.ps1
```

Script dùng compiler C# có sẵn trong .NET Framework tại thư mục Windows; không cần tải thư viện hay cài .NET SDK. Kết quả là `release-1.3\MeriClean.exe`.

Mã nguồn nằm trong `src`, kiểm thử trong `Tests`. Chạy kiểm thử bằng:

```powershell
.\test.ps1
```

Các kiểm thử mặc định dùng dữ liệu giả lập riêng trong `Tests\fixtures` và `test-output\fixture`, không rà soát dữ liệu cá nhân và không chuyển file vào Thùng rác. Bộ kiểm thử khóa file có 9 phép kiểm tra: chặn sửa/xóa bản giữ lại, chặn sửa file đang chuẩn bị dọn, phát hiện nội dung đã đổi dù giữ nguyên thời gian sửa, và giải phóng khóa khi gặp lỗi.

Bộ kiểm thử chạy EXE trên danh mục vượt 3,44 TB bằng file thưa, kiểm tra file tăng kích thước trong lúc đọc, file bị khóa và tiến trình mô phỏng treo I/O. Lệnh .\test.ps1 -Stress chạy thêm bài kiểm thử danh mục một triệu bản ghi.

Kiểm thử tích hợp Thùng rác là tùy chọn:

```powershell
.\test.ps1 -IncludeRecycleIntegration
```

Lệnh này tự tạo một file `.txt` rất nhỏ trong `test-output\fixture`, đặt mốc sửa cũ, quét và kiểm tra khóa file rồi chuyển chính file thử đó vào Thùng rác. Khi thành công, file thử được giữ trong Thùng rác Windows; không có file cá nhân nào được dùng. Nếu môi trường hạn chế quyền truy cập Thùng rác, kiểm thử báo chưa thành công và giữ nguyên file thử, không xóa vĩnh viễn.

Tái tạo icon nếu cần:

```powershell
.\tools\Create-Icon.ps1
```


