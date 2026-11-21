"""
SMART DRIVER DISPATCH ENGINE - CORE ALGORITHM & CONCURRENCY CONTROL
====================================================================
Mô-đun Thuật toán Điều phối Tài xế Thông minh (Grab / Uber Style).
Bao gồm:
  1. Mô hình Dữ liệu (Data Models): Location, Driver, RideRequest, TripOffer.
  2. Hàm Tiện ích Địa lý (Geospatial) & Ước tính ETA.
  3. Mô phỏng Khóa Phân tán Redis (Redis Distributed Lock via Lua Script semantics).
  4. Bộ lọc Ứng viên (Candidate Filtering) & Hàm Chấm điểm Đa Trọng số (Multi-objective Scoring).
  5. Chiến lược Điều phối: Tuần tự (Sequential) & Nhóm/Phát sóng (Broadcast).
  6. Kiểm thử Tương tranh (Concurrency & Race Condition Multi-threading Test).
"""

import sys
import io
import math
import time
import threading
from dataclasses import dataclass, field
from typing import List, Optional, Dict, Tuple, Callable

# Đảm bảo in tiếng Việt chuẩn Unicode trên Windows
if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding='utf-8')
        sys.stderr.reconfigure(encoding='utf-8')
    except Exception:
        pass


# ============================================================================
# 1. MÔ HÌNH DỮ LIỆU (DATA MODELS)
# ============================================================================

@dataclass
class Location:
    lat: float
    lng: float

    def to_dict(self) -> dict:
        return {"lat": self.lat, "lng": self.lng}


@dataclass
class Driver:
    id: str
    name: str
    vehicle_type: str         # '4_seats', '7_seats', 'bike'
    location: Location
    rating: float             # 1.0 -> 5.0 sao
    acceptance_rate: float    # 0.0 -> 1.0 (Tỷ lệ chấp nhận chuyến)
    cancellation_rate: float  # 0.0 -> 1.0 (Tỷ lệ hủy chuyến)
    idle_minutes: float       # Thời gian chờ cuốc (phút)
    is_available: bool = True
    current_trip_id: Optional[str] = None

    def to_dict(self) -> dict:
        return {
            "id": self.id,
            "name": self.name,
            "vehicle_type": self.vehicle_type,
            "location": self.location.to_dict(),
            "rating": self.rating,
            "acceptance_rate": self.acceptance_rate,
            "cancellation_rate": self.cancellation_rate,
            "idle_minutes": self.idle_minutes,
            "is_available": self.is_available,
            "current_trip_id": self.current_trip_id,
        }


@dataclass
class RideRequest:
    trip_id: str
    passenger_id: str
    pickup: Location
    dropoff: Location
    vehicle_type: str
    max_radius_km: float = 3.5


@dataclass
class CandidateScore:
    driver: Driver
    distance_km: float
    eta_minutes: float
    eta_score: float
    rating_score: float
    idle_score: float
    acc_score: float
    total_score: float

    def to_dict(self) -> dict:
        return {
            "driver": self.driver.to_dict(),
            "distance_km": round(self.distance_km, 2),
            "eta_minutes": round(self.eta_minutes, 1),
            "breakdown": {
                "eta_score": round(self.eta_score, 4),
                "rating_score": round(self.rating_score, 4),
                "idle_score": round(self.idle_score, 4),
                "acc_score": round(self.acc_score, 4),
            },
            "total_score": round(self.total_score, 4),
        }


# ============================================================================
# 2. HÀM TÍNH TOÁN ĐỊA LÝ & THỜI GIAN ĐÓN (ETA)
# ============================================================================

def haversine_distance(loc1: Location, loc2: Location) -> float:
    """Tính khoảng cách Haversine đường chim bay (km)."""
    R = 6371.0  # Bán kính Trái Đất (km)
    dlat = math.radians(loc2.lat - loc1.lat)
    dlon = math.radians(loc2.lng - loc1.lng)
    a = (math.sin(dlat / 2) ** 2 +
         math.cos(math.radians(loc1.lat)) * math.cos(math.radians(loc2.lat)) *
         math.sin(dlon / 2) ** 2)
    c = 2 * math.atan2(math.sqrt(a), math.sqrt(1 - a))
    return R * c


def estimate_road_eta_minutes(crow_distance_km: float, vehicle_type: str = "4_seats") -> float:
    """
    Ước tính thời gian tài xế đến điểm đón (ETA đường bộ).
    - Vận tốc trung bình trong đô thị: Bike ~ 30 km/h, Ô tô ~ 24 km/h.
    - Hệ số đường phố thực tế (Detour factor): 1.35
    """
    avg_speed_kmh = 30.0 if vehicle_type == "bike" else 24.0
    road_distance_km = crow_distance_km * 1.35
    return (road_distance_km / avg_speed_kmh) * 60.0


# ============================================================================
# 3. MÔ PHỎNG REDIS DISTRIBUTED LOCK (REDLOCK THREAD-SAFE)
# ============================================================================

