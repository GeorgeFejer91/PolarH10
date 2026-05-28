<#
.SYNOPSIS
    Creates an offline/manual PolarH10 installer bundle from release artifacts.
#>
[CmdletBinding()]
param(
    [string]$OutputRelativePath = 'artifacts\windows-installer',
    [string]$BundleFileName = 'PolarH10-offline-installer.zip'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$outputPath = [System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutputRelativePath))
$bundleRoot = Join-Path $outputPath 'offline-installer'
$bundlePath = Join-Path $outputPath $BundleFileName

$requiredFiles = @(
    'PolarH10.msix',
    'PolarH10.cer'
)

foreach ($fileName in $requiredFiles) {
    $sourcePath = Join-Path $outputPath $fileName
    if (-not (Test-Path $sourcePath)) {
        throw "Required installer artifact not found: $sourcePath"
    }
}

if (Test-Path $bundleRoot) {
    Remove-Item -Recurse -Force $bundleRoot
}

New-Item -ItemType Directory -Force -Path $bundleRoot | Out-Null

foreach ($fileName in $requiredFiles) {
    Copy-Item -Path (Join-Path $outputPath $fileName) -Destination (Join-Path $bundleRoot $fileName) -Force
}

$appInstallerPath = Join-Path $outputPath 'PolarH10.appinstaller'
if (Test-Path $appInstallerPath) {
    Copy-Item -Path $appInstallerPath -Destination (Join-Path $bundleRoot 'PolarH10.appinstaller') -Force
}

$installScript = @'
[CmdletBinding()]
param(
    [switch]$Launch,
    [switch]$TrustOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$packageName = 'MesmerPrism.PolarH10'
$expectedSubject = 'CN=MesmerPrism'
$root = Split-Path -Parent $PSCommandPath
$certificatePath = Join-Path $root 'PolarH10.cer'
$packagePath = Join-Path $root 'PolarH10.msix'

function Test-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-CertificateTrusted {
    param([Security.Cryptography.X509Certificates.X509Certificate2]$Certificate)

    $store = [Security.Cryptography.X509Certificates.X509Store]::new(
        [Security.Cryptography.X509Certificates.StoreName]::TrustedPeople,
        [Security.Cryptography.X509Certificates.StoreLocation]::LocalMachine)
    try {
        $store.Open([Security.Cryptography.X509Certificates.OpenFlags]::ReadOnly)
        return $store.Certificates.Find(
            [Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint,
            $Certificate.Thumbprint,
            $false).Count -gt 0
    }
    finally {
        $store.Dispose()
    }
}

function Add-TrustedCertificate {
    param([Security.Cryptography.X509Certificates.X509Certificate2]$Certificate)

    if (-not (Test-Administrator)) {
        throw 'Administrator permission is required to trust the preview signing certificate.'
    }

    $store = [Security.Cryptography.X509Certificates.X509Store]::new(
        [Security.Cryptography.X509Certificates.StoreName]::TrustedPeople,
        [Security.Cryptography.X509Certificates.StoreLocation]::LocalMachine)
    try {
        $store.Open([Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        if (-not (Test-CertificateTrusted -Certificate $Certificate)) {
            $store.Add($Certificate)
        }
    }
    finally {
        $store.Dispose()
    }
}

if (-not (Test-Path $certificatePath)) {
    throw "Certificate not found: $certificatePath"
}

if (-not (Test-Path $packagePath)) {
    throw "MSIX package not found: $packagePath"
}

$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($certificatePath)
try {
    if ($certificate.Subject -ne $expectedSubject) {
        throw "Unexpected certificate subject '$($certificate.Subject)'. Expected '$expectedSubject'."
    }

    $now = [DateTime]::UtcNow
    if ($now -lt $certificate.NotBefore.ToUniversalTime() -or $now -gt $certificate.NotAfter.ToUniversalTime()) {
        throw "The preview signing certificate is not valid at the current time. Validity: $($certificate.NotBefore) to $($certificate.NotAfter)."
    }

    if ($TrustOnly) {
        Add-TrustedCertificate -Certificate $certificate
        exit 0
    }

    if (-not (Test-CertificateTrusted -Certificate $certificate)) {
        $scriptPathArgument = '"' + $PSCommandPath.Replace('"', '\"') + '"'
        $argumentList = "-NoProfile -ExecutionPolicy Bypass -File $scriptPathArgument -TrustOnly"
        $process = Start-Process -FilePath powershell.exe -Verb RunAs -ArgumentList $argumentList -Wait -PassThru
        if ($process.ExitCode -ne 0) {
            throw "The elevated certificate trust step failed with exit code $($process.ExitCode)."
        }
    }

    if (-not (Test-CertificateTrusted -Certificate $certificate)) {
        throw 'The preview signing certificate is still not trusted after the trust step.'
    }

    try {
        Add-AppxPackage -Path $packagePath -ForceApplicationShutdown -ErrorAction Stop
    }
    catch {
        $message = $_.Exception.Message
        if ($message -notmatch 'already installed' -and $message -notmatch '0x80073CFB') {
            throw
        }

        Write-Host 'PolarH10 is already installed. Treating this as success.' -ForegroundColor Green
    }

    Write-Host 'PolarH10 installed successfully.' -ForegroundColor Green

    if ($Launch) {
        $package = Get-AppxPackage -Name $packageName | Sort-Object Version -Descending | Select-Object -First 1
        if ($null -eq $package) {
            throw 'PolarH10 is not installed for the current user.'
        }

        Start-Process "shell:AppsFolder\$($package.PackageFamilyName)!App"
    }
}
finally {
    $certificate.Dispose()
}
'@

Set-Content -Path (Join-Path $bundleRoot 'Install-PolarH10.ps1') -Value $installScript -Encoding utf8

if (Test-Path $bundlePath) {
    Remove-Item -Force $bundlePath
}

Compress-Archive -Path (Join-Path $bundleRoot '*') -DestinationPath $bundlePath -Force
Remove-Item -Recurse -Force $bundleRoot

Write-Host "Wrote offline installer bundle to $bundlePath" -ForegroundColor Green
