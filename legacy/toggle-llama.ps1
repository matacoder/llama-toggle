#Requires -RunAsAdministrator

Add-Type -AssemblyName PresentationFramework

$SvcName  = 'Qwen36-27B'
$NssmPath = 'C:\llm\nssm\nssm-2.24\win64\nssm.exe'
$Port     = 8080

function Get-VramMB {
    try {
        $out = nvidia-smi --query-gpu=memory.used --format=csv,noheader,nounits 2>$null
        if ($out) { return [int]($out.Trim()) }
    } catch {}
    return -1
}

function Get-ServiceStatus {
    # Не парсим текст nssm (он в UTF-16, ломает -match). Берём статус из Get-Service.
    $svc = Get-Service $SvcName -ErrorAction SilentlyContinue
    if ($svc -and $svc.Status -eq 'Running') { return 'Running' }
    return 'Stopped'
}

function Wait-Health($sec = 60) {
    $s = Get-Date
    while ((Get-Date) -lt $s.AddSeconds($sec)) {
        try {
            $r = Invoke-RestMethod "http://127.0.0.1:$Port/health" -TimeoutSec 2 -ErrorAction Stop
            if ($r.status -eq 'ok') { return $true }
        } catch {}
        Start-Sleep -Milliseconds 800
    }
    return $false
}

# --- Window ---
$win = New-Object System.Windows.Window
$win.Title = 'Llama Toggle'
$win.Width = 400
$win.Height = 200
$win.ResizeMode = 'NoResize'
$win.WindowStartupLocation = 'CenterScreen'

$main = New-Object System.Windows.Controls.Grid
$main.Margin = New-Object System.Windows.Thickness(20)
$win.Content = $main

# Rows
$r0 = New-Object System.Windows.Controls.RowDefinition; $r0.Height = 'Auto'
$r1 = New-Object System.Windows.Controls.RowDefinition; $r1.Height = 'Auto'
$r2 = New-Object System.Windows.Controls.RowDefinition; $r2.Height = '*'
$r3 = New-Object System.Windows.Controls.RowDefinition; $r3.Height = 'Auto'
$main.RowDefinitions.Add($r0) | Out-Null
$main.RowDefinitions.Add($r1) | Out-Null
$main.RowDefinitions.Add($r2) | Out-Null
$main.RowDefinitions.Add($r3) | Out-Null

# Title
$title = New-Object System.Windows.Controls.TextBlock
$title.Text = 'Llama Server'
$title.FontSize = 22
$title.FontWeight = 'Bold'
$title.HorizontalAlignment = 'Center'
$title.Margin = New-Object System.Windows.Thickness(0,5,0,10)
[System.Windows.Controls.Grid]::SetRow($title, 0)
$main.Children.Add($title) | Out-Null

# Status + VRAM
$statusTxt = New-Object System.Windows.Controls.TextBlock
$statusTxt.FontSize = 14
$statusTxt.HorizontalAlignment = 'Center'
$statusTxt.Margin = New-Object System.Windows.Thickness(0,0,0,5)
[System.Windows.Controls.Grid]::SetRow($statusTxt, 1)
$main.Children.Add($statusTxt) | Out-Null

$vramTxt = New-Object System.Windows.Controls.TextBlock
$vramTxt.FontSize = 14
$vramTxt.HorizontalAlignment = 'Center'
$vramTxt.Margin = New-Object System.Windows.Thickness(0,0,0,5)
[System.Windows.Controls.Grid]::SetRow($vramTxt, 1)
$main.Children.Add($vramTxt) | Out-Null

# Button
$btn = New-Object System.Windows.Controls.Button
$btn.FontSize = 20
$btn.FontWeight = 'Bold'
$btn.Height = 55
$btn.HorizontalAlignment = 'Stretch'
$btn.VerticalAlignment = 'Center'
$btn.Margin = New-Object System.Windows.Thickness(0,10,0,10)
[System.Windows.Controls.Grid]::SetRow($btn, 2)
$main.Children.Add($btn) | Out-Null

