<#
=====================================================================
 Qwen3.6-27B always-on server on Windows 11 (single RTX 3090)
 llama.cpp (CUDA 12) + MTP speculative decoding + NSSM service
---------------------------------------------------------------------
 ЗАПУСК: правый клик по файлу -> "Run with PowerShell" ОТ ИМЕНИ
 АДМИНИСТРАТОРА, либо в admin-PowerShell:
   Set-ExecutionPolicy -Scope Process Bypass -Force
   .\setup-qwen36-27b-service.ps1

 Что делает:
   1. Качает свежий Windows-билд llama.cpp на CUDA 12 (не 13.2 - там баг)
   2. Качает NSSM (менеджер сервисов)
   3. Регистрирует автозапускающийся сервис с MTP-ускорением
   4. Стартует сервис (модель ~17 ГБ подтянется при первом запуске)

 Эндпоинт после старта: http://127.0.0.1:8080/v1
=====================================================================
#>

#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

# ---- Настройки (правь при желании) ----------------------------------
$Dir        = 'C:\llm'                                   # рабочая папка
$SvcName    = 'Qwen36-27B'                               # имя сервиса
$ModelRepo  = 'unsloth/Qwen3.6-27B-MTP-GGUF:Q4_K_M'      # MTP-вариант GGUF
$Port       = 8080
# Аргументы llama-server: вся dense-модель в VRAM + MTP + квант KV-кэша
$LlamaArgs  = "-hf $ModelRepo -ngl 99 --no-mmap -fa on -ub 512 " +
              "-c 131072 -ctk q8_0 -ctv q8_0 --kv-unified " +
              "--spec-type draft-mtp --spec-draft-n-max 2 --jinja " +
              "--temp 0.6 --top-p 0.95 --top-k 20 " +
              "--host 0.0.0.0 --port $Port"   # 0.0.0.0 = слушать LAN и Tailscale, не только localhost
# ---------------------------------------------------------------------

Write-Host "==> Рабочая папка: $Dir" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $Dir | Out-Null

# Умная загрузка: качает только если файла нет или размер не совпал с сервером.
function Get-IfNeeded($Url, $OutFile) {
    $remoteSize = $null
    try { $remoteSize = (Invoke-WebRequest $Url -Method Head -UseBasicParsing).Headers['Content-Length'] } catch {}
    if (Test-Path $OutFile) {
        $localSize = (Get-Item $OutFile).Length
        if ($remoteSize -and [long]$remoteSize -eq $localSize) {
            Write-Host "    уже скачано, пропускаю: $(Split-Path $OutFile -Leaf)" -ForegroundColor DarkGray
            return
        }
        Write-Host "    докачиваю (размер не совпал): $(Split-Path $OutFile -Leaf)" -ForegroundColor DarkGray
    }
    Invoke-WebRequest $Url -OutFile $OutFile
}

# 1. llama.cpp (Windows, CUDA 12, x64) ---------------------------------
# ВАЖНО: в релизе ДВА похожих архива - основной билд (с llama-server.exe)
# и cudart-* (только CUDA-DLL). Берём ОБА: первый с явным исключением
# 'cudart', второй отдельно, распаковываем в одну папку.
Write-Host "==> Проверяю llama.cpp (CUDA 12)..." -ForegroundColor Cyan
$server = (Get-ChildItem "$Dir\llama" -Recurse -Filter 'llama-server.exe' -ErrorAction SilentlyContinue | Select-Object -First 1).FullName

