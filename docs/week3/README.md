# KitchenFlow Tuần 3

```mermaid
flowchart LR
    C[Client] -->|POST /orders hoặc hủy| A[Order API]
    A -->|Một transaction| P[(PostgreSQL: đơn và outbox)]
    P --> D[Outbox Dispatcher]
    D -->|OrderCreatedMessage| Q[kitchen.orders]
    Q -->|Manual ACK| W[Kitchen Worker]
    W -->|Cập nhật trạng thái và ghi outbox| P
    D -->|OrderStatusChangedV1| X[kitchen.events]
    X --> N[kitchen.notifications.order-status]
```

API trả `201 Created` ngay sau khi PostgreSQL lưu đơn và công việc bếp. Dispatcher phát message persistent với publisher confirms và mandatory routing. Bản ghi chưa xác nhận được giữ lại với lịch thử lại tối đa 60 giây giữa các lần thử cho cùng message. Log chứa mã đơn, mã message, lần thử và nguyên nhân lỗi.

`POST /orders/{id}/cancel` chỉ chuyển `Pending → Cancelled`. Nếu Worker đã chuyển sang `Preparing`, hủy trả `409`. Cập nhật trạng thái và event cùng commit. Worker ACK đơn đã hủy hoặc đã hoàn tất sau khi đọc trạng thái. Thời gian mô phỏng nằm ngoài transaction.

Status event v1 đi qua durable topic exchange `kitchen.events` với routing key `order.status.changed.v1`. Queue durable `kitchen.notifications.order-status` được khai báo trước lần publish đầu tiên. Mỗi subscriber khác bind queue riêng. Event có thể được giao lại hoặc đến lệch thứ tự khi retry. Subscriber dùng `eventId` để nhận diện bản giao lại và có thể tra cứu trạng thái hiện tại qua GET.

## Nâng cấp và chạy

Chuẩn bị biến môi trường PostgreSQL/RabbitMQ như [hướng dẫn cấu hình](../week2/04-setup-guide.md). Dừng API và Worker cũ khi nâng cấp để tránh producer Tuần 2 và Tuần 3 chạy đồng thời.

```powershell
docker compose up -d --wait postgres rabbitmq
dotnet restore --configfile NuGet.Config
dotnet tool restore
# Đặt ConnectionStrings__Orders trỏ đến PostgreSQL trước khi chạy migration.
dotnet ef database update --project src/Order.Api
docker compose --profile apps up -d --build order-api kitchen-worker
```

Migration chỉ thêm bảng `OutboxMessages` và index. Các đơn cũ vẫn tra cứu được. Đối soát riêng các đơn `Pending` cũ đang thiếu công việc bếp trước khi phát lại. Chạy một replica Order API với một dispatcher. Việc lưu lịch sử outbox và queue thông báo có thể làm tăng dung lượng trong lúc chờ subscriber Tuần 4.

## Demo mất broker

1. Dừng broker bằng `docker compose stop rabbitmq` khi PostgreSQL và API đang chạy.
2. Gửi `POST /orders`, giữ `Location` từ phản hồi `201`. GET URL đó trả `Pending`.
3. Xem backlog bằng SQL dưới đây. Dùng `docker compose logs order-api` để tìm các lần thử theo `OrderId`.
4. Bật lại RabbitMQ bằng `docker compose up -d --wait rabbitmq`. GET cùng URL đến khi trả `Ready`. Dùng Management UI để kiểm tra binding và queue thông báo.

```sql
SELECT "OrderId", "Id", "Type", "Attempts", "NextAttemptAtUtc"
FROM "OutboxMessages"
WHERE "SentAtUtc" IS NULL
ORDER BY "NextAttemptAtUtc";
```

Chạy `pwsh -NoProfile -File scripts/Test-Week2.ps1` cho hồi quy Tuần 2 và kiểm thử Outbox, hủy đơn, pub/sub Tuần 3. Script dùng dự án Compose riêng và giữ nó lại để xem log.

## Kiểm chứng

Kiểm thử ngày 13/12/2026 dùng PostgreSQL 18, RabbitMQ 4.2.9 và hai tiến trình .NET trên Windows. Các bước HTTP, SQL và RabbitMQ Management dùng cùng script với lần chạy Compose. Lệnh khởi động và dừng container được thay bằng lệnh điều khiển tiến trình Windows cho lần chạy này.

- Build Release và hai kiểm thử hợp đồng JSON đạt. Snapshot EF khớp migration. Áp migration lên database có schema cũ giữ nguyên đơn `Pending` đã lưu.
- TC01–TC13 đạt. Đơn `62d1932b-0abf-400a-89c9-aa939d1389a6` trả `201` trong lúc broker dừng và đến `Ready` sau khi khởi động lại API và broker.
- Lỗi giả lập khi cập nhật `SentAtUtc` cho thấy ít nhất hai bản gửi được xác nhận với cùng Message ID. Khi bỏ lỗi giả lập, dispatcher lưu được dấu đã gửi. Lỗi giả lập khi chèn outbox cũng rollback cả tạo đơn và hủy đơn.
- Hủy đơn `Pending` và gọi hủy lại đều trả `204`. Hai queue nhận cùng Event ID. Khi bếp đã nhận đơn, API trả `409` ở cả `Preparing` và `Ready`. Phát lại đúng payload công việc của đơn `d850ed07-cdd7-4886-b9af-e5e5e4a25320` sau khi lưu `Ready` cho thấy Worker bỏ qua và không sinh thêm event. Lần kiểm thử mô phỏng việc giao lại bằng cách phát lại payload, chưa dừng Worker chính xác giữa commit và ACK.
- Cấu hình Compose đạt kiểm tra cú pháp. Runtime container chưa được xác minh vì máy kiểm thử thiếu Docker Linux Engine đang chạy.