# Footer
$info = New-Object System.Windows.Controls.TextBlock
$info.Text = "$SvcName : $Port"
$info.FontSize = 10
$info.Foreground = [System.Windows.Media.Brushes]::Gray
$info.HorizontalAlignment = 'Center'
[System.Windows.Controls.Grid]::SetRow($info, 3)
$main.Children.Add($info) | Out-Null

# --- Update UI ---
function Update-UI {
    $st = Get-ServiceStatus
    $vr = Get-VramMB

    if ($st -eq 'Running') {
        $statusTxt.Text = 'Running'
        $statusTxt.Foreground = [System.Windows.Media.Brushes]::Green
        $btn.Content = 'STOP'
        $btn.Background = [System.Windows.Media.Brushes]::IndianRed
        $btn.Foreground = [System.Windows.Media.Brushes]::White
    } else {
        $statusTxt.Text = 'Stopped'
        $statusTxt.Foreground = [System.Windows.Media.Brushes]::Gray
        $btn.Content = 'START'
        $btn.Background = [System.Windows.Media.Brushes]::LightGreen
        $btn.Foreground = [System.Windows.Media.Brushes]::Black
    }

    if ($vr -ge 0) {
        $pct = [math]::Round($vr / 24576 * 100)
        $vramTxt.Text = "VRAM: $vr / 24576 MB ($pct%)"
        if ($pct -gt 80) { $vramTxt.Foreground = [System.Windows.Media.Brushes]::Red }
        elseif ($pct -gt 50) { $vramTxt.Foreground = [System.Windows.Media.Brushes]::Orange }
        else { $vramTxt.Foreground = [System.Windows.Media.Brushes]::Green }
    } else {
        $vramTxt.Text = 'VRAM: N/A'
        $vramTxt.Foreground = [System.Windows.Media.Brushes]::Gray
    }
}

# --- Button click ---
$btn.Add_Click({
    $btn.IsEnabled = $false
    $wasRunning = ((Get-ServiceStatus) -eq 'Running')
    $vramBefore = Get-VramMB

    if ($wasRunning) {
        # Confirm so an accidental click does not kill the server
        $confirm = [System.Windows.MessageBox]::Show(
            "Stop the $SvcName server?", 'Confirm',
            [System.Windows.MessageBoxButton]::YesNo,
            [System.Windows.MessageBoxImage]::Warning)
        if ($confirm -ne [System.Windows.MessageBoxResult]::Yes) {
            $btn.IsEnabled = $true
            Update-UI
            return
        }

        $statusTxt.Text = 'Stopping...'
        $statusTxt.Foreground = [System.Windows.Media.Brushes]::Orange

        Stop-Service $SvcName -ErrorAction SilentlyContinue

        # Wait for stop
        $s = Get-Date
        while ((Get-Date) -lt $s.AddSeconds(15)) {
            if ((Get-ServiceStatus) -eq 'Stopped') { break }
            Start-Sleep -Milliseconds 500
        }

        $vramAfter = Get-VramMB
        $freed = if ($vramBefore -gt 0 -and $vramAfter -gt 0) { $vramBefore - $vramAfter } else { '?' }

        $statusTxt.Text = "Stopped (freed $freed MB)"
        $statusTxt.Foreground = [System.Windows.Media.Brushes]::Gray
        Update-UI

    } else {
        $statusTxt.Text = 'Starting...'
        $statusTxt.Foreground = [System.Windows.Media.Brushes]::Orange

        Start-Service $SvcName -ErrorAction SilentlyContinue

        $up = Wait-Health 90

        if ($up) {
            $vramAfter = Get-VramMB
            $used = if ($vramBefore -gt 0 -and $vramAfter -gt 0) { $vramAfter - $vramBefore } else { '?' }
            $statusTxt.Text = "Started (using ~$used MB)"
            $statusTxt.Foreground = [System.Windows.Media.Brushes]::Green
        } else {
            $statusTxt.Text = 'Start failed'
            $statusTxt.Foreground = [System.Windows.Media.Brushes]::Red
        }
        Update-UI
    }

    $btn.IsEnabled = $true
})

Update-UI
$win.ShowDialog() | Out-Null
