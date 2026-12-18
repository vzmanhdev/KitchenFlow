# Tuần 4 · Theo dõi đơn hàng theo thời gian thực

Khách nhập mã đơn trên [trang tra cứu](http://localhost:5090). Console Client có thể tạo đơn mẫu để minh họa cả luồng. Hai client cùng đọc dữ liệu qua Order API và nhận tín hiệu từ Notification API.

```mermaid
flowchart LR
    C[Web hoặc Console] -->|POST hoặc GET| A[Order API]
    A --> P[(PostgreSQL và Outbox)]
    P --> D[Dispatcher trong Order API]
    D -->|OrderCreatedMessage| Q[kitchen.orders]
    Q --> W[Kitchen Worker]
    W -->|Trạng thái và Outbox| P
    D -->|OrderStatusChangedV1| X[kitchen.events]
    X --> N[kitchen.notifications.order-status]
    N --> S[Notification API]
    S -->|SignalR theo nhóm đơn| C
```

Order API sở hữu REST và Outbox. Worker tiếp tục xử lý công việc Tuần 3. Notification API chạy riêng, chỉ cần cấu hình broker. Dữ liệu bền vững vẫn nằm ở PostgreSQL. Khi Web hoặc Console nhận tín hiệu, client đọc lại đơn để lấy trạng thái hiện hành.

Phạm vi demo dùng một instance Notification API. Nhiều instance cùng đọc một queue sẽ chia nhau event, trong khi mỗi Hub chỉ thấy nhóm tại tiến trình của mình. Cần cơ chế phân phối giữa các Hub trước khi tăng số instance.

## Đọc tiếp

- [Hub và vòng đời kết nối](02-signalr-and-groups.md)
- [Consumer và ACK](03-event-driven-notification.md)
- [Kiểm thử](04-testing.md)
- [Cài đặt](05-setup-guide.md)
- [Kịch bản trình diễn](06-demo-scenarios.md)
- [Lịch sử Git](07-git-history.md)
- [Đối chiếu giáo trình](08-chapter-mapping.md)
