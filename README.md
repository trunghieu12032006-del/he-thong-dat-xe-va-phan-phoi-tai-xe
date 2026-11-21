# HỆ THỐNG ĐẶT CHUYẾN XE & ĐIỀU PHỐI TÀI XẾ THỜI GIAN THỰC
(Real-Time Ride-Hailing & Smart Dispatching Engine)

Dự án mô phỏng hoàn chỉnh kiến trúc hệ thống gọi xe công nghệ (tương tự **Grab / Uber / Be**), kết hợp giữa:
- **Thuật toán điều phối thông minh (Smart Dispatch Engine)** đa tiêu chí (ETA, Rating, Idle Time, Acceptance Rate).
- **Khóa phân tán (Redis Distributed Lock)** chống Race Condition / xung đột nhận trùng cuốc.
- **Tính giá động (Surge Pricing)** tự động nhận diện mất cân đối Cung - Cầu.
- **Truyền tải vị trí GPS thời gian thực (Real-time Telemetry Tracking)** qua **WebSocket**.
- **Giao diện Web trực quan (Leaflet Map UI)** cho phép click chọn điểm đón, điểm đến, theo dõi tài xế chạy thực tế trên bản đồ.

---

## 📁 Cấu trúc Thư mục

```text
├── dispatch_engine.py    # Thuật toán cốt lõi: Lọc ứng viên, tính điểm, Redis Distributed Lock
├── main.py               # FastAPI Backend: Dynamic Pricing, WebSocket GPS Streaming, REST API
├── index.html            # Frontend Dashboard: Bản đồ Leaflet, điều khiển đặt xe & theo dõi xe chạy
├── test_concurrency.py   # Kịch bản stress test: 5 luồng đặt xe cùng mili-giây nhắm vào cùng 1 tài xế
└── README.md             # Hướng dẫn chi tiết
```

---

## 🚀 Hướng dẫn Cài đặt & Chạy Hệ thống

### 1. Yêu cầu môi trường
- Python 3.9+
- Các thư viện cần thiết:
  ```bash
  pip install fastapi uvicorn websockets pydantic
  ```

### 2. Khởi chạy Ứng dụng Web
Chạy lệnh sau tại thư mục dự án:
```bash
python -m uvicorn main:app --reload --host 127.0.0.1 --port 8000
```
Sau đó mở trình duyệt và truy cập: **`http://127.0.0.1:8000`**

### 3. Trải nghiệm trên Giao diện Web
1. **Click lần 1** lên bản đồ để chọn **Điểm đón khách (📍 Pickup)**. Hệ thống sẽ tự động vẽ vòng tròn bán kính quét tài xế (4.0 km).
2. **Click lần 2** lên bản đồ để chọn **Điểm đến (🏁 Dropoff)**. Tuyến đường và giá cước dự kiến sẽ lập tức hiển thị.
3. Chọn loại xe (`🚗 4 chỗ`, `🚐 7 chỗ`, `🏍️ Xe máy`).
4. Bấm **"🚀 ĐẶT XE & ĐIỀU PHỐI"**:
   - Hệ thống quét các tài xế trong bán kính, lọc tài xế hủy chuyến cao.
   - Chấm điểm đa trọng số:
     $$S = 0.50 \cdot f_{\text{ETA}} + 0.20 \cdot f_{\text{Rating}} + 0.15 \cdot f_{\text{Idle}} + 0.15 \cdot f_{\text{Acc}}$$
   - Xin khóa phân tán (Redis Lock) và chốt tài xế Top 1.
   - Kết nối **WebSocket** tự động mô phỏng tài xế di chuyển GPS từng giây tới điểm đón khách.
5. Bấm **"🔄 Khôi phục đội xe (Reset)"** để trả trạng thái tất cả tài xế về sẵn sàng.

---

## 🧪 Chạy Kiểm thử Thuật toán & Chống Xung đột (Concurrency Test)

Để chạy kiểm thử độc lập thuật toán điều phối và chứng minh cơ chế khóa phân tán ngăn chặn 100% việc nhận trùng cuốc khi có 5 khách cùng đặt 1 lúc:

```bash
python test_concurrency.py
```
