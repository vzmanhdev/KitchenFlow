# Hub và nhóm theo mã đơn

```mermaid
sequenceDiagram
    participant C as Console Client
    participant H as /hubs/orders
    participant A as Order API
    C->>C: Đăng ký OrderStatusChanged và reconnect
    C->>H: StartAsync
    C->>A: POST /orders nếu cần tạo mẫu
    A-->>C: 201 và id
    C->>H: WatchOrder(id)
    H-->>C: Đã vào nhóm
    C->>A: GET /orders/{id}
    H-->>C: OrderStatusChanged
    C->>A: GET /orders/{id}
    C->>H: UnwatchOrder(id) khi Ready hoặc Cancelled
```

[OrderHub](../../src/KitchenFlow.NotificationApi/Hubs/OrderHub.cs) dùng nhóm `order:{guid}`. Mỗi kết nối có một đơn trong `Context.Items`. Theo dõi lại cùng mã là thao tác lặp an toàn. Đổi mã sẽ rời nhóm trước. Hub từ chối GUID rỗng. SignalR dọn nhóm khi mất kết nối. Mã nhóm chỉ phân luồng, ai biết mã cũng có thể tra cứu trong demo. Cần xác thực và kiểm tra quyền xem đơn trước khi dùng với dữ liệu khách thật.

[Console](../../src/KitchenFlow.RealtimeClient/Program.cs) và [Web](../../src/KitchenFlow.NotificationApi/wwwroot/track.js) đăng ký callback trước khi kết nối. Thứ tự vào nhóm rồi đọc REST bù khoảng trống nếu Worker đã xử lý xong. Tín hiệu đến trong lúc GET sẽ đặt lịch đọc tiếp, mỗi lần chỉ có một GET đang chạy. Web giữ trạng thái cuối và bỏ qua kết quả lùi bước.

Cả hai dùng lịch reconnect mặc định 0, 2, 10, 30 giây. Sau khi kết nối lại, client gọi lại WatchOrder và GET. Khi hết lượt, Web cho phép thử lại, Console kết thúc với lỗi. Console giới hạn một lượt chạy ở 3 phút. Trang chi tiết có thể mở trực tiếp bằng `/track?orderId=<guid>`.
