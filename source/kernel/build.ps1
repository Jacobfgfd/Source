# Builds 616ware.sys with whatever WDK + MSVC are installed.
# Picks the newest SDK version that actually ships kernel headers - the newest installed
# version is often the user-mode SDK only, which is what made this report WDK_NOT_FOUND.
param([string]$Config = 'Release')
$ErrorActionPreference = 'Stop'

function NewestDir($root) {
    if (-not (Test-Path $root)) { return $null }
    $d = Get-ChildItem $root -Directory | Sort-Object Name -Descending | Select-Object -First 1
    if ($d) { return $d.FullName }
    return $null
}

$kit = $null
foreach ($r in @('C:\Program Files (x86)\Windows Kits\10','C:\Program Files\Windows Kits\10')) {
    if (Test-Path (Join-Path $r 'Include')) { $kit = $r; break }
}
if (-not $kit) { Write-Output 'WDK_NOT_FOUND: no Windows Kits 10 directory.'; exit 2 }

# Newest include version that has a km subtree.
$incRoot = Join-Path $kit 'Include'
$incVer = $null
foreach ($v in (Get-ChildItem $incRoot -Directory | Sort-Object Name -Descending)) {
    if (Test-Path (Join-Path $v.FullName 'km\ntddk.h')) { $incVer = $v.FullName; break }
}
if (-not $incVer) { Write-Output 'WDK_NOT_FOUND: no include version ships km\ntddk.h. Install the WDK.'; exit 2 }
$incName = Split-Path $incVer -Leaf

$kmLib = Join-Path (Join-Path $kit 'Lib') $incName
$kmLib = Join-Path $kmLib 'km\x64'
if (-not (Test-Path (Join-Path $kmLib 'ntoskrnl.lib'))) { Write-Output "WDK_NOT_FOUND: $kmLib has no ntoskrnl.lib."; exit 2 }

$vsRoots = @(
    'C:\Program Files\Microsoft Visual Studio\2022\Community',
    'C:\Program Files\Microsoft Visual Studio\2022\Professional',
    'C:\Program Files\Microsoft Visual Studio\2022\Enterprise',
    'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools',
    'C:\Program Files\Microsoft Visual Studio\2022\BuildTools'
)
$cl = $null
foreach ($v in $vsRoots) {
    $d = NewestDir (Join-Path $v 'VC\Tools\MSVC')
    if ($d) { $c = Join-Path $d 'bin\Hostx64\x64\cl.exe'; if (Test-Path $c) { $cl = $c; break } }
}
if (-not $cl) { Write-Output 'MSVC_NOT_FOUND: cl.exe not found. Install VS Build Tools with C++.'; exit 2 }
$link = Join-Path (Split-Path $cl) 'link.exe'

# ...\VC\Tools\MSVC\<ver>\bin\Hostx64\x64\cl.exe, so four splits up is the version root.
$msvcVer = Split-Path (Split-Path (Split-Path (Split-Path $cl)))
$crtInc = Join-Path $msvcVer 'include'
$crtLib = Join-Path $msvcVer 'lib\x64'

$sharedInc = Join-Path $incRoot (Join-Path $incName 'shared')
$ucrtInc   = Join-Path $incRoot (Join-Path $incName 'ucrt')
$kmDir     = Join-Path $incVer 'km'
$kmCrtInc  = Join-Path $kmDir 'crt'

Write-Output "kit=$incName msvc=$(Split-Path $msvcVer -Leaf)"

Push-Location $PSScriptRoot
try {
    $clArgs = @('/nologo','/c','/kernel','/GS-','/O2','/W4','/D_AMD64_','/DAMD64','/D_WIN64','/DNTDDI_VERSION=0x0A00000C',
                "/I$kmDir", "/I$kmCrtInc", "/I$sharedInc", "/I$ucrtInc", "/I$crtInc",
                '616ware.c', '/Fo616ware.obj')
    & $cl @clArgs
    if ($LASTEXITCODE -ne 0) { throw 'compile failed' }

    $linkArgs = @('/nologo','/DRIVER','/SUBSYSTEM:NATIVE','/MACHINE:X64','/OUT:616ware.sys','/DEBUG:NONE','/ENTRY:DriverEntry','/RELEASE',
                  '616ware.obj', "/LIBPATH:$kmLib", "/LIBPATH:$crtLib", 'ntoskrnl.lib','hal.lib','BufferOverflowFastFailK.lib')
    & $link @linkArgs
    if ($LASTEXITCODE -ne 0) { throw 'link failed' }
    Write-Output "Built $PSScriptRoot\616ware.sys"
} finally { Pop-Location }