if ($server) {
    Write-Host "    llama-server.exe уже на месте, скачивание пропускаю." -ForegroundColor DarkGray
} else {
    $rel = Invoke-RestMethod 'https://api.github.com/repos/ggml-org/llama.cpp/releases/latest' -Headers @{ 'User-Agent' = 'ps' }

    # Основной билд: win + cuda-12 + x64, но НЕ cudart
    $main = $rel.assets |
        Where-Object { $_.name -match 'win' -and $_.name -match 'cuda-12' -and $_.name -match 'x64' -and $_.name -like '*.zip' -and $_.name -notmatch 'cudart' } |
        Select-Object -First 1
    if (-not $main) {
        Write-Host "Ассеты в релизе:" -ForegroundColor Yellow
        $rel.assets.name | Where-Object { $_ -match 'win' } | ForEach-Object { Write-Host "   $_" }
        throw "Основной CUDA-12 билд не найден. Скачай нужный zip вручную в $Dir\llama со страницы https://github.com/ggml-org/llama.cpp/releases"
    }
    Write-Host "    билд:   $($main.name)" -ForegroundColor DarkGray
    Get-IfNeeded $main.browser_download_url "$Dir\llama.zip"
    Expand-Archive "$Dir\llama.zip" "$Dir\llama" -Force

    # CUDA-рантайм (cudart) - распаковываем в ту же папку, рядом с exe
    $cud = $rel.assets |
        Where-Object { $_.name -match 'cudart' -and $_.name -match 'cuda-12' -and $_.name -like '*.zip' } |
        Select-Object -First 1
    if ($cud) {
        Write-Host "    cudart: $($cud.name)" -ForegroundColor DarkGray
        Get-IfNeeded $cud.browser_download_url "$Dir\cudart.zip"
        Expand-Archive "$Dir\cudart.zip" "$Dir\llama" -Force
    } else {
        Write-Host "    cudart отдельным архивом не найден (возможно, DLL уже внутри билда)." -ForegroundColor DarkGray
    }

    $server = (Get-ChildItem "$Dir\llama" -Recurse -Filter 'llama-server.exe' | Select-Object -First 1).FullName
    if (-not $server) { throw "llama-server.exe не найден в распакованном архиве." }
}
Write-Host "    llama-server: $server" -ForegroundColor DarkGray

# 2. NSSM --------------------------------------------------------------
Write-Host "==> Проверяю NSSM..." -ForegroundColor Cyan
$nssm = "$Dir\nssm\nssm-2.24\win64\nssm.exe"
if (-not (Test-Path $nssm)) {
    Get-IfNeeded 'https://nssm.cc/release/nssm-2.24.zip' "$Dir\nssm.zip"
    Expand-Archive "$Dir\nssm.zip" "$Dir\nssm" -Force
}
if (-not (Test-Path $nssm)) { throw "nssm.exe не найден." }

# 3. Регистрация сервиса ----------------------------------------------
Write-Host "==> Регистрирую сервис '$SvcName'..." -ForegroundColor Cyan
# Снести старую версию сервиса, если была
& $nssm stop    $SvcName 2>$null | Out-Null
& $nssm remove  $SvcName confirm 2>$null | Out-Null

& $nssm install $SvcName $server $LlamaArgs
& $nssm set     $SvcName AppDirectory (Split-Path $server)
& $nssm set     $SvcName Start SERVICE_AUTO_START
& $nssm set     $SvcName AppExit Default Restart
& $nssm set     $SvcName AppRestartDelay 5000          # пауза перед рестартом, чтобы не было петли при OOM
& $nssm set     $SvcName AppStdout "$Dir\$SvcName.log"
& $nssm set     $SvcName AppStderr "$Dir\$SvcName.log"
& $nssm set     $SvcName AppStdoutCreationDisposition 2
& $nssm set     $SvcName AppStderrCreationDisposition 2
& $nssm set     $SvcName AppRotateFiles 1              # ротация логов
& $nssm set     $SvcName AppRotateOnline 1
& $nssm set     $SvcName AppRotateBytes 10485760       # ротировать при >10 МБ
& $nssm set     $SvcName DisplayName "Qwen3.6-27B llama.cpp server"

