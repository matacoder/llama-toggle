# Сборка LlamaToggle.exe (без .NET SDK, штатным csc из .NET Framework)
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$dir = $PSScriptRoot

$sources = @(
  'Config.cs','Theme.cs','Lang.cs','Settings.cs','Profile.cs','ProfileStore.cs','JsonPretty.cs',
  'ServiceOps.cs','NssmManager.cs','Provisioner.cs',
  'ProvisionForm.cs','ProfileEditorForm.cs','MainForm.cs'
) | ForEach-Object { Join-Path $dir $_ }

& $csc /nologo /target:winexe /codepage:65001 `
    /out:"$dir\LlamaToggle.exe" `
    /win32manifest:"$dir\app.manifest" `
    /win32icon:"$dir\app.ico" `
    /reference:System.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    /reference:System.ServiceProcess.dll `
    /reference:System.Web.Extensions.dll `
    /reference:System.IO.Compression.dll `
    /reference:System.IO.Compression.FileSystem.dll `
    $sources

if ($LASTEXITCODE -eq 0) {
    Write-Host "OK -> $dir\LlamaToggle.exe" -ForegroundColor Green
} else {
    Write-Host "Build failed ($LASTEXITCODE)" -ForegroundColor Red
    exit 1
}
