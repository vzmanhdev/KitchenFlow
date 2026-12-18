# Kiểm thử Tuần 4

Chạy từ gốc repo với PowerShell 7, Docker Linux, .NET SDK 10, Node.js 22+, npm và Chrome đã cài đặt. Script cài Playwright Core trong .local. Có thể đặt CHROME_CHANNEL=msedge để dùng Edge.

```powershell
pwsh -NoProfile -File scripts/Test-Week4.ps1
```

Script tạo project Compose tên ngẫu nhiên, PostgreSQL và RabbitMQ riêng. Các cổng cần trống gồm 57080, 57090, 57432, 57672, 57673 và các cổng hồi quy 55080, 55432, 55672, 55673. Script dừng dịch vụ để kiểm tra lỗi và dọn volume của project thử nghiệm. Thêm `-SkipRegression` để bỏ TC27 hoặc `-KeepRunning` để giữ môi trường Tuần 4. Chạy tuần tự vì các cổng cố định.

Xem [kết quả thực tế](evidence/logs/results.txt), [script điều phối](../../scripts/Test-Week4.ps1), [kiểm tra sự kiện](../../tests/KitchenFlow.Notification.Tests/Program.cs) và [kịch bản Chrome](../../tests/KitchenFlow.Notification.Tests/realtime.cjs). Mỗi dòng PASS ghi một hoặc nhiều mã sau khi các kiểm tra liên quan thành công.

| Mã | Tình huống | Điều kiện đạt |
|---|---|---|
| TC01 | Khởi động | /health trả ok và /menu có dữ liệu |
| TC02 | Kết nối Hub | Ba kết nối start thành công |
| TC03 | WatchOrder | Nhận đúng mã và trạng thái của A |
| TC04 | UnwatchOrder | Client đã rời chỉ có một event, client còn lại có hai |
| TC05 | Hai client cùng đơn | Cả hai nhận hủy A |
| TC06 | Chuyển nhóm | Client chuyển sang B không nhận event A |
| TC07 | Subscribe | Queue có một consumer |
| TC08 | Preparing | Web hiện [Bếp đang chuẩn bị](evidence/screenshots/preparing.png) |
| TC09 | Ready | Web hiện [Đơn đã sẵn sàng](evidence/screenshots/ready-mobile.png) |
| TC10 | Hủy Pending | Nhận Cancelled và [hiện đơn hủy](evidence/screenshots/cancelled.png) |
| TC11 | Trùng eventId | Không nhận thêm tín hiệu, log có Skipped duplicate |
| TC12 | JSON hỏng | Queue .dead tăng, event hợp lệ kế tiếp vẫn tới |
| TC13 | Preparing đến sau Ready | Web đọc lại REST, vẫn hiển thị Ready |
| TC14 | Dừng Worker | POST thành công, [đơn chờ](evidence/screenshots/pending.png) |
| TC15 | Bật Worker | Đơn cũ đi qua Preparing đến Ready |
| TC16 | Dừng Notification API | Hủy đơn vẫn thành công và có backlog |
| TC17 | Bật Notification API | Queue hết backlog |
| TC18 | Dừng RabbitMQ | Có một Outbox chưa gửi của đơn mới |
| TC19 | Bật RabbitMQ | Đơn Ready, Outbox gửi hết, consumer nối lại |
| TC20 | Mất Hub | Web hiện [Đang kết nối lại](evidence/screenshots/reconnecting.png) |
| TC21 | Reconnect | Log tham gia lại nhóm, có GET và hiện Cancelled |
| TC22 | Mở lại sau Ready | Đọc được Ready ngay khi tải trang |
| TC23 | [Tra cứu](evidence/screenshots/lookup.png) | Chặn GUID sai và báo không tìm thấy khi 404 |
| TC24 | Web trực tiếp | Theo dõi qua form, đúng tổng số phần, không tải lại khi đổi trạng thái |
| TC25 | Console | POST, WatchOrder, tín hiệu Ready và GET Ready |
| TC26 | Compose | Client dùng DNS nội bộ hoàn tất trong container |
| TC27 | Hồi quy | Script Tuần 2–3 kết thúc thành công |

Ảnh mới nằm trong `.local/week4/screenshots`. Ảnh ở đây ghi lại một lượt chạy với dữ liệu mẫu. Kiểm tra bổ sung gồm một phản hồi 503 mô phỏng trên trình duyệt rồi GET thật thành công, origin khác không được cấp CORS và Console theo dõi mã đã Ready. Chưa giả lập lỗi nội bộ SendAsync qua đủ ba lần retry hay lỗi publisher confirm của queue cách ly.
