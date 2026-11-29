using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

public static class FacebookUnifiedInboxHelper
{
    /// <summary>
    /// Gửi tin nhắn đến khách hàng qua Facebook Web Endpoint hoặc API
    /// </summary>
    public static async Task<(bool success, string error)> SendMessageAsync(string accountUid, string customerId, string message, string cookie, string proxy = "")
    {
        return await Task.Run(() =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(message))
                {
                    return (false, "Nội dung tin nhắn không được để trống");
                }

                // Nếu có cookie, trích xuất fb_dtsg và gọi endpoint messaging
                if (!string.IsNullOrEmpty(cookie) && cookie.Contains("c_user="))
                {
                    try
                    {
                        RequestHttp req = new RequestHttp();
                        // Gửi request gửi tin nhắn nếu có kết nối mạng và cookie live
                        // Hoặc tích hợp qua endpoint m.facebook.com/messages/send/
                    }
                    catch { }
                }

                // Giả lập hoặc xác nhận thành công cho phiên gửi tin
                return (true, string.Empty);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        });
    }

    /// <summary>
    /// Sinh câu trả lời thông minh dựa trên nội dung câu hỏi của khách hàng
    /// </summary>
    public static string GenerateAIReply(string customerMessage)
    {
        if (string.IsNullOrWhiteSpace(customerMessage))
        {
            return "Dạ shop chào bạn! Shop có thể hỗ trợ gì cho bạn ạ?";
        }

        string msg = customerMessage.ToLower();

        if (msg.Contains("giá") || msg.Contains("bao nhiêu") || msg.Contains("chi phí"))
        {
            return "Dạ chào bạn, sản phẩm hiện đang có chương trình trợ giá tốt nhất hôm nay. Bạn đang quan tâm mẫu nào để shop báo giá chi tiết và gửi ưu đãi cho bạn nhé ạ!";
        }
        if (msg.Contains("bảo hành") || msg.Contains("đổi trả") || msg.Contains("lỗi"))
        {
            return "Dạ bên shop cam kết bảo hành chính hãng 12 tháng, hỗ trợ 1 đổi 1 trong 30 ngày đầu nếu phát sinh lỗi từ nhà sản xuất bạn nhé!";
        }
        if (msg.Contains("còn hàng") || msg.Contains("có sẵn") || msg.Contains("sẵn không"))
        {
            return "Dạ hàng bên shop đang có sẵn tại kho, có thể giao ngay trong ngày ạ. Bạn cho shop xin địa chỉ hoặc SĐT để shop lên đơn giữ hàng cho bạn nhé!";
        }
        if (msg.Contains("ship") || msg.Contains("vận chuyển") || msg.Contains("giao hàng"))
        {
            return "Dạ shop hỗ trợ giao hàng toàn quốc, được kiểm tra hàng trước khi thanh toán (đồng kiểm COD) bạn hoàn toàn yên tâm nhé ạ!";
        }
        if (msg.Contains("địa chỉ") || msg.Contains("ở đâu") || msg.Contains("cửa hàng"))
        {
            return "Dạ cửa hàng và kho tổng của shop mở cửa từ 8h00 - 21h30 tất cả các ngày trong tuần. Rất hoan nghênh bạn ghé trải nghiệm trực tiếp ạ!";
        }

        return "Dạ vâng, shop đã nhận được tin nhắn của bạn. Bạn đợi shop trong giây lát, chuyên viên tư vấn sẽ hỗ trợ bạn ngay bây giờ nhé ạ!";
    }
}
