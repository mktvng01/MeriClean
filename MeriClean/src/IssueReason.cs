using System;

namespace MeriClean
{
    // Format at read time so saved reports and new scans share the same guidance.
    internal static class IssueReason
    {
        internal static string Describe(string category, string detail)
        {
            string advice;
            switch (category)
            {
                case "RootUnavailable": advice = "Chưa mở được nơi quét. Kiểm tra đường dẫn, kết nối và quyền truy cập."; break;
                case "DirectoryReference": advice = "Chọn trực tiếp thư mục đích nếu cần kiểm tra."; break;
                case "FileReference": advice = "Kiểm tra file gốc hoặc bản lưu cục bộ trước khi quét lại."; break;
                case "DirectoryIdentity":
                case "IdentityUnavailable": advice = "Chưa xác nhận được danh tính. Thử kiểm tra trên máy gắn ổ."; break;
                case "ActiveCatalog": advice = "Không cần can thiệp."; break;
                case "HardLink": advice = "Giữ lại và kiểm tra các đường dẫn liên quan."; break;
                case "NamedStreams": advice = "Giữ lại để kiểm tra riêng các luồng dữ liệu phụ."; break;
                case "NoProgress": advice = "Kiểm tra kết nối và dung lượng ổ lưu danh mục trước khi quét lại."; break;
                case "Cancelled": advice = "Bắt đầu lượt mới để kiểm tra đầy đủ."; break;
                case "Fatal": advice = "Lượt quét chưa hoàn tất. Kiểm tra nơi lưu danh mục và nhật ký trước khi thử lại."; break;
                case "CleanupSkipped": advice = "Chưa chuyển vào Thùng rác. Kiểm tra lại file và bản cần giữ trước khi dọn."; break;
                default:
                    string stage = category == "DirectoryUnreadable" ? "Chưa liệt kê đủ thư mục." :
                        category == "MetadataUnreadable" ? "Chưa đọc đủ thuộc tính file." :
                        category == "ContentUnreadable" ? "Chưa xác minh nội dung." : "Chưa kiểm tra xong.";
                    string action = "Kiểm tra đường dẫn và quyền đọc rồi quét lại.";
                    if (!String.IsNullOrEmpty(detail))
                    {
                        if (detail.Contains("Windows 5:")) action = "Quyền đọc bị từ chối. Nhờ quản trị viên kiểm tra quyền.";
                        else if (detail.Contains("Windows 32:") || detail.Contains("Windows 33:"))
                            action = "File bị khóa. Chờ ứng dụng đang giữ file đóng xong rồi quét lại.";
                        else if (detail.Contains("thay đổi") || detail.Contains("ngắn đi"))
                            action = "Chờ file ngừng thay đổi rồi quét lại.";
                    }
                    advice = stage + " " + action;
                    break;
            }
            return String.IsNullOrWhiteSpace(detail) ? advice : advice + " " + detail;
        }
    }
}