# 3b. Фаервол: пускаем только локальную подсеть и Tailscale (100.64.0.0/10),
#     наружу порт не открываем.
Write-Host "==> Настраиваю фаервол (LAN + Tailscale)..." -ForegroundColor Cyan
$fwName = "$SvcName llama.cpp (LAN+Tailscale)"
Remove-NetFirewallRule -DisplayName $fwName -ErrorAction SilentlyContinue
New-NetFirewallRule -DisplayName $fwName -Direction Inbound -Action Allow -Protocol TCP `
    -LocalPort $Port -RemoteAddress @("LocalSubnet","100.64.0.0/10") -Profile Any | Out-Null

# 4. Старт -------------------------------------------------------------
Write-Host "==> Стартую..." -ForegroundColor Cyan
& $nssm start $SvcName

# Ждём, пока сервер реально поднимется (первый запуск может качать модель)
Write-Host "==> Жду ответа /health (Ctrl+C чтобы прекратить ожидание, сервис останется жить)..." -ForegroundColor Cyan
$up = $false
foreach ($i in 1..120) {
    try {
        if ((Invoke-RestMethod "http://127.0.0.1:$Port/health" -TimeoutSec 3).status -eq 'ok') { $up = $true; break }
    } catch {}
    Start-Sleep -Seconds 5
}
if ($up) { Write-Host "    сервер отвечает: http://127.0.0.1:$Port" -ForegroundColor Green }
else     { Write-Host "    пока не отвечает - смотри лог (модель ещё может качаться/грузиться)." -ForegroundColor Yellow }

Write-Host ""
Write-Host "=====================================================================" -ForegroundColor Green
Write-Host " Готово. Сервис '$SvcName' зарегистрирован (автозапуск при старте ОС)." -ForegroundColor Green
Write-Host " Первый запуск качает ~17 ГБ модели - сервер ответит ПОСЛЕ загрузки." -ForegroundColor Green
Write-Host " Прогресс/ошибки:  $Dir\$SvcName.log" -ForegroundColor Green
Write-Host " Эндпоинт:         http://127.0.0.1:$Port/v1" -ForegroundColor Green
Write-Host "---------------------------------------------------------------------" -ForegroundColor Green
Write-Host " Управление:" -ForegroundColor Green
Write-Host "   nssm restart $SvcName   |   nssm stop $SvcName   |   nssm edit $SvcName" -ForegroundColor Green
Write-Host "   (nssm.exe лежит в $Dir\nssm\nssm-2.24\win64\)" -ForegroundColor Green
Write-Host "=====================================================================" -ForegroundColor Green

<#
---------------------------------------------------------------------
 ВОЗМОЖНЫЕ ГРАБЛИ:

 * Ошибка про cudart64_*.dll / cublas*.dll в логе (редко):
     если скрипт не нашёл cudart отдельным архивом, а в билде их нет -
     скачай со страницы того же релиза ассет cudart-llama-bin-win-cuda-12.*
     и распакуй в папку с llama-server.exe ($Dir\llama\...).

 * Тег кванта Q4_K_M не найден:
     открой https://huggingface.co/unsloth/Qwen3.6-27B-MTP-GGUF ,
     посмотри точное имя (бывает Q4_K_S) и поправь $ModelRepo сверху.

 * Скорость: покрути --spec-draft-n-max 2 против 3 (через nssm edit).
     Код/структурированный вывод обычно быстрее на 3, свободный текст
     иногда на 2 или без MTP.

 * Контекст: на 3090 (24 ГБ) с включённым vision (mmproj) + MTP
     ПОТОЛОК = 128k (-c 131072). Замеры на этой машине:
       128k -> ~44 tok/s  (всё на GPU)
       160k -> ~16 tok/s  (KV-кэш спилит в CPU/RAM)
       192k -> ~15 tok/s  (то же)
     Чтобы получить больше контекста, надо освободить VRAM:
       - убрать vision: добавить --no-mmproj (освобождает ~1.2 ГБ),
         тогда можно пробовать 160k;
       - либо взять квант поменьше (Q4_K_S / IQ4_XS).
     Симптом нехватки VRAM = резкое падение tok/s (спил в RAM), а НЕ
     ошибка загрузки.
---------------------------------------------------------------------
#>
