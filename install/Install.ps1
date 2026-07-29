<#
    Install.ps1 - pasang add-in Cable Tray Coloring ke Revit 2025.

    Jalankan dari folder hasil ekstrak (folder yang berisi CableTrayColoring.addin
    dan folder CableTrayColoring):

        powershell -ExecutionPolicy Bypass -File .\Install.ps1

    Default: install per-user (tidak perlu admin) ke
        %APPDATA%\Autodesk\Revit\Addins\2025

    Pakai -AllUsers untuk install ke ProgramData (butuh admin).
#>
[CmdletBinding()]
param(
    [string] $RevitVersion = '2025',
    [switch] $AllUsers,
    [switch] $Uninstall
)

$ErrorActionPreference = 'Stop'

$source      = $PSScriptRoot
$manifest    = Join-Path $source 'CableTrayColoring.addin'
$payloadDir  = Join-Path $source 'CableTrayColoring'

if ($AllUsers) {
    $target = Join-Path $env:ProgramData "Autodesk\Revit\Addins\$RevitVersion"
} else {
    $target = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
}

if ($Uninstall) {
    $m = Join-Path $target 'CableTrayColoring.addin'
    $p = Join-Path $target 'CableTrayColoring'
    if (Test-Path $m) { Remove-Item $m -Force;            Write-Host "Removed $m" }
    if (Test-Path $p) { Remove-Item $p -Recurse -Force;   Write-Host "Removed $p" }
    Write-Host 'Uninstall selesai. Restart Revit.' -ForegroundColor Green
    return
}

if (-not (Test-Path $manifest))   { throw "CableTrayColoring.addin tidak ditemukan di $source" }
if (-not (Test-Path $payloadDir)) { throw "Folder CableTrayColoring tidak ditemukan di $source" }

New-Item -ItemType Directory -Force -Path $target | Out-Null

# Revit memegang DLL selama aplikasi terbuka - deteksi lebih awal supaya errornya jelas.
if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    throw 'Revit sedang berjalan. Tutup Revit dulu, lalu jalankan ulang script ini.'
}

Copy-Item $manifest $target -Force
Copy-Item $payloadDir $target -Recurse -Force

Write-Host ''
Write-Host "Terpasang ke: $target" -ForegroundColor Green
Write-Host 'Buka Revit 2025 -> tab "CT TOOLS".'
Write-Host ''
Write-Host 'Config user disimpan di:'
Write-Host "  $env:APPDATA\CableTrayColoring\config.json"
Write-Host 'Untuk config bersama satu tim, set environment variable:'
Write-Host '  CT_COLORING_CONFIG = \\server\share\ct-coloring\config.json'
