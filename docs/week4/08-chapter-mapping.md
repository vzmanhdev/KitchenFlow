# Đối chiếu các chương

Số trang theo tài liệu PDF trong thư mục Chapter. Ví dụ EduSubmit được chuyển sang nghiệp vụ đơn hàng của KitchenFlow.

| Chương và trang | Ý áp dụng | Minh chứng trong dự án |
|---|---|---|
| 1, 14–20 | Các kiểu trao đổi thông điệp | REST yêu cầu và phản hồi, queue giao việc, pub/sub phát thay đổi |
| 2, 16–27 | Tài nguyên và mã HTTP | POST tạo đơn, GET theo GUID, trang báo lỗi 404 |
| 3, 14–25 | Hub, vòng đời, nhóm và reconnect | OrderHub, WatchOrder, UnwatchOrder, callback và log |
| 3, 26–38, nhất là 33 | Phối hợp REST và SignalR | Console kết nối, tạo đơn, theo dõi, nhận tín hiệu rồi đọc lại |
| 4 | API phía client | Dùng REST hiện có cho hai client |
| 5 | gRPC giữa dịch vụ | Luồng này dùng broker và REST, chưa cần thêm lời gọi gRPC |
| 6, 20–30 | BackgroundService và ACK thủ công | Worker và consumer thông báo có queue riêng |
| 7, 21–32, nhất là 30 | Contract và tính lặp an toàn | OrderStatusChangedV1, cache eventId có giới hạn |
| 7, 33–46 | Tích hợp luồng sự kiện | Console riêng tr. 35, Outbox Tuần 3 tr. 38, subscriber tr. 39, nhóm tr. 41 |
| 8, 35–47 | Compose, DNS, mô phỏng sự cố | Profile apps và client, dừng từng thành phần rồi phục hồi |
| 9, 6–13 và 30–35 | Ranh giới và dữ liệu bền vững | Order API trả trạng thái ngay cả khi client bỏ lỡ thông báo |

Giao diện tiếng Việt, cổng 5090, định dạng đường dẫn, giới hạn cache và thời gian chờ là lựa chọn triển khai của KitchenFlow.
