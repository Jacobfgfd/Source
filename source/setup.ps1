# One command: build, sign, enable test signing, install and start 616ware.sys.
# Re-launches itself elevated. Works from any working directory.
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

function Test-Admin {
    $p = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Admin)) {
    Write-Host 'elevating...'
    $argList = @('-NoProfile','-ExecutionPolicy','Bypass','-File', $MyInvocation.MyCommand.Path)
    if ($Uninstall) { $argList += '-Uninstall' }
    Start-Process powershell -Verb RunAs -ArgumentList $argList
    exit
}

function SecureBootState {
    try {
        $v = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State' -ErrorAction Stop).UEFISecureBootEnabled
        if ($v -eq 1) { return 'on' }
        return 'off'
    } catch { return 'unknown' }
}
function TestSigningState {
    $b = (bcdedit /enum '{current}' 2>&1 | Out-String)
    if ($b -match 'testsigning\s+Yes') { return 'on' }
    return 'off'
}

Write-Host ''
Write-Host '616WARE kernel setup' -ForegroundColor Cyan
Write-Host "  root       : $root"
Write-Host "  secureboot : $(SecureBootState)"
Write-Host "  testsigning: $(TestSigningState)"
Write-Host ''

$sys = Join-Path $root 'kernel\616ware.sys'
$bin = Join-Path $root 'kernel\616ware.sys'

if ($Uninstall) {
    & sc.exe stop 616ware | Out-Null
    & sc.exe delete 616ware | Out-Null
    Write-Host 'service removed' -ForegroundColor Green
    exit
}

if (-not (Test-Path $sys)) {
    Write-Host 'building the driver...'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'kernel\build.ps1')
    if (-not (Test-Path $sys)) { Write-Host 'BUILD FAILED' -ForegroundColor Red; exit 1 }
}
Write-Host "image: $sys ($((Get-Item $sys).Length) bytes)"

Write-Host 'signing...'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'kernel\sign.ps1')
if ($LASTEXITCODE -ne 0) {
    Write-Host ''
    Write-Host 'SIGNING FAILED. An unsigned driver is rejected with error 577, so there is no point' -ForegroundColor Red
    Write-Host 'installing it. Read the SIGN_ message above, fix it, then run this script again.' -ForegroundColor Red
    exit 1
}

if ((SecureBootState) -eq 'on') {
    Write-Host ''
    Write-Host 'Secure Boot is ON. Windows will not let testsigning be enabled while it is on,' -ForegroundColor Yellow
    Write-Host 'so the driver cannot load yet. Two ways forward:' -ForegroundColor Yellow
    Write-Host '  1. Enter the BIOS/UEFI and disable Secure Boot, then run this script again.'
    Write-Host '  2. Keep Secure Boot and skip the kernel path; the panel runs on user-mode reads.'
    Write-Host ''
    Write-Host 'Nothing was installed. The signed driver is ready and waiting.' -ForegroundColor Yellow
    exit 0
} else {
    if ((TestSigningState) -eq 'off') {
        Write-Host 'enabling testsigning...'
        & bcdedit /set testsigning on | Out-Null
        if ((TestSigningState) -eq 'on') {
            Write-Host 'testsigning enabled - REBOOT before installing the driver.' -ForegroundColor Yellow
            Write-Host 'then run this script again.'
            exit 0
        }
        Write-Host 'could not enable testsigning; not installing an image Windows will reject.' -ForegroundColor Red
        exit 1
    }
}

$binPath = (Get-Item $sys).FullName
& sc.exe stop 616ware | Out-Null
& sc.exe delete 616ware | Out-Null
$create = (& sc.exe create 616ware type= kernel start= demand binPath= "$binPath" 2>&1 | Out-String)
if ($create -match 'FAILED') { Write-Host $create.Trim() -ForegroundColor Red; exit 1 }
$start = (& sc.exe start 616ware 2>&1 | Out-String)
if ($start -match 'FAILED') {
    Write-Host $start.Trim() -ForegroundColor Red
    Write-Host ''
    Write-Host 'error 577 means the image is not trusted yet: sign it, enable testsigning, reboot.' -ForegroundColor Yellow
    exit 1
}
Write-Host 'service started' -ForegroundColor Green
Write-Host 'now run 616WARE.exe as administrator and press Attach to game in the Kernel tab.'
