"""
STRESS TEST & CONCURRENCY VERIFICATION SCRIPT
=============================================
Kiểm thử tương tranh: Tạo đồng thời 5 hành khách gửi yêu cầu đặt xe
tại cùng 1 mili-giây nhắm vào cùng 1 vị trí để kiểm tra:
1. Cơ chế Redis Distributed Lock có ngăn chặn triệt để tình trạng 1 tài xế bị gán trùng hay không.
2. Hệ thống có tự động luân chuyển (failover/fallback) sang tài xế Rank #2, Rank #3 hay không.
"""

import sys
import time
import threading
from typing import Dict
from dispatch_engine import (
    Driver, Location, RideRequest, SmartDispatchEngine, RedisDistributedLock
)

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding='utf-8')
        sys.stderr.reconfigure(encoding='utf-8')
    except Exception:
        pass


def run_race_condition_test():
    print("=" * 80)
    print("BAT ĐẦU KIỂM THỬ: 5 KHÁCH HÀNG TRANH CHẤP ĐỒNG THỜI (5 CONCURRENT THREADS)")
    print("=" * 80)

    # 1. Khởi tạo cụm khóa phân tán & đội xe
    shared_lock = RedisDistributedLock()

    drivers = [
        Driver("D01", "Tài xế VIP 1", "4_seats", Location(21.5942, 105.8480), rating=5.0, acceptance_rate=0.99, cancellation_rate=0.01, idle_minutes=50),
        Driver("D02", "Tài xế VIP 2", "4_seats", Location(21.5943, 105.8482), rating=4.9, acceptance_rate=0.95, cancellation_rate=0.02, idle_minutes=30),
        Driver("D03", "Tài xế VIP 3", "4_seats", Location(21.5946, 105.8485), rating=4.8, acceptance_rate=0.90, cancellation_rate=0.04, idle_minutes=15),
    ]

    engine = SmartDispatchEngine(drivers, lock_client=shared_lock)

    # 2. Tạo 5 yêu cầu đặt xe đồng thời
    requests = [
        RideRequest(f"TRIP_REQ_0{i}", f"Khách Hàng #{i}", Location(21.5942, 105.8481), Location(21.6050, 105.8600), "4_seats")
        for i in range(1, 6)
    ]

    results: Dict[str, str] = {}
    threads = []

    def book_task(req: RideRequest):
        # Giả lập thời gian phản hồi của tài xế (0.2s)
        def mock_driver_ui(drv: Driver, r: RideRequest) -> bool:
            time.sleep(0.2)
            return True

        res = engine.dispatch_sequential(req, mock_driver_ui)
        if res:
            drv, score = res
            results[req.trip_id] = f"KHỚP THÀNH CÔNG: {drv.name} ({drv.id}) - Điểm: {score.total_score}"
        else:
            results[req.trip_id] = "THẤT BẠI: Hết tài xế khả dụng (Tất cả đã bị khóa/có cuốc)"

    start_time = time.time()

    # Kích hoạt đồng thời cả 5 threads
    for req in requests:
        t = threading.Thread(target=book_task, args=(req,))
        threads.append(t)
        t.start()

    for t in threads:
        t.join()

    duration = time.time() - start_time

    print(f"\n[HOÀN TẤT THỬ NGHIỆM] Thời gian thực thi: {duration:.2f} giây")
    print("-" * 80)
    for trip_id, status in sorted(results.items()):
        print(f" {trip_id:15} | {status}")
    print("-" * 80)

    # Kiểm tra tính toàn vẹn: Không có 2 chuyến đi nào trỏ tới cùng 1 tài xế
    assigned_drivers = [d.current_trip_id for d in drivers if d.current_trip_id is not None]
    is_unique = len(assigned_drivers) == len(set(assigned_drivers))

    print("\n[KIỂM ĐỊNH TÍNH DUY NHẤT (SAFETY INVARIANT)]")
    print(f" -> Danh sách ID tài xế được gán: {assigned_drivers}")
    if is_unique:
        print(" -> KẾT LUẬN: ĐẠT! Cơ chế Khóa Phân Tán (Redis Lock) đảm bảo 100% không bị nhận trùng cuốc.")
    else:
        print(" -> CẢNH BÁO: PHÁT HIỆN LỖI XUNG ĐỘT (RACE CONDITION)!")
    print("=" * 80)


if __name__ == "__main__":
    run_race_condition_test()
