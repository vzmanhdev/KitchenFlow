# Từ RabbitMQ đến SignalR

[Consumer](../../src/KitchenFlow.NotificationApi/Consumers/OrderStatusConsumer.cs) đăng ký queue durable `kitchen.notifications.order-status` trên topic exchange `kitchen.events`, routing key `order.status.changed.v1`. Prefetch bằng 1 và ACK thủ công. Khi mất kênh, dịch vụ kết nối và khai báo lại sau 3 giây.

1. Đọc [hợp đồng v1](../../src/KitchenFlow.Contracts/OrderStatusChangedV1.cs). Kiểm tra version trên JSON vì getter trong record luôn trả 1. Kiểm tra mã sự kiện, mã đơn, thời gian UTC và chuyển trạng thái hợp lệ.
2. Bỏ qua và ACK nếu đã xử lý eventId. Cache tại tiến trình lưu tối đa 10.000 khóa trong tối đa một giờ. Sau restart hoặc khi khóa hết hạn có thể nhận lại.
3. Gửi `OrderStatusChanged` qua IHubContext tới nhóm của orderId. Khi gửi xong mới lưu eventId rồi ACK. Hoàn thành gửi không bảo đảm trình duyệt đã hiển thị. Không có người theo dõi vẫn có thể ACK vì GET lấy được trạng thái.
4. Khi gửi lỗi, thử lại sau 2, 5 và 10 giây. Sau lần cuối hoặc với dữ liệu sai, publish payload sang `kitchen.notifications.order-status.dead` với mandatory, persistent và publisher confirm rồi ACK bản gốc. Nếu không xác nhận được, đóng kênh để RabbitMQ giao lại bản chưa ACK.
5. Đối chiếu log bằng orderId, eventId và correlationId. Không phát lại thủ công nếu chưa kiểm tra nguyên nhân. Việc phát lại có thể tạo thêm tín hiệu.

Luồng hợp lệ gồm Pending → Preparing → Ready và Pending → Cancelled. Một sự kiện hợp lệ đến muộn vẫn có thể qua consumer. Client dùng GET để xác định đơn đang ở đâu.
