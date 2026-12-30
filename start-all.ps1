$ErrorActionPreference = "Stop"
$RootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $RootDir

Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host " KHOI CHAY HE THONG DAT CHUYEN XE & PHAN PHOI TAI XE " -ForegroundColor Cyan
Write-Host "=====================================================" -ForegroundColor Cyan

# 1. Kiem tra va khoi dong Docker Desktop neu chua chay
function Test-DockerReady {
    cmd /c "docker info >nul 2>&1"
    return ($LASTEXITCODE -eq 0)
}

$dockerReady = Test-DockerReady

if (-not $dockerReady) {
    $dockerExe = "C:\Program Files\Docker\Docker\Docker Desktop.exe"
    if (-not (Test-Path $dockerExe)) {
        Write-Host "[LOI] Khong tim thay Docker Desktop tai: $dockerExe" -ForegroundColor Red
        exit 1
    }

    Write-Host "[1/4] Dang mo Docker Desktop..." -ForegroundColor Yellow
    Start-Process $dockerExe

    $maxWait = 60
    $waited = 0
    while ($waited -lt $maxWait) {
        Start-Sleep -Seconds 3
        $waited += 3
        if (Test-DockerReady) {
            $dockerReady = $true
            break
        }
        Write-Host "      Dang cho Docker Engine san sang ($waited/$maxWait s)..." -ForegroundColor DarkGray
    }

    if (-not $dockerReady) {
        Write-Host "[LOI] Docker Desktop khoi dong qua lau. Hay mo Docker Desktop thu cong roi chay lai." -ForegroundColor Red
        exit 1
    }
}
Write-Host "[1/4] Docker Engine da san sang." -ForegroundColor Green

# 2. Khoi chay RabbitMQ qua docker compose
Write-Host "[2/4] Dang khoi chay RabbitMQ (rabbitmq:3-management)..." -ForegroundColor Yellow
$prevPref = $ErrorActionPreference
$ErrorActionPreference = "Continue"
docker compose up -d
$composeExit = $LASTEXITCODE
$ErrorActionPreference = $prevPref
if ($composeExit -ne 0) {
    Write-Host "[LOI] docker compose up -d that bai." -ForegroundColor Red
    exit 1
}

# Cho cong 5672 cua RabbitMQ san sang
$rabbitReady = $false
for ($i = 0; $i -lt 30; $i++) {
    $tcp = Test-NetConnection -ComputerName "localhost" -Port 5672 -WarningAction SilentlyContinue
    if ($tcp.TcpTestSucceeded) {
        $rabbitReady = $true
        break
    }
    Start-Sleep -Seconds 2
    Write-Host "      Dang cho RabbitMQ mo cong 5672..." -ForegroundColor DarkGray
}
if (-not $rabbitReady) {
    Write-Host "[CANH BAO] RabbitMQ chua mo cong 5672, cac service se tu dong thu ket noi lai." -ForegroundColor Yellow
} else {
    Write-Host "[2/4] RabbitMQ da san sang (AMQP: 5672 | UI: http://localhost:15672)." -ForegroundColor Green
}

# 3. Build solution
Write-Host "[3/4] Dang build solution .NET..." -ForegroundColor Yellow
dotnet build RideHailingSystem.slnx
if ($LASTEXITCODE -ne 0) {
    Write-Host "[LOI] Build solution that bai." -ForegroundColor Red
    exit 1
}
Write-Host "[3/4] Build thanh cong!" -ForegroundColor Green

# 4. Mo 3 cua so PowerShell cho 3 service
Write-Host "[4/4] Dang khoi chay 3 service (NotificationService, MatchingWorker, TripApi)..." -ForegroundColor Yellow

Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$RootDir'; Write-Host '=== NOTIFICATION SERVICE (SignalR: 5002) ===' -ForegroundColor Cyan; dotnet run --project src/NotificationService --no-build --launch-profile http"
Start-Sleep -Seconds 2

Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$RootDir'; Write-Host '=== MATCHING WORKER ===' -ForegroundColor Magenta; dotnet run --project src/MatchingWorker --no-build"
Start-Sleep -Seconds 2

Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$RootDir'; Write-Host '=== TRIP API & PASSENGER CLIENT (5001) ===' -ForegroundColor Green; dotnet run --project src/TripApi --no-build --launch-profile http"
Start-Sleep -Seconds 3

Write-Host ""
Write-Host "HOAN TAT! Dang mo trinh duyet tai http://localhost:5001 ..." -ForegroundColor Green
Start-Process "http://localhost:5001"
