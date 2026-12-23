# MeriClean · Hướng dẫn sử dụng và tài liệu kỹ thuật

**MeriClean 1.3.2** · Mở `release-1.3.2\MeriClean.exe`. Phiên bản này dùng quy trình quét hai bước của 1.3. Các mô tả của bản 1.4 đã gỡ được giữ lại để tra cứu lịch sử.

### Hard Link trong bản 1.3.2

1. Bấm **Bắt đầu quét** để tạo danh mục mới. Danh mục cũ giữ phân loại của bản đã quét. Tab **08 Hard Link** hiển thị các đường dẫn cùng trỏ đến một file. Hard Link hợp lệ không còn tạo dòng lỗi chỉ vì có nhiều tên.
2. Nhấp đúp vào dòng để xem các tên cùng dùng dữ liệu, số tên đã thấy so với số Windows báo, dung lượng chung và số byte dự kiến thu hồi. Ví dụ **2/3** có nghĩa là còn một tên chưa thấy hoặc đã chuyển đi.
3. Vào **File trùng → Tìm trùng từ danh mục** để so với các bản độc lập. Nếu A và B dùng chung dữ liệu 10 GB, còn C là bản sao riêng 10 GB, tổng theo đường dẫn là 30 GB. Sau khi gộp Hard Link còn 20 GB. Chọn A thu hồi 0 GB. Chọn cả A và B, giữ C, dự kiến thu hồi 10 GB sau khi làm trống Thùng rác.
4. **Chọn từng đường dẫn cần dọn.** Lệnh chọn hàng loạt bỏ qua Hard Link. Nếu chưa có bản sao độc lập đã xác minh, phải còn ít nhất một đường dẫn khác trong danh mục có thể kiểm tra được. Nếu nhiều tên cùng trỏ đến bản được giữ của một nhóm trùng, tất cả tên của bản đó được bảo vệ.
5. Chọn **Chuyển vào Thùng rác**. Xem từng nhóm tên sẽ chuyển và giữ, kiểm tra các dự án dùng đường dẫn đó, rồi xác nhận tổng. Hủy tại bước xem trước sẽ dừng trước khi chuyển bất kỳ file nào. Chỉ hỗ trợ dọn trên ổ cục bộ Fixed. Nếu phát hiện thay đổi danh tính, số liên kết hoặc nội dung không còn khớp bản giữ lại, app bỏ qua file liên quan.

**Cách tính** · Gộp theo số sê-ri ổ và mã file Windows. Cộng kích thước logic một lần cho mỗi đối tượng dữ liệu. Nếu chưa chọn đủ số tên Windows báo thì dung lượng thu hồi của nhóm liên kết đó là 0. Dung lượng thực tế còn phụ thuộc nén, file thưa, cách phân bổ khối và việc làm trống Thùng rác. Không chọn cùng một vùng dữ liệu qua cả ổ cục bộ và ổ mạng.

### Sao chép đường dẫn

Tại **File trùng**, **Video / ảnh cũ**, **Tất cả file**, **Hard Link** hoặc **Mục chưa kiểm tra**, chọn một dòng và nhấn **Ctrl+C**. Hoặc nhấp chuột phải trên dòng cần sao chép rồi chọn **Sao chép đường dẫn**. Dán bằng **Ctrl+V**. App lấy nguyên đường dẫn kể cả phần bị khuất, giữ dấu tiếng Việt và đường dẫn mạng. Bạn không cần đánh dấu file để dọn.

### Theo dõi ổ đĩa

