# Chạy KitchenFlow Tuần 4

Cần .NET SDK 10 theo global.json, Docker Compose dùng Linux containers và PowerShell 7. Chạy từ thư mục gốc. Với dữ liệu có sẵn, dùng đúng mật khẩu đã tạo volume. Với môi trường mới, đặt POSTGRES_PASSWORD và RABBITMQ_PASSWORD trong phiên PowerShell rồi chạy các lệnh dưới đây. Lưu hai mật khẩu ở nơi riêng để dùng lại sau khi đóng phiên.

```powershell
$env:POSTGRES_PASSWORD = Read-Host 'PostgreSQL password' -MaskInput
$env:RABBITMQ_PASSWORD = Read-Host 'RabbitMQ password' -MaskInput
$env:ConnectionStrings__Orders = "Host=localhost;Database=kitchenflow;Username=kitchenflow;Password=$env:POSTGRES_PASSWORD"
docker compose up -d --wait postgres rabbitmq
dotnet tool restore
dotnet restore --configfile NuGet.Config
dotnet ef database update --project src/Order.Api
docker compose --profile apps up -d --build
docker compose --profile apps ps
Invoke-RestMethod http://localhost:5090/health
Invoke-RestMethod http://localhost:5080/menu
docker compose --profile client run --rm --build realtime-client
```

Đợi hai API phản hồi trước khi chạy client. Mở [giao diện](http://localhost:5090), dán mã từ dòng POST. Chạy lại với mã có sẵn bằng `docker compose --profile client run --rm realtime-client <guid>`. Dừng bằng `docker compose --profile apps down`, giữ nguyên volume.

## Chạy ứng dụng bằng .NET trên máy

Chỉ bật PostgreSQL và RabbitMQ trong Docker, áp dụng migration như trên. Mỗi tiến trình cần kế thừa biến môi trường cần thiết. Thiết lập `$env:RabbitMQ__Password = $env:RABBITMQ_PASSWORD` và `$env:ASPNETCORE_ENVIRONMENT = 'Development'` để dùng dữ liệu mẫu. Chạy từng dòng ở một terminal riêng với cùng cấu hình.

```powershell
dotnet run --no-launch-profile --project src/Order.Api -- --urls http://localhost:5080
dotnet run --project src/KitchenFlow.KitchenWorker
dotnet run --project src/KitchenFlow.NotificationApi --launch-profile http
dotnet run --project src/KitchenFlow.RealtimeClient
```

| Biến Compose | Vai trò |
|---|---|
| ORDER_API_PORT, NOTIFICATION_API_PORT | Cổng host mặc định 5080 và 5090 |
| PUBLIC_ORDER_API_URL | Địa chỉ Order API trình duyệt gọi, được công bố qua /config |
| TRACKING_ORIGIN | Origin của trang Web được Order API cho phép đọc GET qua CORS |
| KITCHEN_COOKING_SECONDS | Thời gian chế biến mô phỏng, mặc định 3 giây |

Trong Docker, Console dùng ORDER_API_URL và NOTIFICATION_API_URL với DNS order-api và notification-api ở cổng 8080. Khi chạy .NET trực tiếp, cấu hình Web bằng PublicOrderApiUrl và Order API bằng TrackingOrigin. Truy cập đúng localhost như trong cấu hình. 127.0.0.1 là một origin khác.

`/health` kiểm tra HTTP. Xem `docker compose logs notification-api` để xác nhận dòng Subscribed và kiểm tra số consumer trên [RabbitMQ Management](http://localhost:15672). Không để một consumer cũ cùng đọc queue khi demo.