class RedisDistributedLock:
    """
    Mô phỏng Redis Lock với ngữ nghĩa atomic của lệnh:
    SET lock_key holder_id NX PX ttl_milliseconds
    kèm script Lua kiểm tra holder_id khi release để chống giải phóng nhầm.
    """
    def __init__(self):
        self._lock = threading.Lock()
        self._registry: Dict[str, Tuple[str, float]] = {}  # {lock_key: (holder_id, expire_timestamp)}

    def acquire(self, lock_key: str, holder_id: str, ttl_seconds: float = 15.0) -> bool:
        """Thử lấy khóa phân tán cho tài xế."""
        with self._lock:
            now = time.time()
            if lock_key in self._registry:
                current_holder, expire_at = self._registry[lock_key]
                if now > expire_at:
                    # Lock cũ đã hết hạn TTL
                    del self._registry[lock_key]

            if lock_key not in self._registry:
                self._registry[lock_key] = (holder_id, now + ttl_seconds)
                return True
            return False

    def release(self, lock_key: str, holder_id: str) -> bool:
        """Giải phóng khóa chỉ khi đúng holder_id sở hữu (Lua Script logic)."""
        with self._lock:
            if lock_key in self._registry:
                current_holder, _ = self._registry[lock_key]
                if current_holder == holder_id:
                    del self._registry[lock_key]
                    return True
            return False

    def is_locked(self, lock_key: str) -> bool:
        with self._lock:
            now = time.time()
            if lock_key in self._registry:
                _, expire_at = self._registry[lock_key]
                return now <= expire_at
            return False


# ============================================================================
# 4. BỘ MÁY ĐIỀU PHỐI THÔNG MINH (SMART DISPATCH ENGINE)
# ============================================================================

class SmartDispatchEngine:
    def __init__(
        self,
        drivers: List[Driver],
        lock_client: Optional[RedisDistributedLock] = None,
        weight_eta: float = 0.50,
        weight_rating: float = 0.20,
        weight_idle: float = 0.15,
        weight_acceptance: float = 0.15,
    ):
        self.drivers = drivers
        self.lock_client = lock_client or RedisDistributedLock()

        # Kiểm tra tổng trọng số = 1.0
        total_w = weight_eta + weight_rating + weight_idle + weight_acceptance
        self.W_ETA = weight_eta / total_w
        self.W_RATING = weight_rating / total_w
        self.W_IDLE = weight_idle / total_w
        self.W_ACC = weight_acceptance / total_w

    def filter_candidates(self, req: RideRequest) -> List[Tuple[Driver, float, float]]:
        """
        Bước 1: Lọc thô danh sách tài xế theo các ràng buộc cứng:
        - Đang sẵn sàng (is_available = True)
        - Chưa bị khóa bởi cuốc khác
        - Khớp đúng loại phương tiện
        - Tỷ lệ hủy chuyến <= 20% (Chống tài xế 'bùng' cuốc)
        - Nằm trong bán kính tìm kiếm (dist <= max_radius_km)
        """
        valid: List[Tuple[Driver, float, float]] = []
        for drv in self.drivers:
            if not drv.is_available:
                continue
            if drv.vehicle_type != req.vehicle_type:
                continue
            if drv.cancellation_rate > 0.20:
                continue

            # Kiểm tra trạng thái khóa
            lock_key = f"driver:{drv.id}:lock"
            if self.lock_client.is_locked(lock_key):
                continue

            dist_km = haversine_distance(req.pickup, drv.location)
            if dist_km <= req.max_radius_km:
                eta_min = estimate_road_eta_minutes(dist_km, req.vehicle_type)
                valid.append((drv, dist_km, eta_min))

        return valid

    def score_candidate(self, drv: Driver, dist_km: float, eta_min: float) -> CandidateScore:
        """
        Bước 2: Chuẩn hóa dữ liệu về thang [0.0, 1.0] và tính điểm xếp hạng tổng hợp.
        - f_ETA: ETA càng thấp điểm càng cao (0 điểm nếu >= 15 phút)
        - f_Rating: Chuẩn hóa từ thang [1.0, 5.0]
        - f_Idle: Ưu tiên tài xế đã đợi lâu (bão hòa ở 60 phút)
        - f_Acc: Tỷ lệ nhận chuyến [0.0, 1.0]
        """
        # 1. Điểm thời gian đón
        f_eta = max(0.0, 1.0 - (eta_min / 15.0))
        # 2. Điểm đánh giá sao
        f_rating = max(0.0, min(1.0, (drv.rating - 1.0) / 4.0))
        # 3. Điểm thời gian đợi cuốc
        f_idle = min(1.0, drv.idle_minutes / 60.0)
        # 4. Điểm chấp nhận cuốc
        f_acc = max(0.0, min(1.0, drv.acceptance_rate))

        total = (
            self.W_ETA * f_eta +
            self.W_RATING * f_rating +
            self.W_IDLE * f_idle +
            self.W_ACC * f_acc
        )

        return CandidateScore(
            driver=drv,
            distance_km=dist_km,
            eta_minutes=eta_min,
            eta_score=f_eta,
            rating_score=f_rating,
            idle_score=f_idle,
            acc_score=f_acc,
            total_score=total
        )

    def rank_candidates(self, req: RideRequest) -> List[CandidateScore]:
        """Lọc và trả về danh sách ứng viên đã được sắp xếp giảm dần theo điểm số."""
        candidates = self.filter_candidates(req)
        scored = [self.score_candidate(drv, dist, eta) for drv, dist, eta in candidates]
        scored.sort(key=lambda x: x.total_score, reverse=True)
        return scored

    def dispatch_sequential(
        self,
        req: RideRequest,
        driver_response_fn: Optional[Callable[[Driver, RideRequest], bool]] = None,
        max_attempts: int = 3,
        timeout_seconds: float = 15.0,
    ) -> Optional[Tuple[Driver, CandidateScore]]:
        """
        Bước 3: Điều phối Tuần tự (Sequential Dispatch).
        Gửi yêu cầu lần lượt cho từng tài xế trong Top N.
        Sử dụng Redis Distributed Lock để bảo vệ tài xế không bị tranh chấp.
        """
        ranked = self.rank_candidates(req)
        if not ranked:
            return None

        # Giả lập phản hồi mặc định nếu không truyền callback
        if driver_response_fn is None:
            driver_response_fn = lambda drv, r: True

        for candidate in ranked[:max_attempts]:
            drv = candidate.driver
            lock_key = f"driver:{drv.id}:lock"

            # 1. Chiếm quyền điều phối tài xế này (Locking)
            if not self.lock_client.acquire(lock_key, holder_id=req.trip_id, ttl_seconds=timeout_seconds):
                # Tài xế vừa bị cuốc xe khác khóa cùng mili-giây -> Lập tức bỏ qua xét người tiếp theo
                continue

            # 2. Gửi lời mời và chờ phản hồi
            accepted = driver_response_fn(drv, req)

            if accepted:
                # Tài xế nhận chuyến! Cập nhật trạng thái bận
                drv.is_available = False
                drv.current_trip_id = req.trip_id
                self.lock_client.release(lock_key, holder_id=req.trip_id)
                return drv, candidate
            else:
                # Tài xế từ chối hoặc hết hạn 15s -> Giải phóng lock ngay
                self.lock_client.release(lock_key, holder_id=req.trip_id)

        return None


