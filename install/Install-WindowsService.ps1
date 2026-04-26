#Requires -RunAsAdministrator
param(
    [string]$InstallDir = "C:\Program Files\ToJpgService"
)

$ServiceName = "ToJpg"
$ProjectDir  = Join-Path $PSScriptRoot "..\Roimarmier.ToJpg.Service"

Write-Host "Building..."
dotnet publish "$ProjectDir\Roimarmier.ToJpg.Service.csproj" `
    -c Release -r win-x64 --self-contained true -o $InstallDir

$ExePath = Join-Path $InstallDir "Roimarmier.ToJpg.Service.exe"

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    Write-Host "Stopping existing service..."
    Stop-Service -Name $ServiceName -Force
    sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

Write-Host "Registering Windows service..."
New-Service -Name $ServiceName `
            -DisplayName "ToJpg — HEIC to JPG" `
            -Description "Scans configured directories and converts HEIC files to JPG." `
            -BinaryPathName $ExePath `
            -StartupType Automatic

# Lower priority — non-intrusive
sc.exe config $ServiceName start= delayed-auto | Out-Null

Start-Service -Name $ServiceName

Write-Host ""
Write-Host "Service installed and started."
Write-Host "  Status : Get-Service $ServiceName"
Write-Host "  Logs   : eventvwr (Application log, source ToJpg)"
Write-Host "  Config : $InstallDir\appsettings.json  (edit WatchPaths, then restart)"
