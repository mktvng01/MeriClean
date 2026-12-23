# Phạm vi và cách hiểu kết quả quét

## App cố gắng bao phủ những gì?

Theo yêu cầu hiện tại, phạm vi là ổ cứng cục bộ có thể lớn hơn 10 TB, được chia sẻ cho nhiều thành viên trong nhóm qua mạng. Chế độ đầy đủ cần duyệt các thư mục trong ổ hoặc thư mục người dùng chọn, ghi metadata của mọi file thông thường có thể truy cập, kể cả file ẩn và file hệ thống. Các bộ lọc tuổi hoặc đuôi ảnh/video chỉ quyết định file có xuất hiện trong danh sách source cũ hay không; chúng không thu hẹp danh mục file được liệt kê.

“Đã ghi nhận trong danh mục” khác “đã đọc toàn bộ nội dung”. Báo cáo phải có các bộ đếm riêng cho hai việc này. File có kích thước duy nhất được loại khỏi các nhóm trùng ngay sau khi lập danh mục. Các ứng viên trùng còn phải được so byte trước khi được xem là bản sao có thể dọn.

Các thư mục hệ thống vẫn được bảo vệ ở thao tác dọn. Cho phép đọc một file không có nghĩa app cho phép chọn file đó để xóa.

## Các trường hợp phải được thể hiện trong báo cáo

| Trường hợp | Cách thể hiện |
| --- | --- |
| File thông thường đọc được | Ghi nhận đường dẫn, kích thước, thời gian và thông tin nhận dạng khi lấy được |
| File ẩn hoặc hệ thống | Ghi nhận trong chế độ đầy đủ; bảo vệ khi dọn nếu thuộc vùng hệ thống |
| Thư mục hoặc file không có quyền đọc | Ghi đường dẫn, giai đoạn và lý do; lượt quét có phần chưa đọc được |
| Ổ/thư mục gốc mất kết nối hoặc không tồn tại | Ghi rõ từng nơi đã chọn không thể quét; không âm thầm loại khỏi phạm vi |
| File thay đổi, bị xóa hoặc đổi tên trong lúc quét | Ghi nhận sự thay đổi khi phát hiện; không dùng snapshot cũ để dọn |
| Hard link | Ghi nhận các đường dẫn được phát hiện, tránh tính các liên kết cùng dữ liệu thành nhiều bản có thể thu hồi dung lượng |
| Symlink, junction hoặc điểm gắn ổ | Ghi nhận liên kết và chính sách không đi theo; không tự quét ra ngoài phạm vi đã chọn hoặc đi vào vòng lặp |
| File cloud/offline hoặc reparse chưa được hỗ trợ | Ghi metadata và lý do phần nội dung chưa được xác minh nếu đọc không an toàn hoặc cần tải từ xa |
| File có luồng NTFS phụ (ADS) | Nếu chưa so sánh toàn bộ luồng, không quảng bá là bản trùng đã được xác minh đầy đủ để dọn |
| Thư mục cache đang chứa dữ liệu lượt quét | Nêu rõ đây là phần loại kỹ thuật, nhằm tránh app tự quét dữ liệu nó đang tạo |
| File không thuộc đuôi ảnh/video hoặc chưa đủ tuổi | Có thể vẫn nằm trong danh mục; không có mặt trong kết quả source cũ là hành vi lọc bình thường |

Một lỗi không truy cập được thư mục chỉ xác định được thư mục đó chưa được quét. App không biết bên trong có bao nhiêu file để cộng vào số “file bị bỏ sót”. Báo cáo cần giữ riêng số lỗi thư mục và số lỗi file, thay vì đưa ra số lượng file con không có bằng chứng.

## Khi nào lượt quét được xem là đầy đủ?

Kết thúc tác vụ không đồng nghĩa đọc được mọi thứ. Giao diện và báo cáo cần phân biệt:

- **Đã duyệt xong phạm vi có thể truy cập:** đã đi hết các thư mục theo chính sách được công bố và chưa ghi nhận lỗi đọc.
- **Đã duyệt xong, còn mục chưa kiểm tra:** gặp lỗi quyền truy cập, thiết bị, nội dung thay đổi hoặc trường hợp chưa hỗ trợ.
- **Đã dừng/chưa hoàn tất:** người dùng hủy hoặc tác vụ không thể tiếp tục, ví dụ cơ sở dữ liệu hết chỗ trống.

Ngay cả trường hợp đầu cũng không chứng minh “mọi file tồn tại vào đúng một thời điểm” đã được đọc: ổ đĩa đang hoạt động có thể phát sinh file sau khi app đã đi qua thư mục đó. Lượt quét hiện tại không tạo bản snapshot VSS của toàn ổ. Khi nhóm đang dựng phim qua thư mục chia sẻ, file đang mở, bị đổi tên hoặc thay thế phải được xem là tình huống bình thường cần ghi báo cáo và rà soát lại. Với một thư mục tĩnh, đối chiếu số file kỳ vọng với danh mục giúp kiểm chứng mức bao phủ tốt hơn.

## Source video/ảnh cũ

Source cũ là file có đuôi trong danh sách người dùng chọn và có lần chỉnh sửa cuối **trước thời điểm quét trừ hai năm theo lịch** (hoặc số năm người dùng đã nhập). Ngày tạo, ngày truy cập cuối và ngày quay/chụp trong EXIF không thay thế ngày chỉnh sửa cuối.

Tuổi không chứng minh một source không còn được dự án dựng dùng đến. App hiển thị ứng viên để người dùng xem và chọn; không tự xóa khi quét.

## Ổ lớn và bằng chứng kiểm thử

Giữ metadata, nhóm ứng viên, lựa chọn và nhật ký chi tiết trong cơ sở dữ liệu trên đĩa giúp tránh giữ hàng triệu đối tượng trong RAM. Giao diện cần chỉ nạp từng trang kết quả; nội dung file được đọc bằng buffer có kích thước cố định. Điều này đặt giới hạn tài nguyên có thể kiểm tra, không bảo đảm mọi phần cứng hoặc hệ thống file luôn hoạt động không lỗi.

Kết quả đo cần nói rõ:

- Thử **một triệu bản ghi metadata giả lập** kiểm tra khả năng lưu, truy vấn và phân trang. Nó không chứng minh đã tạo hoặc đọc một triệu file thật.
- File **kích thước logic nhiều TB** có thể là file sparse hoặc chỉ là số trong cơ sở dữ liệu. Không dùng nó để suy ra đã đọc từng ấy TB dữ liệu vật lý.
- Thử trên **file thật** phải công bố số file, số byte thực sự đọc, thời gian, RAM và lỗi quan sát được.
- Không dùng một lượt thử đạt để hứa không bao giờ lỗi hoặc không bao giờ bỏ sót. Khi lỗi xảy ra, yêu cầu là báo đúng, không giấu phần chưa đọc và không dọn từ kết quả chưa được xác minh.

## Cơ sở kỹ thuật

Microsoft ghi rõ danh sách có thể thay đổi giữa lúc tìm và lúc thao tác, đồng thời một số thuộc tính trả về lúc liệt kê có thể chưa cập nhật: [FindFirstFileW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findfirstfilew). Kết thúc bình thường khác với lỗi khác ở [FindNextFileW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findnextfilew).

Luồng phụ cần API riêng: [FindFirstStreamW](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-findfirststreamw). Reparse point có nhiều mục đích ngoài liên kết thư mục, bao gồm dữ liệu lưu từ xa: [Reparse points](https://learn.microsoft.com/en-us/windows/desktop/FileIO/reparse-points).

