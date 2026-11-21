"""
SMART RIDE-HAILING & DISPATCH SYSTEM - FASTAPI BACKEND
======================================================
Hỗ trợ:
  1. REST API: Tính giá cước động (Surge Pricing), Đặt xe & Điều phối thông minh.
  2. Quản lý Địa điểm (Landmarks & Multi-City Support: Thái Nguyên, Hà Nội, TP.HCM).
  3. WebSocket Endpoint: Truyền tải vị trí GPS tài xế theo thời gian thực (Real-time Driver Telemetry Tracking).
  4. Quản lý trạng thái đội xe và Khóa phân tán (Redis Distributed Lock).
"""

import sys
import io
import math
import time
import asyncio
import uuid
import random
from typing import List, Dict, Optional
from fastapi import FastAPI, WebSocket, WebSocketDisconnect
from fastapi.responses import HTMLResponse
from fastapi.middleware.cors import CORSMiddleware
from pydantic import BaseModel

from dispatch_engine import (
    Location, Driver, RideRequest, CandidateScore,
    SmartDispatchEngine, RedisDistributedLock, haversine_distance
)

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding='utf-8')
        sys.stderr.reconfigure(encoding='utf-8')
    except Exception:
        pass

app = FastAPI(
    title="Smart Ride-Hailing & Real-Time Dispatch System",
    description="Hệ thống Điều phối Tài xế & Đặt chuyến Thông minh theo Thời gian thực",
    version="2.1.0"
)

app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)


# ============================================================================
# 1. CẤU HÌNH THÀNH PHỐ & DANH SÁCH ĐỊA ĐIỂM (LANDMARKS)
# ============================================================================

CITIES_DATA = {
    "thai_nguyen": {
        "name": "TP. Thái Nguyên",
        "center": {"lat": 21.5942, "lng": 105.8481},
        "zoom": 15,
        "landmarks": [
            {"id": "tn_1", "name": "Quảng trường Võ Nguyên Giáp", "lat": 21.5950, "lng": 105.8480, "icon": "🏛️", "desc": "Trung tâm hành chính & lễ hội"},
            {"id": "tn_2", "name": "Bệnh viện Đa khoa TW Thái Nguyên", "lat": 21.5910, "lng": 105.8450, "icon": "🏥", "desc": "Số 479 Lương Ngọc Quyến"},
            {"id": "tn_3", "name": "Đại học Sư phạm Thái Nguyên", "lat": 21.5840, "lng": 105.8270, "icon": "🏫", "desc": "Số 20 Lương Ngọc Quyến"},
            {"id": "tn_4", "name": "Vincom Plaza Thái Nguyên", "lat": 21.5930, "lng": 105.8420, "icon": "🏢", "desc": "Số 284 Lương Ngọc Quyến"},
            {"id": "tn_5", "name": "Bến xe Trung tâm Thái Nguyên", "lat": 21.5790, "lng": 105.8550, "icon": "🚌", "desc": "Ngõ 398 Thống Nhất"},
            {"id": "tn_6", "name": "Bảo tàng Văn hóa các Dân tộc VN", "lat": 21.5925, "lng": 105.8445, "icon": "🏛️", "desc": "Số 1 Đội Cấn, TP. Thái Nguyên"},
            {"id": "tn_7", "name": "Chợ Thái (Chợ Trung tâm)", "lat": 21.5965, "lng": 105.8440, "icon": "🛍️", "desc": "Phường Trưng Vương"},
            {"id": "tn_8", "name": "Đại học Y Dược Thái Nguyên", "lat": 21.5880, "lng": 105.8360, "icon": "🏫", "desc": "Số 284 đường Lương Ngọc Quyến"}
        ]
    },
    "ha_noi": {
        "name": "Thủ đô Hà Nội",
        "center": {"lat": 21.0285, "lng": 105.8542},
        "zoom": 14,
        "landmarks": [
            {"id": "hn_1", "name": "Hồ Hoàn Kiếm (Tháp Rùa)", "lat": 21.0285, "lng": 105.8542, "icon": "🏛️", "desc": "Trung tâm Hoàn Kiếm"},
            {"id": "hn_2", "name": "Nhà hát Lớn Hà Nội", "lat": 21.0245, "lng": 105.8575, "icon": "🎭", "desc": "Số 1 Tràng Tiền"},
            {"id": "hn_3", "name": "Bệnh viện Bạch Mai", "lat": 20.9980, "lng": 105.8410, "icon": "🏥", "desc": "78 Giải Phóng, Đống Đa"},
            {"id": "hn_4", "name": "Đại học Bách Khoa Hà Nội", "lat": 21.0050, "lng": 105.8430, "icon": "🏫", "desc": "Số 1 Đại Cồ Việt"},
            {"id": "hn_5", "name": "Vincom Center Bà Triệu", "lat": 21.0115, "lng": 105.8495, "icon": "🏢", "desc": "191 Bà Triệu, Hai Bà Trưng"},
            {"id": "hn_6", "name": "Bến xe Mỹ Đình", "lat": 21.0280, "lng": 105.7780, "icon": "🚌", "desc": "20 Phạm Hùng, Nam Từ Liêm"}
        ]
    },
    "ho_chi_minh": {
        "name": "TP. Hồ Chí Minh",
        "center": {"lat": 10.7769, "lng": 106.7009},
        "zoom": 14,
        "landmarks": [
            {"id": "sg_1", "name": "Chợ Bến Thành", "lat": 10.7725, "lng": 106.6980, "icon": "🛍️", "desc": "Quận 1, TP.HCM"},
            {"id": "sg_2", "name": "Nhà thờ Đức Bà & Dinh Độc Lập", "lat": 10.7770, "lng": 106.6990, "icon": "🏛️", "desc": "Công trường Công Xã Paris"},
            {"id": "sg_3", "name": "Tòa nhà Landmark 81", "lat": 10.7950, "lng": 106.7215, "icon": "🏢", "desc": "Vinhomes Central Park, Bình Thạnh"},
            {"id": "sg_4", "name": "Bệnh viện Chợ Rẫy", "lat": 10.7550, "lng": 106.6590, "icon": "🏥", "desc": "201B Nguyễn Chí Thanh, Quận 5"},
            {"id": "sg_5", "name": "Sân bay Quốc tế Tân Sơn Nhất", "lat": 10.8185, "lng": 106.6588, "icon": "✈️", "desc": "Trường Sơn, Tân Bình"}
        ]
    }
}