# ============================================================================
# 5. DEMO VÀ KIỂM THỬ ĐA LUỒNG (MULTI-THREADING RACE CONDITION TEST)
# ============================================================================

def run_concurrency_demo():
    print("=" * 70)
    print("MÔ PHỎNG ĐIỀU PHỐI ĐA LUỒNG CHỐNG XUNG ĐỘT (CONCURRENCY LOCK TEST)")
    print("=" * 70)

    lock = RedisDistributedLock()

    # Danh sách 4 tài xế
    drivers = [
        Driver("TX01", "Nguyễn Văn Hùng", "4_seats", Location(21.5945, 105.8485), 4.95, 0.95, 0.05, idle_minutes=25),
        Driver("TX02", "Trần Đình Trọng", "4_seats", Location(21.5940, 105.8480), 4.80, 0.88, 0.02, idle_minutes=45),
        Driver("TX03", "Lê Văn Nam",     "4_seats", Location(21.5980, 105.8520), 4.90, 0.92, 0.08, idle_minutes=5),
        Driver("TX04", "Võ Hoàng Yến",   "4_seats", Location(21.5930, 105.8470), 4.20, 0.60, 0.35, idle_minutes=40), # Hủy > 20% -> Bị loại
    ]

    engine = SmartDispatchEngine(drivers, lock)

    # 2 Khách hàng đặt xe cùng tại 1 tọa độ ở cùng 1 giây
    req_a = RideRequest("TRIP_001", "Khách Hoàng", Location(21.5942, 105.8481), Location(21.6050, 105.8600), "4_seats")
    req_b = RideRequest("TRIP_002", "Khách Mai",   Location(21.5942, 105.8481), Location(21.6100, 105.8700), "4_seats")

    results = {}

    def worker(req: RideRequest):
        def driver_ui(drv: Driver, r: RideRequest) -> bool:
            time.sleep(0.3)  # Mô phỏng độ trễ người bấm nút nhận
            return True

        res = engine.dispatch_sequential(req, driver_ui)
        results[req.trip_id] = res

    t1 = threading.Thread(target=worker, args=(req_a,))
    t2 = threading.Thread(target=worker, args=(req_b,))

    t1.start()
    t2.start()

    t1.join()
    t2.join()

    print("\n[KẾT QUẢ PHÂN PHỐI]:")
    for trip_id, res in results.items():
        if res:
            drv, sc = res
            print(f" -> {trip_id}: Khớp thành công với {drv.name} ({drv.id}) | Điểm: {sc.total_score}")
        else:
            print(f" -> {trip_id}: Thất bại, không có tài xế phù hợp.")

    print("\n[TRẠNG THÁI CUỐI CÙNG CỦA TÀI XẾ]:")
    for d in drivers:
        st = "BẬN (Đã nhận cuốc: " + str(d.current_trip_id) + ")" if not d.is_available else "RẢNH"
        print(f" - {d.id} | {d.name:18} | Trạng thái: {st}")


if __name__ == "__main__":
    run_concurrency_demo()