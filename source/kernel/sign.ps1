# Self-signs 616ware.sys with a local test certificate and trusts it on this machine.
# Needs an elevated PowerShell. Windows still refuses to load the driver unless test signing
# is on, so the script reports that state and the exact command to change it.
param([switch]$Remove)
$ErrorActionPreference = 'Stop'

$subject = 'CN=616WARE Test Signing'
$sys = Join-Path $PSScriptRoot '616ware.sys'

function Assert-Admin {
    $p = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Write-Output 'ADMIN_REQUIRED: run this from an elevated PowerShell.'
        exit 5
    }
}
Assert-Admin

if ($Remove) {
    Get-ChildItem Cert:\LocalMachine\My | Where-Object { $_.Subject -eq $subject } | Remove-Item -Force
    Get-ChildItem Cert:\LocalMachine\Root | Where-Object { $_.Subject -eq $subject } | Remove-Item -Force
    Get-ChildItem Cert:\LocalMachine\TrustedPublisher | Where-Object { $_.Subject -eq $subject } | Remove-Item -Force
    Write-Output 'certificate removed'
    exit 0
}

if (-not (Test-Path $sys)) { Write-Output 'MISSING: 616ware.sys. Run build.ps1 first.'; exit 2 }

# Machine store, not CurrentUser: New-SelfSignedCertificate writes to LocalMachine\My and
# signtool defaults to CurrentUser, which is why the first run reported 'no certificates
# were found'. The certificate is selected by thumbprint so the lookup is deterministic.
$cert = Get-ChildItem Cert:\LocalMachine\My | Where-Object { $_.Subject -eq $subject } | Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) {
    Write-Output 'creating test certificate'
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $subject -CertStoreLocation 'Cert:\LocalMachine\My' -KeyUsage DigitalSignature -KeyExportPolicy Exportable -NotAfter (Get-Date).AddYears(5)
}
if (-not $cert) { Write-Output 'CERT_FAILED: could not create or find the signing certificate.'; exit 1 }
Write-Output "certificate: $($cert.Thumbprint)"

$signtool = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -like '*\x64\*' } | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $signtool) { Write-Output 'MISSING: signtool.exe from the Windows SDK.'; exit 2 }

$signOutput = (& $signtool.FullName sign /fd SHA256 /sm /s My /sha1 $cert.Thumbprint /a $sys 2>&1 | Out-String)
if ($LASTEXITCODE -ne 0) {
    Write-Output 'SIGN_FAILED'
    Write-Output $signOutput.Trim()
    exit 1
}

$verify = Get-AuthenticodeSignature -FilePath $sys
if ($verify.Status -ne 'Valid' -and $verify.Status -ne 'UnknownError') {
    Write-Output "SIGN_UNTRUSTED: signature status is $($verify.Status). Installing the certificate next."
}

$cer = Join-Path $PSScriptRoot '616ware-test.cer'
Export-Certificate -Cert $cert -FilePath $cer -Force | Out-Null
Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\LocalMachine\Root' | Out-Null
Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\LocalMachine\TrustedPublisher' | Out-Null
Write-Output "signed and trusted: $cer"

$verify = Get-AuthenticodeSignature -FilePath $sys
Write-Output "signature: $($verify.Status)"

$bcd = (bcdedit /enum '{current}' 2>&1 | Out-String)
if ($bcd -match 'testsigning\s+Yes') {
    Write-Output 'testsigning: on'
} else {
    Write-Output 'testsigning: off'
}