current_city_key = "thai_nguyen"
driver_pool: List[Driver] = []
lock_manager = RedisDistributedLock()
active_trips: Dict[str, dict] = {}


def generate_city_drivers(city_key: str):
    """Sinh ngẫu nhiên đội xe thực tế xung quanh tâm thành phố được chọn."""
    global driver_pool
    city = CITIES_DATA.get(city_key, CITIES_DATA["thai_nguyen"])
    c_lat = city["center"]["lat"]
    c_lng = city["center"]["lng"]

    first_names = ["Nguyễn", "Trần", "Lê", "Phạm", "Hoàng", "Vũ", "Đặng", "Bùi", "Đỗ", "Hồ"]
    mid_names = ["Văn", "Đình", "Hoàng", "Quốc", "Thị", "Quang", "Minh", "Hải", "Tuấn", "Thanh"]
    last_names = ["Hùng", "Trọng", "Nam", "Dũng", "Anh", "Em", "Phương", "Hải", "Bình", "Cường", "Tâm", "Khang"]

    types_pool = ["4_seats", "4_seats", "4_seats", "7_seats", "7_seats", "bike", "bike", "bike", "bike"]
    drivers = []

    # Cố định seed nhỏ theo city_key để kết quả lặp lại ổn định
    random.seed(42 + len(city_key))

    for i in range(1, 13):
        d_id = f"TX{i:02d}"
        full_name = f"{random.choice(first_names)} {random.choice(mid_names)} {random.choice(last_names)}"
        v_type = types_pool[(i - 1) % len(types_pool)]
        
        # Tạo tọa độ tản mác trong bán kính ~1.5 - 2.5km quanh tâm
        d_lat = c_lat + random.uniform(-0.015, 0.015)
        d_lng = c_lng + random.uniform(-0.015, 0.015)
        rating = round(random.uniform(4.60, 5.00), 2)
        acc_rate = round(random.uniform(0.85, 0.99), 2)
        canc_rate = round(random.uniform(0.01, 0.08), 2)
        idle_min = random.choice([5, 10, 15, 25, 35, 45, 55])

        drivers.append(Driver(
            id=d_id,
            name=full_name,
            vehicle_type=v_type,
            location=Location(round(d_lat, 6), round(d_lng, 6)),
            rating=rating,
            acceptance_rate=acc_rate,
            cancellation_rate=canc_rate,
            idle_minutes=idle_min,
            is_available=True,
            current_trip_id=None
        ))

    driver_pool = drivers

