# Dựng/cập nhật môi trường dev trên chính máy này bằng Docker Compose.
# Dùng: .\scripts\deploy-dev.ps1            (build image mới rồi chạy)
#       .\scripts\deploy-dev.ps1 -NoBuild   (chỉ khởi động lại với image hiện có)
param([switch]$NoBuild)
# Docker ghi tiến trình ra stderr; Windows PowerShell 5.1 sẽ coi đó là lỗi nếu để 'Stop'. Ta kiểm tra $LASTEXITCODE thay thế.
$ErrorActionPreference = 'Continue'
Set-Location (Split-Path $PSScriptRoot -Parent)

if (-not (Test-Path .env)) { throw 'Thiếu file .env (xem .env.example).' }
docker info *> $null
if ($LASTEXITCODE -ne 0) { throw 'Docker chưa chạy. Mở Docker Desktop rồi thử lại.' }

# Tên image local khớp API_IMAGE trong .env (mặc định kv-test:local).
$image = ((Get-Content .env | Where-Object { $_ -match '^API_IMAGE=' }) -replace '^API_IMAGE=', '') | Select-Object -First 1
if (-not $image) { $image = 'kv-test:local' }

if (-not $NoBuild) { docker build -t $image . ; if ($LASTEXITCODE) { throw 'Build image lỗi.' } }
docker compose up -d
if ($LASTEXITCODE) { throw 'docker compose up lỗi.' }

$port = ((Get-Content .env | Where-Object { $_ -match '^API_PORT=' }) -replace '^API_PORT=', '') | Select-Object -First 1
if (-not $port) { $port = 8080 }
$ok = $false
foreach ($i in 1..40) {
    try { if ((Invoke-WebRequest "http://localhost:$port/health" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200) { $ok = $true; break } } catch { Start-Sleep 3 }
}
if (-not $ok) { throw "API chưa healthy. Xem: docker compose logs api" }

$ip = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.InterfaceAlias -like 'Wi-Fi*' -or $_.InterfaceAlias -like 'Ethernet*' } | Select-Object -First 1).IPAddress
Write-Host "Dev đã chạy: http://localhost:$port  |  Máy khác trong LAN: http://${ip}:$port"