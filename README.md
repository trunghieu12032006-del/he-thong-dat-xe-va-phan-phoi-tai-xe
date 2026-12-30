# Đề tài 17: Hệ thống Đặt chuyến xe và Phân phối tài xế (.NET 9 + RabbitMQ + SignalR)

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
├── start-all.ps1                     # Script khởi chạy nhanh toàn bộ hệ thống trên Windows
├── README.md                         # Hướng dẫn cài đặt, chạy và kiểm thử
└── src/
    ├── Shared.Contracts/             # Entities (User, Driver, Trip, TripEvent), DTOs, Enums, Events, RabbitMQ Helper
    ├── TripApi/                      # ASP.NET Core Web API (cổng 5001) + Giao diện Web 7 màn hình (wwwroot/index.html)
    ├── MatchingWorker/               # Background Worker lắng nghe RabbitMQ & ghép tài xế khả dụng
    └── NotificationService/          # ASP.NET Core SignalR Hub (/hubs/trips, cổng 5002)
```

---

## 🛠️ Yêu cầu môi trường

- **.NET SDK 9.0+** (`dotnet --version`)
- **Docker Desktop** (`docker --version`)

---

## ⚙️ Cấu hình biến môi trường

Các service đọc cấu hình từ `appsettings.json` và hỗ trợ ghi đè bằng biến môi trường (không hardcode mật khẩu production):

- `ConnectionStrings__DefaultConnection`: Chuỗi kết nối SQLite (mặc định `Data Source=ridehailing.db`)
- `RabbitMQ__HostName`: Host RabbitMQ (mặc định `localhost`)
- `RabbitMQ__Port`: Cổng AMQP (mặc định `5672`)
- `RabbitMQ__UserName`: Tài khoản RabbitMQ
- `RabbitMQ__Password`: Mật khẩu RabbitMQ

---

## 🚀 Hướng dẫn khởi chạy hệ thống (Windows PowerShell)

### Cách 1: Chạy tự động 1 lệnh (Khuyên dùng)
```powershell
.\start-all.ps1
```
Script sẽ tự động kiểm tra/mở **Docker Desktop**, khởi chạy **RabbitMQ**, build solution, mở 3 cửa sổ cho `NotificationService`, `MatchingWorker`, `TripApi` và mở trình duyệt tại `http://localhost:5001`.

### Cách 2: Chạy thủ công từng bước

1. **Khởi chạy RabbitMQ bằng Docker:**
```powershell
docker compose up -d
```
- AMQP: `localhost:5672` | RabbitMQ Management UI: `http://localhost:15672`

2. **Chạy 3 service .NET ở 3 cửa sổ PowerShell:**
```powershell
# Terminal 1 – Notification Service (SignalR Hub - cổng 5002)
dotnet run --project src/NotificationService --launch-profile http

# Terminal 2 – Matching Worker
dotnet run --project src/MatchingWorker

# Terminal 3 – Trip API & Web UI (cổng 5001)
dotnet run --project src/TripApi --launch-profile http
```

3. **Truy cập giao diện Web tại `http://localhost:5001`:**
Giao diện gồm 7 màn hình: **Tổng quan**, **Đặt chuyến xe**, **Danh sách chuyến xe**, **Chi tiết chuyến xe** (kèm timeline `TripEvents`), **Quản lý hành khách**, **Quản lý tài xế**, và **Lịch sử chuyến xe**, cập nhật realtime qua **SignalR**.

---

## 📡 Danh sách API chính (`http://localhost:5001`)

### Chuyến xe (`/trips`)
- `POST /trips`: Tạo yêu cầu chuyến xe (`Requested`), ghi `TripEvents`, đẩy vào RabbitMQ & phát sự kiện SignalR.
- `GET /trips`: Lấy danh sách chuyến xe (hỗ trợ `?status=...&passengerId=...`).
- `GET /trips/{id}`: Xem chi tiết chuyến xe kèm thông tin hành khách, tài xế và `events`.
- `GET /trips/{id}/events`: Lấy lịch sử chuyển trạng thái (`TripEvents`).
- `GET /users/{userId}/trips`: Lấy lịch sử chuyến xe của hành khách.
- `PATCH /trips/{id}/status`: Cập nhật trạng thái (`Matched`, `InProgress`, `Completed`, `Cancelled`), giải phóng tài xế khi kết thúc và phát sự kiện SignalR.

### Hành khách (`/users`)
- `GET /users`: Danh sách hành khách kèm tổng số chuyến.
- `GET /users/{id}`: Chi tiết hành khách.
- `POST /users`: Thêm hành khách mới.
- `PUT /users/{id}`: Cập nhật thông tin hành khách.

### Tài xế (`/drivers`)
- `GET /drivers/available`: Danh sách tài xế đang khả dụng.
- `GET /drivers`: Toàn bộ tài xế kèm `activeTripId` nếu đang chạy chuyến.
- `GET /drivers/{id}`: Chi tiết tài xế.
- `POST /drivers`: Thêm tài xế mới.
- `PUT /drivers/{id}`: Cập nhật thông tin tài xế.
- `PATCH /drivers/{id}/availability`: Bật/tắt trạng thái khả dụng của tài xế.

---

## 🗄️ Cấu trúc Database (`ridehailing.db`)

- **Users**: `Id` (PK), `FullName`, `Phone`, `Email`, `CreatedAt`
- **Drivers**: `Id` (PK), `FullName`, `Phone`, `VehiclePlate`, `VehicleType`, `IsAvailable`, `LastAssignedAt`, `CreatedAt`
- **Trips**: `Id` (PK), `PassengerId` (FK → `Users.Id`), `DriverId` (FK → `Drivers.Id`), `PickupLocation`, `DropoffLocation`, `Status`, `CreatedAt`, `UpdatedAt`
- **TripEvents**: `Id` (PK), `TripId` (FK → `Trips.Id`), `OldStatus`, `NewStatus`, `CreatedAt`