# Khởi tạo đội xe ban đầu
generate_city_drivers(current_city_key)


# ============================================================================
# 2. DYNAMIC PRICING ENGINE (SURGE PRICING)
# ============================================================================

def calculate_fare(distance_km: float, vehicle_type: str, available_count: int) -> dict:
    base_fares = {"bike": 12000, "4_seats": 25000, "7_seats": 32000}
    per_km_rates = {"bike": 5000, "4_seats": 11500, "7_seats": 14500}

    base = base_fares.get(vehicle_type, 25000)
    per_km = per_km_rates.get(vehicle_type, 11500)

    if available_count == 0:
        surge = 1.8
        surge_reason = "Khu vực đang hết xe - Giá cao điểm x1.8"
    elif available_count == 1:
        surge = 1.4
        surge_reason = "Nhu cầu cao, chỉ còn 1 xe rảnh - Giá cao điểm x1.4"
    elif available_count == 2:
        surge = 1.2
        surge_reason = "Nhu cầu tăng nhẹ - Giá x1.2"
    else:
        surge = 1.0
        surge_reason = "Giá tiêu chuẩn (Bình thường)"

    raw_fare = base + (distance_km * per_km)
    final_fare = int(round((raw_fare * surge) / 1000) * 1000)

    return {
        "distance_km": round(distance_km, 2),
        "base_fare": base,
        "per_km_rate": per_km,
        "surge_multiplier": surge,
        "surge_reason": surge_reason,
        "final_fare": final_fare,
    }


# ============================================================================
# 3. REQUEST / RESPONSE SCHEMAS
# ============================================================================

class QuoteRequest(BaseModel):
    pickup_lat: float
    pickup_lng: float
    dropoff_lat: float
    dropoff_lng: float
    vehicle_type: str


class BookRideRequest(BaseModel):
    pickup_lat: float
    pickup_lng: float
    dropoff_lat: float
    dropoff_lng: float
    vehicle_type: str
    passenger_name: Optional[str] = "Khách hàng"
    pickup_name: Optional[str] = "Điểm đón"
    dropoff_name: Optional[str] = "Điểm đến"


class SwitchCityRequest(BaseModel):
    city_key: str


# ============================================================================
# 4. REST API ENDPOINTS
# ============================================================================

@app.get("/", response_class=HTMLResponse)
def index_page():
    with open("index.html", "r", encoding="utf-8") as f:
        return f.read()


@app.get("/api/config")
def get_system_config():
    """Trả về cấu hình thành phố hiện tại và danh sách địa điểm nổi bật."""
    city = CITIES_DATA.get(current_city_key, CITIES_DATA["thai_nguyen"])
    return {
        "current_city": current_city_key,
        "city_name": city["name"],
        "center": city["center"],
        "zoom": city["zoom"],
        "landmarks": city["landmarks"],
        "available_cities": [
            {"key": k, "name": v["name"]} for k, v in CITIES_DATA.items()
        ]
    }


@app.post("/api/city")
def switch_city(req: SwitchCityRequest):
    """Chuyển đổi thành phố hoạt động và tạo lại đội xe ở thành phố đó."""
    global current_city_key
    if req.city_key in CITIES_DATA:
        current_city_key = req.city_key
        generate_city_drivers(current_city_key)
        active_trips.clear()
        city = CITIES_DATA[current_city_key]
        return {
            "success": True,
            "current_city": current_city_key,
            "city_name": city["name"],
            "center": city["center"],
            "zoom": city["zoom"],
            "landmarks": city["landmarks"]
        }
    return {"success": False, "message": "Thành phố không hợp lệ"}


@app.get("/api/drivers")
def get_drivers():
    """Trả về danh sách tài xế cùng tọa độ và trạng thái hiện tại."""
    return [d.to_dict() for d in driver_pool]


@app.post("/api/quote")
def quote_ride(req: QuoteRequest):
    trip_distance = haversine_distance(
        Location(req.pickup_lat, req.pickup_lng),
        Location(req.dropoff_lat, req.dropoff_lng)
    )
    available_cnt = sum(1 for d in driver_pool if d.vehicle_type == req.vehicle_type and d.is_available)
    pricing = calculate_fare(trip_distance, req.vehicle_type, available_count=available_cnt)
    return {"success": True, "pricing": pricing, "available_drivers": available_cnt}


