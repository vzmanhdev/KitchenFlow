# Kịch bản trình diễn

Sau khi [khởi động hệ thống](05-setup-guide.md), chạy PowerShell ở thư mục gốc.

## Theo dõi cùng một đơn ở hai trình duyệt

```powershell
docker compose --profile apps stop kitchen-worker
$api = 'http://localhost:5080/orders'
$body = '{"customerId":1,"items":[{"menuItemId":1,"quantity":2},{"menuItemId":2,"quantity":1}]}'
$order = Invoke-RestMethod $api -Method Post -ContentType application/json -Body $body
"http://localhost:5090/track?orderId=$($order.id)"
```

Mở liên kết trong hai cửa sổ. Khi cả hai hiện Chờ xử lý, chạy `docker compose --profile apps start kitchen-worker`. Quan sát Đang chuẩn bị rồi Sẵn sàng. Tải lại trang để kiểm tra GET. So sánh với `Invoke-RestMethod "$api/$($order.id)"`.

![Bếp đang chuẩn bị](evidence/screenshots/preparing.png)

## Đơn bị hủy khi mất kết nối

Lặp lại phần tạo đơn khi Worker dừng. Mở trang theo dõi rồi chạy từng bước.

```powershell
docker compose --profile apps stop notification-api
Invoke-RestMethod "$api/$($order.id)/cancel" -Method Post
docker compose --profile apps start notification-api
docker compose --profile apps start kitchen-worker
docker compose logs --tail 50 notification-api
```

Khi dịch vụ dừng, trang hiện Đang kết nối lại. Quan sát hàng đợi tăng, chờ trang kết nối lại và hiển thị Đơn đã hủy. Nếu quá thời gian reconnect, nhấn Thử lại.

## Luồng Console theo Chapter 3

Chạy `docker compose --profile client run --rm realtime-client`. Đối chiếu mã đơn từ POST, WatchOrder, OrderStatusChanged và GET cuối với [log kiểm thử](evidence/logs/results.txt). Có thể bỏ lỡ Preparing nếu bếp đã xử lý trước lúc client vào nhóm. GET ngay sau WatchOrder vẫn cho trạng thái hiện hành.
