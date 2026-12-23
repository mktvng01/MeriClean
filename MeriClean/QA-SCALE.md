# Tiêu chí kiểm tra lượt quét lớn

Tài liệu này phân biệt tiêu chí cần đạt với kết quả đã đo. Không dùng số lượng bản ghi giả lập hoặc dung lượng logic để tuyên bố đã đọc từng ấy file hoặc từng ấy TB trên ổ thật.

## Ý nghĩa của phạm vi đầy đủ

- Liệt kê mọi tên file thông thường có thể truy cập trong các thư mục đã chọn, kể cả file ẩn/hệ thống khi bật phạm vi đó.
- Thư mục không truy cập được phải tạo một mục lỗi riêng. Không suy ra số file con bị bỏ qua nếu chưa thể liệt kê thư mục.
- Tách số file đã liệt kê, số file đọc được metadata và số file đã đọc nội dung để kiểm tra trùng.
- Tách file không khớp bộ lọc ảnh/video khỏi file không đọc được. Không khớp bộ lọc tuổi/đuôi không phải lỗi quét.
- Liệt kê tên hard link như các đường dẫn được phát hiện; không tính chúng thành các bản sao có thể thu hồi dung lượng độc lập.
- Ghi rõ các đường dẫn liên kết, điểm gắn ổ và file cloud chưa có nội dung cục bộ. Không tự đi theo liên kết ra ngoài ổ đã chọn hoặc lặp vô hạn.
- Lượt quét trên ổ đang được dùng không phải ảnh chụp tại một thời điểm. File mới xuất hiện sau khi đi qua thư mục có thể cần lượt quét tiếp theo.
- File có luồng dữ liệu NTFS phụ cần được phát hiện hoặc ghi rõ giới hạn. So sánh phần dữ liệu mặc định chưa xác nhận toàn bộ các luồng của file giống nhau.

Một lượt quét gặp lỗi quyền truy cập, lỗi thiết bị, thư mục bị loại, nội dung thay đổi hoặc bị hủy không được gắn nhãn “đã quét đủ mọi file”. Báo cáo cần lưu đường dẫn, giai đoạn và lý do; bộ đếm lỗi không bị giới hạn bởi số dòng xem trước trong giao diện.

## Ma trận kiểm tra chức năng

| Trường hợp | Kết quả cần kiểm tra |
| --- | --- |
| File trùng tên nhưng khác nội dung; cùng kích thước nhưng khác byte | Không kết luận trùng chỉ từ tên hoặc kích thước |
| Nội dung giống nhau nhưng tên/đuôi khác nhau | Cùng nhóm sau khi xác minh byte |
| Ảnh/video đúng mốc 2 năm và trước mốc một đơn vị thời gian | Dùng điều kiện “trước”, không dùng ngày tạo hoặc làm tròn theo năm |
| Tên tiếng Việt, Unicode, đường dẫn trên 260 ký tự | Có trong danh mục; nếu thao tác dọn chưa hỗ trợ thì báo riêng |
| File 0 byte, file ẩn/hệ thống, file chỉ đọc | Không bị mất khỏi danh mục vì các thuộc tính này |
| Hard link, junction lặp vòng, symlink ra ổ khác | Đếm/ghi lại đúng, không vòng lặp hoặc tính nhầm dung lượng |
| File có ADS giống dữ liệu mặc định nhưng khác luồng phụ | Không cho dọn như bản trùng đã xác minh đầy đủ |
| File bị khóa hoặc xóa/sửa/đổi tên trong lúc quét | Ghi lỗi hoặc thay đổi; không trả kết quả có thể dọn từ snapshot cũ |
| Một thư mục mất quyền đọc | Những thư mục khác vẫn được quét; trạng thái tổng là có phần chưa đọc được |
| Mất kết nối USB/NAS hoặc ổ chứa cơ sở dữ liệu đầy | Tác vụ dừng/báo chưa hoàn tất; giữ thông tin lỗi và không tự dọn |
| Hủy khi liệt kê, băm, so byte, xây chỉ mục, hiển thị trang | Không treo giao diện; không cho dọn kết quả chưa hoàn tất |
| Chọn cùng file tại tab trùng và tab ảnh/video | Một lựa chọn chung, một thao tác dọn |
| Bản giữ lại bị sửa hoặc xóa trước khi dọn | Bỏ qua bản dư; không làm mất bản duy nhất |

## Ma trận tải lớn

| Thử nghiệm | Mục tiêu | Cần công bố |
| --- | --- | --- |
| 1 triệu bản ghi metadata được sinh theo luồng | Cơ sở dữ liệu và phân trang không giữ mọi bản ghi trong RAM | Số bản ghi, thời gian, RAM đỉnh, kích thước DB; ghi rõ không tạo 1 triệu file thật |
| Nhiều bản ghi cùng kích thước | Nhóm kích thước không biến thành danh sách khổng lồ trong RAM | RAM đỉnh trong giai đoạn chọn ứng viên |
| Nhiều kết quả trùng/ảnh cũ | Giao diện chỉ nạp một trang; chọn/bỏ chọn không duyệt toàn bộ kết quả mỗi lần | Kích thước trang, độ trễ truy vấn; số hàng thực sự nạp |
| 10.000+ file thật kích thước nhỏ | Kiểm tra luồng liệt kê, native handles và xử lý lỗi thật | Số file tạo/đọc, số lỗi, thời gian, handle/RAM đầu-cuối |
| File dung lượng lớn được tạo theo luồng | Đọc theo buffer cố định; hủy hoạt động giữa lúc đọc | Số byte thực sự ghi/đọc và thời gian dừng, không dùng file sparse để suy tốc độ ổ thật |
| Kích thước logic vượt 32 bit trong DB | Không tràn số ở các bộ đếm dung lượng | Tổng byte tính bằng 64 bit, giới hạn khi tổng vượt Int64 |

Kiểm thử dữ liệu nhiều không chứng minh không thể xảy ra lỗi. Bằng chứng hữu ích là giới hạn bộ nhớ có thể quan sát, không bỏ qua lỗi, có thể hủy tác vụ và không biến một lượt quét thiếu thành danh sách được dọn.

## Cơ sở kỹ thuật

Microsoft nêu rõ danh sách file có thể thay đổi giữa lúc liệt kê và lúc thao tác; lỗi kết thúc bình thường của FindNextFile khác lỗi thiết bị/quyền truy cập. Xem [FindFirstFileW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findfirstfilew) và [FindNextFileW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findnextfilew).

Các luồng dữ liệu phụ của file cần API riêng để liệt kê: [FindFirstStreamW](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-findfirststreamw). Reparse point còn được dùng cho dữ liệu lưu từ xa, không chỉ symlink: [Reparse points](https://learn.microsoft.com/en-us/windows/desktop/FileIO/reparse-points).