@app.post("/api/book")
def book_ride(req: BookRideRequest):
    trip_id = f"TRIP_{uuid.uuid4().hex[:8].upper()}"
    pickup = Location(req.pickup_lat, req.pickup_lng)
    dropoff = Location(req.dropoff_lat, req.dropoff_lng)

    trip_distance = haversine_distance(pickup, dropoff)
    available_cnt = sum(1 for d in driver_pool if d.vehicle_type == req.vehicle_type and d.is_available)
    pricing = calculate_fare(trip_distance, req.vehicle_type, available_count=available_cnt)

    ride_req = RideRequest(
        trip_id=trip_id,
        passenger_id=req.passenger_name or "USER_01",
        pickup=pickup,
        dropoff=dropoff,
        vehicle_type=req.vehicle_type,
        max_radius_km=4.5
    )

    engine = SmartDispatchEngine(driver_pool, lock_client=lock_manager)
    ranked_candidates = engine.rank_candidates(ride_req)

    if not ranked_candidates:
        return {
            "success": False,
            "message": f"Không có tài xế xe [{req.vehicle_type}] nào rảnh trong bán kính 4.5 km!",
            "pricing": pricing,
            "candidates": []
        }

    matched = engine.dispatch_sequential(ride_req, lambda drv, r: True)
    if not matched:
        return {
            "success": False,
            "message": "Tất cả tài xế tiềm năng đều đang bận hoặc đã từ chối cuốc.",
            "pricing": pricing,
            "candidates": [c.to_dict() for c in ranked_candidates]
        }

    matched_driver, candidate_score = matched

    active_trips[trip_id] = {
        "trip_id": trip_id,
        "driver_id": matched_driver.id,
        "pickup": pickup.to_dict(),
        "dropoff": dropoff.to_dict(),
        "pickup_name": req.pickup_name,
        "dropoff_name": req.dropoff_name,
        "status": "ACCEPTED",
    }

    return {
        "success": True,
        "trip_id": trip_id,
        "pricing": pricing,
        "matched_driver": candidate_score.to_dict(),
        "all_candidates": [c.to_dict() for c in ranked_candidates],
    }


@app.post("/api/reset")
def reset_system():
    generate_city_drivers(current_city_key)
    active_trips.clear()
    return {"success": True, "message": "Đã đặt lại trạng thái toàn bộ tài xế về Sẵn sàng."}


# ============================================================================
# 5. WEBSOCKET REAL-TIME DRIVER GPS TELEMETRY TRACKING
# ============================================================================

@app.websocket("/ws/tracking/{trip_id}")
async def websocket_tracking(websocket: WebSocket, trip_id: str):
    await websocket.accept()
    trip = active_trips.get(trip_id)
    if not trip:
        await websocket.send_json({"error": "Chuyến đi không tồn tại hoặc đã kết thúc"})
        await websocket.close()
        return

    driver = next((d for d in driver_pool if d.id == trip["driver_id"]), None)
    if not driver:
        await websocket.send_json({"error": "Không tìm thấy tài xế"})
        await websocket.close()
        return

    start_lat = driver.location.lat
    start_lng = driver.location.lng
    target_lat = trip["pickup"]["lat"]
    target_lng = trip["pickup"]["lng"]

    steps = 15

    try:
        for step in range(1, steps + 1):
            ratio = step / steps
            current_lat = start_lat + (target_lat - start_lat) * ratio
            current_lng = start_lng + (target_lng - start_lng) * ratio

            driver.location.lat = current_lat
            driver.location.lng = current_lng

            d_lng = target_lng - start_lng
            y = math.sin(d_lng) * math.cos(target_lat)
            x = (math.cos(start_lat) * math.sin(target_lat) -
                 math.sin(start_lat) * math.cos(target_lat) * math.cos(d_lng))
            bearing = (math.degrees(math.atan2(y, x)) + 360) % 360

            remaining_eta_sec = max(0, steps - step)

            payload = {
                "trip_id": trip_id,
                "driver_id": driver.id,
                "driver_name": driver.name,
                "lat": current_lat,
                "lng": current_lng,
                "bearing": round(bearing, 1),
                "progress_percent": round(ratio * 100, 1),
                "eta_seconds": remaining_eta_sec,
                "status": "ARRIVED" if step == steps else "MOVING_TO_PICKUP"
            }

            await websocket.send_json(payload)
            if step == steps:
                break
            await asyncio.sleep(1.0)

    except WebSocketDisconnect:
        pass