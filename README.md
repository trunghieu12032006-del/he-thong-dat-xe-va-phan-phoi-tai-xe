# Đề tài 17: Hệ thống Đặt chuyến xe và Phân phối tài xế (.NET + RabbitMQ + SignalR)

Hệ thống phân tán đặt chuyến xe và phân phối tài xế theo thời gian thực, tuân thủ kiến trúc hướng sự kiện:

```text
Passenger Client -> Trip API -> RabbitMQ -> Matching Worker -> Database (SQLite)
       ^                                         |
       | SignalR (/hubs/trips)                   | Event (TripStatusChanged)
       +------- Notification Service <-----------+
```

---

## 📁 Cấu trúc thư mục

```text
├── docker-compose.yml                # Khởi chạy RabbitMQ (rabbitmq:3-management, cổng 5672 & 15672)
├── RideHailingSystem.slnx            # Solution .NET 9
├── README.md                         # Hướng dẫn cài đặt, chạy và kiểm thử
└── src/
    ├── Shared.Contracts/             # Contracts, Entities, Enums, Events, DTOs, RabbitMQ Retry Helper
    ├── TripApi/                      # ASP.NET Core Web API (cổng 5001) + Passenger Client (wwwroot/index.html)
    ├── MatchingWorker/               # Background Worker lắng nghe RabbitMQ & ghép tài xế khả dụng
    └── NotificationService/          # ASP.NET Core SignalR Hub (/hubs/trips, cổng 5002)
```

---

## 🛠️ Yêu cầu môi trường

- **.NET SDK 9.0+** (`dotnet --version`)
- **Docker Desktop** (`docker --version`)

---

## 🚀 Hướng dẫn khởi chạy hệ thống (Windows PowerShell)

### Cách 1: Chạy tự động 1 lệnh (Khuyên dùng)
Mở PowerShell tại thư mục gốc dự án và chạy:
```powershell
.\start-all.ps1
```
Script sẽ tự động kiểm tra/mở **Docker Desktop**, khởi chạy **RabbitMQ**, build solution, mở 3 cửa sổ cho `NotificationService`, `MatchingWorker`, `TripApi` và mở trình duyệt tại `http://localhost:5001`.

### Cách 2: Chạy thủ công từng bước

### Bước 1: Khởi chạy RabbitMQ bằng Docker

Mở PowerShell tại thư mục gốc dự án và chạy:

```powershell
docker compose up -d
```

Kiểm tra container đang chạy:
```powershell
docker ps
```
- Cổng AMQP: `localhost:5672`
- Giao diện quản lý RabbitMQ Management: **[http://localhost:15672](http://localhost:15672)** (Tài khoản/Mật khẩu: `guest` / `guest`)

---

### Bước 2: Chạy các Service .NET (Mở 3 cửa sổ PowerShell riêng biệt)

**Terminal 1 – Chạy Notification Service (SignalR Hub - cổng `5002`):**
```powershell
dotnet run --project src/NotificationService --launch-profile http
```

**Terminal 2 – Chạy Matching Worker (Xử lý ghép tài xế từ RabbitMQ):**
```powershell
dotnet run --project src/MatchingWorker
```

**Terminal 3 – Chạy Trip API & Passenger Client (cổng `5001`):**
```powershell
dotnet run --project src/TripApi --launch-profile http
```

> **Lưu ý:** Cả `TripApi` và `MatchingWorker` đều cấu hình chuỗi kết nối trong `appsettings.json` (`ConnectionStrings:DefaultConnection`) và hỗ trợ ghi đè bằng biến môi trường `ConnectionStrings__DefaultConnection`. Khi khởi chạy, hệ thống tự động seed sẵn **5 tài xế khả dụng** (`DR-001` đến `DR-005`).

---

### Bước 3: Mở Passenger Client để kiểm thử Realtime

Mở trình duyệt và truy cập:
- **[http://localhost:5001](http://localhost:5001)**

Tại giao diện này bạn có thể:
1. Kiểm tra trạng thái kết nối **SignalR** ở góc phải trên (`SignalR: Đã kết nối`).
2. Nhấn **Đặt chuyến xe** $\to$ quan sát thông báo realtime từ `NotificationService` báo trạng thái chuyển từ `Requested` $\to$ `Matched` kèm tên và biển số tài xế.
3. Thử chuyển trạng thái chuyến sang `InProgress`, `Completed` hoặc `Cancelled`.
4. Xem danh sách tài xế khả dụng và lịch sử chuyến đi của hành khách.

---

## 🧪 Lệnh kiểm thử API bằng Windows PowerShell

### 1. Xem danh sách tài xế khả dụng (`GET /drivers/available`)
```powershell
Invoke-RestMethod -Uri "http://localhost:5001/drivers/available" -Method Get | Format-Table
```

### 2. Tạo yêu cầu chuyến xe mới (`POST /trips`)
```powershell
$body = @{
    passengerId     = "user-01"
    pickupLocation  = "Đại học Bách Khoa Hà Nội"
    dropoffLocation = "Hồ Hoàn Kiếm, Hà Nội"
} | ConvertTo-Json

$trip = Invoke-RestMethod -Uri "http://localhost:5001/trips" -Method Post -ContentType "application/json; charset=utf-8" -Body $body
$trip | Format-List
```

### 3. Xem chi tiết chuyến xe sau khi MatchingWorker ghép tài xế (`GET /trips/{id}`)
```powershell
Start-Sleep -Seconds 2
Invoke-RestMethod -Uri "http://localhost:5001/trips/$($trip.id)" -Method Get | Format-List
```

### 4. Cập nhật trạng thái chuyến xe (`PATCH /trips/{id}/status`)
Chuyển trạng thái hợp lệ: `Matched` $\to$ `InProgress` $\to$ `Completed` (hoặc `Cancelled`).
```powershell
$statusBody = @{ status = "InProgress" } | ConvertTo-Json
Invoke-RestMethod -Uri "http://localhost:5001/trips/$($trip.id)/status" -Method Patch -ContentType "application/json" -Body $statusBody | Format-List

$completeBody = @{ status = "Completed" } | ConvertTo-Json
Invoke-RestMethod -Uri "http://localhost:5001/trips/$($trip.id)/status" -Method Patch -ContentType "application/json" -Body $completeBody | Format-List
```

### 5. Tra cứu lịch sử chuyến xe của hành khách (`GET /users/{userId}/trips`)
```powershell
Invoke-RestMethod -Uri "http://localhost:5001/users/user-01/trips" -Method Get | Format-Table
```