Khi mở **Sức khỏe ổ đĩa**, app đọc ngay và tự cập nhật theo chu kỳ 3 giây. Xem [cách đọc chỉ số](#suc-khoe).

MeriClean giúp nhóm dựng phim rà soát file trùng và tìm **source** là video, ảnh hoặc tư liệu đồ họa dùng làm clip. Ứng dụng chạy trên Windows, xử lý tại máy và chỉ chuyển file vào Thùng rác khi người dùng xác nhận.

| Bạn cần làm gì? | Đọc phần |
| --- | --- |
| Dùng bản đã phát hành | [Mở app và xem kết quả](#su-dung) · [Dọn và khôi phục](#don-file) |
| Tra cứu bản 1.4 đã gỡ | [Quét một lần và phân loại](#quy-uoc) · [Xử lý ngày sửa](#ngay-sua) · [Cột Lý do](#ly-do) |
| Đối chiếu dung lượng hoặc xử lý quét chậm | [Phạm vi, bộ đếm và điều kiện dừng](#pham-vi) |
| Xem lịch sử hoặc chỉ số thiết bị | [Nhật ký, danh mục và CSV](#du-lieu) · [Sức khỏe ổ đĩa](#suc-khoe) |
| Bảo trì dự án | [Công nghệ và kiến trúc](#ky-thuat) · [Biên dịch và kiểm thử](#kiem-thu) · [Lịch sử và quy trình phát hành](#phat-hanh) |

<a id="quy-uoc"></a>

## 1. Lịch sử quy ước bản 1.4 đã gỡ

Trong bản 1.3, sau khi lập danh mục, vào **File trùng** và nhấn **Tìm trùng từ danh mục** để kiểm tra nội dung.

| Nội dung | Bản 1.3 | Bản 1.4 |
| --- | --- | --- |
| Bắt đầu quét | Lập danh mục, sau đó người dùng yêu cầu tìm trùng riêng | Bấm **Bắt đầu quét** một lần để nhận cả hai nhóm kết quả. Bỏ nút **Tìm trùng từ danh mục**. |
| Source thiếu hoặc sai ngày sửa | Để trống ngày và loại khỏi danh sách cũ | Để trống ngày và **vẫn hiển thị trong Video / ảnh cũ** để người dùng xem xét. |
| Mục chưa kiểm tra | Có cột **Lý do / phạm vi chưa kiểm tra** và trường **Lý do** trong CSV. Một số dòng chỉ chứa thông báo kỹ thuật. | Dùng cột riêng **Lý do**. Mỗi dòng phải giải thích vướng mắc, phần chưa xác minh và cách can thiệp. |
| Tài liệu | Mỗi gói có một bản `Huong-dan.md` riêng | Chỉ duy trì hướng dẫn tổng này. Giữ nguyên các bản đã phát hành để tra cứu. |

### 1.1. Một lần bấm, một lượt duyệt, nhiều nhóm kết quả

1. Người dùng chọn ổ hoặc thư mục, kiểm tra đuôi source và mốc tuổi rồi bấm **Bắt đầu quét**. Ứng dụng ghi nhận phạm vi, bộ lọc và thời điểm bắt đầu cho cả lượt.
2. Duyệt cây thư mục đúng một lượt. Ghi mỗi đường dẫn một lần vào **Tất cả file**, kể cả khi người dùng chọn cả thư mục cha và thư mục con. Bộ lọc video/ảnh chỉ ảnh hưởng đến việc phân loại.
3. Khi hết hàng đợi thư mục, **dừng liệt kê**. Tự dùng cùng danh mục để hoàn tất phân loại source, chọn các file cùng kích thước cần đọc nội dung và nhóm các bản trùng. Không duyệt lại cây thư mục, không chờ người dùng bấm thêm, không tự khởi động lượt mới.
4. Sau khi xử lý hết các ứng viên và lưu kết quả, ứng dụng tự kết thúc tác vụ. **File trùng** hiển thị các nhóm trùng, **Video / ảnh cũ** hiển thị source cần xem lại, **Mục chưa kiểm tra** giải thích những phần còn thiếu. Chỉ hiển thị số 0 cho nhóm không có kết quả khi đã kiểm tra xong. Nếu bị gián đoạn, ghi rõ phần chưa hoàn tất.
5. Một file có thể xuất hiện ở cả hai tab. Dùng chung bản ghi và trạng thái chọn. Chỉ tính một lần trong tổng danh mục, số file đã chọn, dung lượng đã chọn và thao tác dọn. Bản cần giữ vẫn được bảo vệ ở mọi tab.

**Ví dụ.** Hai file `A.mov` và `B.mov` có nội dung giống nhau, mỗi file 8 GB. File A đã sửa hơn hai năm trước, file B vừa sửa tuần trước. Danh mục có 2 file và 16 GB. **File trùng** có một nhóm gồm A và B. **Video / ảnh cũ** có A. Chọn A từ cả hai tab vẫn chỉ chọn 1 file và 8 GB.

Trong suốt lượt quét, dòng chính giữ kiểu hiển thị **Đang đọc danh sách: … file, … trong danh mục**. Khi hết thư mục, giữ nguyên hai số này. Dòng phụ cho biết đang kiểm tra nội dung hay nhóm kết quả, đường dẫn hiện tại, số file và số byte thực sự đã đọc để kiểm tra trùng. Khi hoạt động kết thúc, thay dòng tiến độ bằng trạng thái cuối tại [mục 3](#pham-vi).

<a id="ngay-sua"></a>

### 1.2. Ngày chỉnh sửa và danh sách Video / ảnh cũ

Dùng **lần chỉnh sửa cuối** do hệ thống file cung cấp. Mốc mặc định bằng thời điểm bắt đầu quét theo UTC trừ **2 năm theo lịch**. Nếu người dùng đổi số năm, áp dụng giá trị đó cho cả lượt. So sánh cả giờ, phút, giây trước khi định dạng ngày trên giao diện.

| Đuôi thuộc danh sách source? | Lần chỉnh sửa cuối | Ô ngày trên giao diện và CSV | Vào Video / ảnh cũ? |
| --- | --- | --- | --- |
| Có | Trước mốc | Ngày thực | Có, đã quá mốc |
| Có | Đúng mốc hoặc mới hơn | Ngày thực | Không |
| Có | Thiếu, không đọc được hoặc không hợp lệ | Để trống | **Có, cần xem lại vì chưa xác định tuổi** |
| Không | Bất kỳ | Ngày thực nếu hợp lệ, còn lại để trống | Không, vẫn xét trùng và ghi vào danh mục |

Ví dụ, lượt quét bắt đầu lúc `09:00:00 UTC ngày 21/12/2026` có mốc hai năm là `09:00:00 UTC ngày 21/12/2024`. File sửa lúc `08:59:59` ngày đó đủ tuổi. File sửa đúng `09:00:00` chưa đủ tuổi.

- Xem giá trị thiếu, ngoài phạm vi chuyển đổi, `DateTime.MinValue` hoặc mốc Windows `FILETIME = 0` (01/01/1601 UTC) là ngày chưa xác định. Không điền ngày tạo, ngày truy cập, ngày chụp EXIF, thời điểm quét hay một ngày mặc định.
- Giữ ô ngày **rỗng** trên mọi tab và trong CSV. Ghi chú “Chưa xác định tuổi” ở phần trạng thái, ngoài ô ngày. Tách số source đã quá mốc và số chưa rõ tuổi trong tổng số cần xem.
- Khi đã biết đường dẫn và đuôi source, vẫn hiển thị file thiếu ngày kể cả khi chưa đọc đủ thông tin khác. Nếu không thể xác minh an toàn, ghi thêm lý do ở **Mục chưa kiểm tra** và khóa thao tác dọn. Với thư mục không thể mở, chỉ ghi nhận thư mục vì chưa biết tên các file con.
- Áp dụng cùng quy tắc khi phân trang, tính tổng, xuất danh mục và mở lại lượt đã lưu. Giữ mốc của lượt gốc. Nếu danh mục cũ thiếu thông tin để phân loại lại, nêu rõ giới hạn đó.
- Thiếu ngày không chứng minh file đã cũ. Không chọn sẵn hoặc tự xóa. Khi chọn hàng loạt theo tuổi, để các file chưa rõ tuổi cho người dùng xem và chọn riêng nếu đáp ứng điều kiện an toàn.

<a id="ly-do"></a>

### 1.3. Cột Lý do trong Mục chưa kiểm tra

Mỗi dòng cần có **Loại**, **Đường dẫn** và **Lý do**. Viết lý do bằng tiếng Việt, nêu bước gặp vấn đề, phần chưa kiểm tra được và việc người dùng có thể làm. Giữ mã lỗi Windows khi có. Nếu chưa biết nguyên nhân, ghi rõ bước bị gián đoạn và thông báo thực tế. Không đoán lỗi phần cứng, lỗi quyền hay ứng dụng đang giữ file.

Các ví dụ dưới đây là mẫu nội dung cho cột **Lý do**. Mã loại giúp tra cứu trong dữ liệu kỹ thuật.

| Loại | Ví dụ nội dung cột Lý do |
| --- | --- |
| `RootUnavailable` | Không mở được ổ hoặc thư mục đã chọn. Kiểm tra kết nối và đường dẫn chia sẻ trước khi quét lại. |
| `DirectoryUnreadable` | Windows từ chối quyền liệt kê thư mục (mã 5). Chưa biết số file bên trong. Nhờ người quản lý thư mục kiểm tra quyền đọc. |
| `DirectoryIdentity`, `IdentityUnavailable` | Không lấy được mã nhận dạng thư mục hoặc file. Kiểm tra khả năng truy cập trực tiếp trên máy gắn ổ. |
| `MetadataUnreadable` | Đã thấy tên file nhưng chưa đọc đủ thuộc tính. Kiểm tra đường dẫn và quyền đọc thuộc tính. |
| `ContentUnreadable` | File thay đổi trong lúc kiểm tra nội dung. Chờ nhóm dựng lưu xong rồi quét lại. |
| `ContentUnreadable` | File đang bị khóa (mã 32). Đóng ứng dụng đang giữ file khi có thể rồi quét lại. |
| `DirectoryReference`, `FileReference` | Đã ghi nhận liên kết hoặc file đám mây. Chưa đọc đích. Chọn thư mục đích trực tiếp hoặc kiểm tra bản lưu cục bộ nếu cần. |
| `HardLink` | Nhiều tên dùng chung dữ liệu. Không tính thành bản dư. Kiểm tra các đường dẫn liên quan trước khi xử lý. |
| `NamedStreams` | File có luồng dữ liệu NTFS phụ chưa được đối chiếu. Giữ lại để kiểm tra riêng. |
| `ActiveCatalog` | Bỏ qua thư mục đang ghi dữ liệu của chính lượt quét để tránh lặp. Không cần can thiệp. |
| `NoProgress` | Không nhận được tiến độ trong 15 phút. Đường dẫn hiển thị là vị trí cuối được báo. Kiểm tra kết nối và dung lượng ổ lưu danh mục. |
| `Cancelled` | Đã dừng theo yêu cầu khi tác vụ chưa xong. Bắt đầu lượt mới để kiểm tra đủ phạm vi. |
| `Fatal` | Không lưu được danh mục do ổ lưu kết quả hết chỗ trống. Kiểm tra dung lượng trống tại nơi lưu trước khi quét lại. |
| `CleanupSkipped` | Bản giữ lại đã đổi nên chưa chuyển bản dư vào Thùng rác. Kiểm tra lại cả nhóm. |

Giữ đầy đủ lý do khi đổi trang, đóng rồi mở lại và xuất **báo cáo CSV**. Ghi riêng từng sự cố nếu một đường dẫn gặp nhiều vấn đề. File nằm ngoài bộ lọc tuổi hoặc đuôi là kết quả phân loại bình thường.

<a id="su-dung"></a>

## 2. Sử dụng bản 1.3.2

Mở `release-1.3.2\MeriClean.exe` hoặc giải nén `MeriClean-1.3.2-Windows.zip` rồi chạy `MeriClean.exe`.

1. Chọn ổ hoặc thư mục. Bật **Video / ảnh cũ** nếu cần, chỉnh mốc tuổi và các đuôi file.
2. Bấm **Bắt đầu quét** để lập danh mục. File thiếu ngày sửa được để trống và không lọc vào danh sách cũ.
3. Khi cần, vào **File trùng** và bấm **Tìm trùng từ danh mục**. App phân tích trên bản sao danh mục. Xem lý do ở **Mục chưa kiểm tra** nếu có phần không đọc được.

### Quy trình lưu trữ của bản 1.4 đã gỡ

1. Vào **Chọn nơi quét**. Đánh dấu ổ đang sẵn sàng hoặc nhấn **+ Thư mục**. Đối chiếu tên, loại, dung lượng và thông tin thiết bị. Một ổ vật lý có thể chứa cả `C:` và `D:`. Khi Windows thiếu thông tin, loại HDD/SSD có thể chưa xác định.
2. Ở **Video / ảnh dùng làm clip**, chọn số năm (1–30, mặc định 2) và sửa danh sách đuôi nếu cần. Có thể nhập `.mp4, .mov, .jpg, .png`. App chấp nhận đuôi có hoặc không có dấu chấm, không phân biệt hoa thường.
3. Nhấn **Bắt đầu quét** một lần. Sau khi duyệt hết thư mục, ứng dụng tự kiểm tra nội dung các ứng viên cùng kích thước. Theo dõi số byte đang đọc ở dòng phụ.
4. Xem **File trùng** và **Video / ảnh cũ**. File có nhãn **Chưa rõ tuổi** cần xem riêng. Mở **Mục chưa kiểm tra**, nhấp đúp vào dòng cần xem để đọc đầy đủ lý do và hướng xử lý.
5. Dùng **Mở vị trí file** để kiểm tra tư liệu. Đối chiếu với nhóm dựng trước khi chọn. MeriClean chưa đọc liên kết giữa tư liệu và dự án Premiere, After Effects hay DaVinci Resolve.

**Các đuôi mặc định của bản 1.4**

| Nhóm | Phần mở rộng |
| --- | --- |
| Video | `.mp4 .mov .mkv .avi .wmv .m4v .webm .mpg .mpeg .mts .m2ts .mxf .3gp` |
| Ảnh | `.jpg .jpeg .png .gif .webp .bmp .tif .tiff .heic .heif` |
| Ảnh RAW, đồ họa và khung hình | `.dng .cr2 .cr3 .nef .arw .orf .rw2 .raf .psd .psb .exr .dpx` |

<a id="pham-vi"></a>

## 3. Phạm vi, bộ đếm và điều kiện dừng

### 3.1. Với ổ dùng chung trên 10 TB

Nếu có thể, chạy MeriClean trên máy gắn ổ, chọn đúng ổ cục bộ và quét lúc nhóm ít ghi dữ liệu. Tránh chọn cùng dữ liệu qua cả ký tự ổ cục bộ và đường dẫn mạng. Hai cách truy cập có thể mang mã nhận dạng khác nhau. Trên máy khách, kết quả còn phụ thuộc vào kết nối và quyền mà thư mục chia sẻ cấp cho tài khoản.

- Duyệt các thư mục truy cập được, kể cả file ẩn, file hệ thống, file 0 byte, tên Unicode và đường dẫn dài. Việc được phép đọc và việc được phép dọn có điều kiện riêng.
- Ghi nhận liên kết tượng trưng, junction và điểm gắn ổ. Không đi theo các đường dẫn này để tránh vòng lặp hoặc vượt phạm vi đã chọn. Với file đám mây dạng reparse, ghi thông tin lấy được mà không tự tải nội dung.
- Ghi nhận từng tên của hard link. Các tên đó dùng chung dữ liệu nên không tính là các bản dư độc lập. Bỏ qua thư mục đang lưu danh mục của chính lượt quét và ghi lý do.
- Khi một thư mục bị chặn, tiếp tục với nơi khác nếu có thể. Số lỗi thư mục không cho biết số file con chưa thấy. Một file cũng có thể có nhiều dòng báo cáo.
- Lượt quét đọc dữ liệu ở nhiều thời điểm, không tạo bản chụp toàn ổ bằng VSS. File mới tạo sau khi đã đi qua thư mục có thể chỉ xuất hiện ở lượt sau. Nếu phát hiện file đổi trong lúc đọc, ghi lại sự cố và loại khỏi các thao tác cần xác minh.

### 3.2. Đọc đúng số liệu

| Số liệu | Cách hiểu |
| --- | --- |
| File phát hiện | Số đường dẫn file đã thấy khi liệt kê. Có thể gồm mục chưa đọc đủ thuộc tính. |
| File và byte trong danh mục | Số bản ghi và tổng kích thước logic đã ghi. Xem báo cáo để biết mục nào thiếu thông tin. |
| File đã băm và byte đã đọc | Số file đã hoàn tất tính SHA-256 và lượng nội dung đã đọc để tính mã. Byte đọc có thể gồm phần đã đọc của file gặp lỗi giữa chừng. |
| Dung lượng bản dư | Ước tính từ các bản có thể chọn trong nhóm, sau khi giữ lại ít nhất một bản và loại các mục được bảo vệ. |
| Mục chưa kiểm tra | Số dòng cần xem trong báo cáo, gồm cả ngoại lệ kỹ thuật và lỗi khi dọn. |

**Vì sao con số có thể đứng ở 3,44 TB?** Tổng kích thước ngừng tăng khi đã liệt kê xong. Kiểm tra trùng có thể tiếp tục đọc video lớn đã có trong danh mục. Nếu byte đọc ở dòng phụ tăng, tác vụ vẫn tiến triển. Trong bước lập chỉ mục, theo dõi tên bước và thông báo chờ. Riêng con số 3,44 TB chưa đủ để xác định có vòng lặp.

So sánh số byte trong CSV khi cần đối chiếu chính xác. Bản 1.4 chia cho 1.024 mỗi bậc và làm tròn khi hiển thị KB, MB, GB, TB. Dung lượng đã dùng của ổ còn chịu ảnh hưởng của phân bổ khối, file thưa, nén, hard link và dữ liệu hệ thống. **Duyệt tới khi hết hàng đợi thư mục. Không đặt ngưỡng dừng theo dung lượng Windows báo đã dùng, tỷ lệ phần trăm hay một mốc TB cố định.**

### 3.3. Kết thúc, dừng và mở lại

Kết thúc liệt kê khi không còn thư mục chờ và thư mục cuối đã xử lý xong hoặc đã ghi lỗi. Chỉ công bố kết quả cuối khi các bước của tác vụ đã hoàn tất và lưu được trạng thái. Trong quy ước mới, các bước này bao gồm cả phân loại source và kiểm tra trùng tự động.

| Trạng thái | Ý nghĩa và thao tác |
| --- | --- |
| Đã duyệt xong phạm vi truy cập được (`complete`) | Đã hoàn tất các bước yêu cầu, chưa ghi nhận mục cần báo cáo. Xem kết quả trước khi chọn. |
| Đã duyệt xong, còn mục chưa kiểm tra (`partial`) | Đã hết hàng đợi nhưng còn ngoại lệ. Mở báo cáo để xem phạm vi thiếu. Chỉ dọn những file đủ điều kiện và đã qua kiểm tra an toàn. |
| Đã dừng hoặc chưa hoàn tất (`cancelled`, `failed`, hoặc `running` còn lại sau gián đoạn) | Xem phần đã lưu nếu đọc được. Không dọn từ tác vụ dang dở. Chạy lượt mới khi đã xử lý nguyên nhân. |

Sau **10 giây** không nhận được cập nhật, giao diện báo thời gian chờ. Dùng **Dừng quét** hoặc **Dừng tác vụ** khi cần. Sau **15 phút liên tục** không nhận tiến độ, ứng dụng yêu cầu dừng tiến trình quét. Nếu sau 4 giây tiến trình vẫn không thoát, ứng dụng thử kết thúc tiến trình đó. Mở lại danh mục chỉ nạp kết quả đã ghi. Lượt quét mới bắt đầu từ đầu.

<a id="don-file"></a>

## 4. Chọn, dọn và khôi phục

1. Không có file được chọn sẵn. Xem đầy đủ đường dẫn, dung lượng và lần sửa cuối. Trong mỗi nhóm trùng, giữ ít nhất một bản. Kiểm tra cả những file khác tên hoặc khác đuôi.
2. Chọn bản cần dọn. Kiểm tra tổng số file và dung lượng trên thanh thao tác, đặc biệt sau khi chọn hàng loạt qua nhiều trang.
3. Nhấn **Chuyển vào Thùng rác** và xác nhận. App kiểm tra lại file và bản cần giữ trước khi chuyển. Xem số file đã chuyển và số file bỏ qua. Lý do bỏ qua được lưu trong báo cáo lượt quét khi ứng dụng ghi được danh mục.
4. Để lấy lại file, mở **Thùng rác / Recycle Bin** trên Desktop, chọn file và dùng **Khôi phục / Restore**. Dung lượng thường chưa được giải phóng ngay khi file còn trong Thùng rác.

**Giới hạn an toàn của bản 1.3.2**

- Chỉ chuyển vào Thùng rác trên ổ cục bộ Windows nhận là `DriveType.Fixed`, đang sẵn sàng, với đường dẫn tối đa 259 ký tự. Ổ mạng và ổ loại `Removable` chỉ hỗ trợ rà soát. Ổ được chia sẻ có thể được nhận là `Fixed` trên chính máy gắn ổ.
- Bảo vệ file hệ thống, khu vực Windows, Program Files, ProgramData, AppData, Thùng rác, liên kết tượng trưng, các Hard Link được đánh dấu giữ lại và các trường hợp không xác minh được an toàn.
- Khi file bị sửa, mất, đổi danh tính, có luồng NTFS phụ chưa kiểm tra hoặc bản giữ lại không còn hợp lệ, bỏ qua thao tác liên quan. Nếu Windows không xác nhận có thể đưa vào Thùng rác, không chuyển sang xóa vĩnh viễn.
- Quét chỉ đọc dữ liệu nguồn. App không tự dọn khi khởi động hay theo lịch. App ghi danh mục và nhật ký vào thư mục riêng.

<a id="du-lieu"></a>

## 5. Nhật ký, danh mục và CSV

Trong File Explorer, nhập `%LOCALAPPDATA%\MeriClean` để mở nơi lưu dữ liệu của tài khoản hiện tại.

| Vị trí hoặc nút | Công dụng |
| --- | --- |
| `history.log` | Từ 1.3, app nối nhật ký UTF-8 vào file này. Khi mở lại, tab **Nhật ký** nạp tối đa 3.000 dòng cuối. **Lưu nhật ký…** sao chép toàn bộ lịch sử đã ghi. |
| `Scans\yyyyMMdd-HHmmss-<mã 8 ký tự>\` | Thư mục riêng mỗi lượt. `request.dat` giữ thông số đầu vào, `catalog.sqlite` giữ danh mục, kết quả và báo cáo. |
| `Scans\duplicates-<GUID>\` | Bản sao dùng cho thao tác tìm trùng riêng của 1.3. Mở đúng bản sao để xem lại các nhóm đã phân tích. |
| **Mở lượt quét đã lưu…** | Chọn `catalog.sqlite`. App bỏ các lựa chọn dọn trước đó. Kết quả phản ánh lần đã quét. |
| **Tất cả file → Xuất danh mục CSV…** | Toàn bộ bản ghi theo đường dẫn, số byte và lần sửa UTC. Giao diện hiển thị ngày địa phương, CSV lưu thời điểm UTC nếu hợp lệ. |
| **Mục chưa kiểm tra → Xuất báo cáo CSV đầy đủ…** | Toàn bộ đường dẫn, loại và lý do, kể cả các dòng ngoài trang đang xem. |

MeriClean không tự tải nội dung source lên dịch vụ bên ngoài. Danh mục, nhật ký và CSV có thể chứa tên dự án, tên người dùng và đường dẫn nội bộ. Kiểm tra trước khi chia sẻ. Giữ đủ chỗ trống trên ổ chứa `%LOCALAPPDATA%` cho dữ liệu và chỉ mục ngay cả khi quét ổ khác.

<a id="suc-khoe"></a>

## 6. Sức khỏe ổ đĩa

Từ bản 1.3.1, khi tab **Sức khỏe ổ đĩa** hiển thị, ứng dụng lấy mẫu trong nền mỗi 3 giây. App bỏ qua nhịp mới nếu lần đọc trước còn chạy và dừng lên lịch khi rời tab. Nhấn **Đọc lại chỉ số** để cập nhật ngay khi đang rảnh. Mốc giờ là lần đọc thành công gần nhất. Khi truy vấn thất bại, app báo dữ liệu cũ và tự thử lại. Tốc độ thay đổi thực tế tùy Windows và thiết bị. Mỗi cột thiết bị thể hiện dữ liệu mà Windows hoặc bộ điều khiển cung cấp. Xem thời điểm đọc và hàng **Nguồn cảm biến** khi đối chiếu.

| Chỉ số | Cách đọc |
| --- | --- |
| Trạng thái, nhiệt độ, giờ hoạt động, lỗi đọc/ghi chưa sửa | Lấy từ Windows và cảm biến khi thiết bị hỗ trợ. Với RAID, Windows có thể chỉ báo trạng thái cả cụm. |
| Độ hao mòn | Tỷ lệ tuổi thọ đã sử dụng theo SSD. Không dùng phép trừ khỏi 100 để tự gán điểm sức khỏe. |
| Lỗi toàn vẹn và cảnh báo NVMe | Lấy từ nhật ký SMART của NVMe nếu đọc được và ghép đúng thiết bị. |
| Tốc độ đọc/ghi và yêu cầu I/O đang chờ | Phản ánh tải tại thời điểm đo. Dùng để xem ổ có đang bận. |
| Sức khỏe theo Sentinel | Chỉ hiện phần trăm khi Hard Disk Sentinel chia sẻ dữ liệu qua WMI và cả mã thiết bị lẫn tên model khớp. |

Dấu **—** nghĩa là chưa có số liệu. Nếu chỉ có tên ổ, kiểm tra xem ứng dụng có chạy trên máy gắn ổ hay không. Bộ chuyển USB, bộ điều khiển RAID hoặc kết nối qua mạng có thể giới hạn các chỉ số đọc được. Chỉ số thiếu không cho phép kết luận ổ đang tốt hay hỏng.

<a id="ky-thuat"></a>

## 7. Công nghệ và cơ chế hoạt động

### 7.1. Thành phần dự án

Mã nguồn dùng **C# 5, .NET Framework 4.x, Windows Forms** và **System.Drawing**. Chương trình biên dịch thành một ứng dụng Windows `AnyCPU`. Tệp `src/app.manifest` khai báo `asInvoker`, nhận biết DPI và đường dẫn dài. Phiên bản EXE nằm tại [AssemblyInfo.cs](src/AssemblyInfo.cs).

| Thành phần | Trách nhiệm |
| --- | --- |
| [Program.cs](src/Program.cs), [MainForm.cs](src/MainForm.cs), [Theme.cs](src/Theme.cs), [FolderPicker.cs](src/FolderPicker.cs) | Mở cửa sổ trên luồng STA, chọn nơi quét, điều phối tác vụ, định dạng số liệu, phân trang, chọn file và xuất báo cáo. |
| [ScanWorker.cs](src/ScanWorker.cs) | Chạy cùng EXE ở chế độ `--scan-worker` trong tiến trình riêng. Ghi yêu cầu vào `request.dat`, nhận tiến độ qua đầu ra chuẩn, nhận lỗi qua luồng lỗi và yêu cầu dừng bằng cách đóng đầu vào. |
| [CatalogScanner.cs](src/CatalogScanner.cs) | Duyệt thư mục, ghi thông tin file, lọc tuổi, tính SHA-256, nhóm ứng viên và lưu trạng thái. Đây là luồng quét mà giao diện sử dụng. |
| [NativeFileSystem.cs](src/NativeFileSystem.cs) | Gọi Win32 qua P/Invoke. Dùng `FindFirstFileExW` và `FindNextFileW` để liệt kê, lấy danh tính và số liên kết qua handle, nhận diện reparse và luồng NTFS phụ. |
| [ScanDatabase.cs](src/ScanDatabase.cs) | Dùng SQLite qua `winsqlite3.dll` của Windows. Lưu hàng đợi, danh mục, nhóm trùng, báo cáo và trạng thái chọn trên đĩa. |
| [ScanEngine.cs](src/ScanEngine.cs), [CleanupGuard.cs](src/CleanupGuard.cs) | Mô hình dữ liệu, bộ quét cũ, kiểm tra đường dẫn được bảo vệ, khóa file, đối chiếu danh tính và so từng byte khi dọn. |
| [WindowsServices.cs](src/WindowsServices.cs) | Liệt kê ổ bằng `DriveInfo`, ghép phân vùng với thiết bị qua `System.Management` và WMI. Dùng Windows Shell COM `IFileOperation` để chuyển file vào Thùng rác. |
| [DriveHealthView.cs](src/DriveHealthView.cs), [DiskSensors.cs](src/DiskSensors.cs) | Đọc `MSFT_PhysicalDisk`, `MSFT_StorageReliabilityCounter`, bộ đếm hiệu năng, NVMe SMART qua `DeviceIoControl` và nguồn WMI `HDSentinel` nếu có. |

### 7.2. Hàng đợi và danh mục SQLite

Mỗi lượt có cơ sở dữ liệu riêng với `user_version = 1`. `roots` lưu nơi người dùng chọn. `directories` giữ đường dẫn, khóa nhận dạng và trạng thái chờ, đang duyệt, xong, lỗi hoặc bỏ qua. Khóa đường dẫn duy nhất và danh tính thư mục trong phạm vi ổ hoặc thư mục chia sẻ giúp tránh xử lý lặp.

- `files` giữ đường dẫn, độ dài 64 bit, thời gian UTC theo tick, danh tính, số hard link, mã băm, nhóm, cờ source cũ, trạng thái chọn, khả năng kiểm tra và bảo vệ khi dọn. Ngày tạo được lưu để đối chiếu thay đổi của file. Phân loại tuổi trên giao diện dựa vào ngày sửa cuối.
- `groups` lưu độ dài, mã băm, số thành viên và mã bản giữ lại. `issues` lưu đường dẫn, loại và lý do. `meta` lưu mốc tuổi, thời gian, bộ đếm, các bước đã xong và trạng thái lượt quét.
- Bản 1.3 ghi `analysis=0` cho danh mục mới chỉ liệt kê, `analysis=1` cho kết quả đã phân tích trùng. Mở danh mục chỉ liệt kê phải phân biệt “chưa phân tích” với “đã phân tích và không có nhóm trùng”.
- SQLite ghi theo lô đến 2.000 thao tác, dùng `synchronous=FULL`, `journal_mode=DELETE`, đặt bộ nhớ đệm mục tiêu 16 MiB và dùng đĩa cho dữ liệu tạm. Đây là cấu hình SQLite, còn tổng bộ nhớ ứng dụng còn phụ thuộc vào giao diện và các tác vụ khác.
- Giao diện nạp tối đa 500 dòng mỗi trang. Tác vụ kiểm tra trùng lấy từng nhóm tối đa 256 bản ghi theo mã tăng dần. Tác vụ dọn lấy tối đa 100 lựa chọn mỗi đợt.
- Lúc bắt đầu lập danh mục và sau mỗi 8.192 file phát hiện, app kiểm tra ngưỡng 128 MiB trống trên ổ cục bộ lưu danh mục. Danh mục lớn có thể cần nhiều hơn ngưỡng này. Tiến trình quét thường gửi tiến độ cách nhau khoảng 200 mili giây và khi chuyển bước.

### 7.3. Tìm trùng và bảo vệ bản giữ lại

1. Chỉ đọc nội dung những file còn khả dụng, có danh tính phù hợp, có ít nhất một liên kết và có ứng viên cùng kích thước nhưng khác danh tính. File có kích thước duy nhất đã được loại khỏi nhóm trùng.
2. Kiểm tra luồng NTFS phụ (ADS). Nếu có luồng chưa được đối chiếu, bảo vệ file và ghi lý do. Đối với ứng viên hợp lệ, đọc tuần tự tối đa một lượt để tính SHA-256 bằng bộ đệm 1 MiB dùng lại.
3. Giới hạn số byte theo độ dài đã ghi nhận để tránh đọc mãi file đang được nối thêm dữ liệu. Kiểm tra lại danh tính, kích thước và thời gian trước, trong và sau khi mở đọc. Nếu phát hiện thay đổi, bỏ kết quả băm của file đó.
4. Nhóm theo cặp **độ dài và SHA-256** khi có ít nhất hai thành viên. Bản 1.3.2 ưu tiên giữ file có một tên, sau đó ưu tiên lần sửa mới nhất, nếu bằng nhau thì lấy mã bản ghi nhỏ nhất. Tên hoặc đuôi giống nhau không đủ để kết luận trùng.
5. Khi người dùng xác nhận dọn, `CleanupGuard` chặn ghi và xóa bản giữ lại, chặn ghi bản được chọn rồi so từng byte của bản dư với bản giữ. Đây là bước bảo vệ ngay trước thao tác dọn, tách khỏi lượt quét.
6. `RecycleService` yêu cầu Shell chuyển vào Thùng rác. Trình xử lý sự kiện chặn thao tác thiếu cờ đưa vào Thùng rác và kiểm tra kết quả từng file. App cập nhật trạng thái và số thành viên của nhóm sau khi chuyển thành công.

### 7.4. Phân loại và hiển thị trong bản 1.4

- `MainForm.StartScan` bật đồng thời hai chế độ. `CatalogScanner.Scan` hoàn tất cả hai trên cùng một danh mục. Không còn tạo bản sao để phân tích riêng.
- `IsReviewSource` nhận cả source có ngày chưa xác định. `source_policy=include-unknown` đánh dấu danh mục áp dụng quy tắc này. `ScanDatabase` tách số chưa rõ tuổi, giữ các dòng cần xem khi mở lại và loại chúng khỏi thao tác chọn hàng loạt ở cả hai tab.
- [IssueReason.cs](src/IssueReason.cs) bổ sung hướng xử lý dựa trên loại sự cố và mã Windows. Bảng và CSV dùng chung nội dung, kể cả khi đọc báo cáo cũ.

<a id="kiem-thu"></a>

## 8. Biên dịch, kiểm thử và nghiệm thu

Mở PowerShell tại thư mục `MeriClean`. [build.ps1](build.ps1) dùng `csc.exe` có sẵn trong `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`, dự phòng bằng `Framework\v4.0.30319`. Script lấy các file `src\*.cs` và biểu tượng `assets\app.ico` nếu có. Quy trình hiện tại không yêu cầu tải gói NuGet hoặc cài .NET SDK riêng.

| Lệnh | Tác dụng |
| --- | --- |
| `.\build.ps1 -OutputDirectory 'test-output\manual-build'` | Biên dịch thử vào thư mục riêng để giữ nguyên bản phát hành. |
| `.\build.ps1` | Kết quả mặc định là `release-1.3.2\MeriClean.exe`. Có thể ghi đè EXE cùng tên. |
| `.\test.ps1` | Chạy các bộ kiểm thử trong [Tests](Tests) với dữ liệu thử riêng, gồm kiểm tra giao diện ẩn, dịch vụ Windows, khóa file, SQLite, Win32 và tiến trình quét. |
| `.\test.ps1 -Stress` | Chạy thêm bài thử một triệu bản ghi thông tin file giả lập. |
| `.\test.ps1 -IncludeRecycleIntegration` | Tùy chọn có tác động thật. Tạo một file `.txt` nhỏ trong `test-output\fixture`, đặt ngày sửa cũ, kiểm tra khóa và chuyển chính file thử vào Thùng rác. Bài thử tiếp theo tạo file mẫu và Hard Link, chuyển tên liên kết vào Thùng rác rồi kiểm tra nội dung qua tên được giữ. Nếu Windows từ chối, báo lỗi và không xóa vĩnh viễn. |
| `.\tools\Create-Icon.ps1` | Tạo lại biểu tượng khi cần. |

Các bài thử mặc định dùng dữ liệu riêng ở `Tests\fixtures` và `test-output`, không chuyển file vào Thùng rác. [WorkerScanTests.cs](Tests/WorkerScanTests.cs) có trường hợp 272 file, trong đó một file thưa có kích thước logic 4 TiB, cùng các tình huống file tăng kích thước, bị khóa hoặc tiến trình không phản hồi. [ScaleStressTests.cs](Tests/ScaleStressTests.cs) kiểm tra lưu trữ và truy vấn bằng dữ liệu giả lập. Các bài này chưa chứng minh đã đọc một triệu file thật hay hơn 10 TB dữ liệu thật.

### Tiêu chí nghiệm thu

Các tiêu chí dưới đây dùng để kiểm tra từng bản. Xem kết quả đã đo ở mục 9.

| Tình huống | Kết quả cần đạt |
| --- | --- |
| Chọn cả ổ và thư mục con, có junction trỏ ngược và file ẩn | Một lần bấm, mỗi đường dẫn trong phạm vi chỉ vào danh mục một lần, không quét vòng, có lý do cho liên kết bị bỏ qua. |
| Vượt 3,44 TB, nhiều file cùng kích thước và file đang tăng | Tổng file và byte khớp bộ dữ liệu tĩnh đã biết, không tăng khi băm. Giới hạn đọc theo kích thước đã ghi, phát hiện thay đổi và kết thúc đúng trạng thái. |
| Cùng kích thước nhưng khác byte, cùng nội dung nhưng khác tên, không có ứng viên | Phân nhóm đúng, không cần nút tìm trùng riêng. Không có ứng viên vẫn kết thúc bình thường. |
| Source trước, đúng, sau mốc, thiếu ngày và ngày lỗi | Áp dụng đúng bảng ở [mục 1.2](#ngay-sua). Thử qua ranh giới trang 500/501, xuất CSV và mở lại. Không mất dòng, không sinh ngày, không chọn hàng loạt nhầm file chưa rõ tuổi. |
| Một file vừa trùng vừa là source cần xem | Đồng bộ chọn và bỏ chọn ở cả hai tab. Chỉ cộng một lần, bảo vệ bản giữ lại ngay cả khi chọn hàng loạt. |
| Mất quyền, file bị khóa, mất kết nối, lỗi ổ lưu danh mục hoặc hủy khi lập chỉ mục | Lý do cụ thể theo từng mục khi lưu được, báo đúng phạm vi thiếu, chặn dọn từ lượt dang dở. Khi không ghi được báo cáo, hiển thị lỗi trực tiếp. |
| Bản giữ lại bị xóa hoặc đổi nội dung, file có ADS, Shell từ chối chuyển | Bỏ qua file liên quan, không mất bản duy nhất, không xóa vĩnh viễn. |
| Tắt và mở lại app, ổ không có cảm biến | Nhật ký đã ghi vẫn còn sau khi mở lại. Chỉ số chưa có dữ liệu hiển thị **—**. |

Khi thử trên ổ chia sẻ thật, ghi phiên bản, thiết bị, kết nối, phạm vi và thời điểm, số thư mục, số file phát hiện, số file đọc đủ thuộc tính, tổng byte logic, byte đọc nội dung, thời gian, RAM đỉnh, kích thước danh mục, số lỗi từng loại và thời gian dừng. Đối chiếu danh sách đường dẫn và kích thước với một bộ dữ liệu tĩnh đã biết trước khi kết luận về độ bao phủ.

Tài liệu đối chiếu có sẵn trong dự án gồm [phạm vi quét](docs/SCAN-CONTRACT.md) và [ma trận kiểm thử ổ lớn](QA-SCALE.md). Khi các mô tả cũ về ngày sửa hoặc cách phân loại khác mục 1, dùng mục 1 làm tiêu chí từ bản 1.4.

<a id="phat-hanh"></a>

## 9. Lịch sử và quy trình phát hành

### 9.1. Các hướng dẫn đã hợp nhất

Liên kết tới mã nguồn và các bản trước dùng trong thư mục dự án. Mỗi thư mục phát hành dưới đây chứa `MeriClean.exe`, hướng dẫn tại thời điểm phát hành và gói `MeriClean-<phiên bản>-Windows.zip`. Các phần sử dụng, giới hạn, khôi phục, biên dịch và kiểm thử dùng chung đã được gộp ở trên.

| Bản và tài liệu gốc | Thay đổi cần nhớ khi hỗ trợ người dùng |
| --- | --- |
| [1.0 · release](release/Huong-dan.md) | Cho chọn tìm trùng và/hoặc source cũ. So byte ngay khi quét. Bỏ qua một số thư mục hệ thống, ứng dụng, liên kết và hard link. Có thể bỏ sót đường dẫn dài hoặc nơi thiếu quyền. Hướng dẫn bản đầu ghi 99 phép kiểm tra, gồm 29 về quét, 23 về dịch vụ Windows, 9 về khóa file và 38 về giao diện. |
| [1.1 · release-1.1](release-1.1/Huong-dan.md) | Thêm danh mục trên đĩa, mở lại, trang 500 dòng, báo cáo và CSV. Mở rộng phạm vi sang file ẩn, hệ thống đọc được và đường dẫn dài. Bổ sung theo dõi tiến độ, dừng khi không phản hồi và thử tải lớn. Vẫn so byte khi quét. |
| [1.2 · release-1.2](release-1.2/Huong-dan.md) | Giữ số file và dung lượng danh mục trên dòng chính. Đọc nội dung mỗi ứng viên tối đa một lượt để băm, chuyển so từng byte sang lúc xác nhận dọn. Thêm tab sức khỏe ổ đĩa. |
| [1.3 · release-1.3](release-1.3/Huong-dan.md) | Dừng sau khi lập danh mục và tách tìm trùng sang bản sao. Để trống ngày thiếu hoặc lỗi và loại khỏi lọc tuổi. Lưu nhật ký qua các lần mở app. Mở rộng chỉ số thiết bị và hỗ trợ dữ liệu Sentinel khi có. |
| 1.4 · 22/12/2026 · `release-1.4` | Tự phân loại sau một lần bấm, bổ sung source thiếu ngày và cột lý do có hướng xử lý. Danh mục cũ vẫn mở được. Cần quét mới để áp dụng đầy đủ quy tắc 1.4. |

**Kiểm thử 1.4** · Bộ kiểm thử mặc định đã qua, gồm lượt quét 272 file với một file thưa 4 TiB, 270 file trùng, một ảnh cũ thuộc nhóm trùng và một file bị khóa. Đã kiểm tra ngày thiếu, mốc đúng hai năm, giá trị ngoài phạm vi, trang 500/501, mở lại và chọn riêng. Bài thử tải dùng một triệu bản ghi giả lập. Chưa kiểm tra trực tiếp ổ chia sẻ trên 10 TB hoặc chuyển file thật vào Thùng rác trong lần phát hành này.

### Bản 1.3.1 · 22/12/2026

Khôi phục quy trình quét của 1.3. [PathGrid.cs](src/PathGrid.cs) lấy giá trị đầy đủ từ cột đường dẫn của dòng hiện tại. [DriveHealthView.cs](src/DriveHealthView.cs) dùng bộ hẹn giờ Windows Forms, đọc nền và chỉ cập nhật ô thay đổi khi danh sách thiết bị ổn định. Bộ kiểm thử mặc định đã qua, gồm kiểm tra đường dẫn của bốn bảng, cập nhật nhiệt độ giả lập, gỡ thiết bị giả lập và quét hai bước. Đã kiểm tra hai lần đọc cảm biến thật trên máy phát triển. Chưa kiểm thử quét trên ổ thật hơn 10 TB.

### Bản 1.3.2 · 22/12/2026

[HardLinks.cs](src/HardLinks.cs) bổ sung tab phân trang và hộp kiểm tra trước khi dọn. [CatalogScanner.cs](src/CatalogScanner.cs) dùng lại SHA-256 khi danh tính, số liên kết, kích thước và thời gian khớp. [ScanDatabase.cs](src/ScanDatabase.cs) lưu chỉ mục cho các tên chung dữ liệu và tính dung lượng theo lựa chọn. Giữ quy trình quét hai bước của 1.3.1.

Đã qua bộ kiểm thử mặc định và thử tải một triệu bản ghi giả lập. Đã thử Hard Link thật, tên nằm ngoài phạm vi, thay đổi số liên kết, trùng với bản sao độc lập và chuyển riêng tên liên kết thử vào Thùng rác Windows. Chưa thử trên toàn bộ ổ dùng chung hơn 10 TB.

### 9.2. Cách cập nhật từ bản sau

1. **Chỉ cập nhật tài liệu gốc `MeriClean/Hướng dẫn.md`.** Ghi yêu cầu đang chờ vào mục 1. Khi đã triển khai và kiểm chứng, cập nhật cách sử dụng, cơ chế kỹ thuật và giới hạn tương ứng. Giữ yêu cầu chưa làm ở trạng thái chưa phát hành.
2. Thêm một dòng lịch sử gồm phiên bản, ngày phát hành thực tế, thay đổi so với bản trước, ảnh hưởng đến danh mục cũ và kết quả kiểm thử đã đo. Ghi rõ nội dung chưa xác minh, nhất là thử nghiệm trên ổ thật.
3. Đối chiếu phiên bản EXE, thư mục đầu ra, tên gói, nhãn nút trên giao diện và các đường dẫn trong tài liệu. Kiểm tra lại mục lục và các liên kết nếu thay đổi cấu trúc.
4. Nếu cần kèm hướng dẫn trong ZIP, đóng gói bản sao của chính tài liệu tổng tại thời điểm phát hành. Giữ nguyên các gói cũ. Mọi thay đổi tiếp theo tiếp tục thực hiện ở file tổng.
