<#
.SYNOPSIS
    Pre-publish verification gate for BreadJ Wallpaper x64 Release artifacts.
.DESCRIPTION
    Verifies Release staging artifacts and/or the compiled Inno Setup installer against
    GithubUpdaterService contracts (4-part version, exact filename, SHA256SUMS, FileVersion,
    managed AssemblyVersion, and Authenticode signature health).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,
    [string]$ReleaseRoot,
    [switch]$StageOnly,
    [switch]$RequireSigned,
    [string]$ExpectedPublisher
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Write-Pass([string]$Message) {
    Write-Host "  [PASS] $Message" -ForegroundColor Green
}

function Write-Warn([string]$Message) {
    Write-Host "  [WARN] $Message" -ForegroundColor Yellow
}

if ($Version -notmatch "^\d+\.\d+\.\d+\.\d+$") {
    throw "Version '$Version' must be a 4-part version (X.Y.Z.W) to satisfy GithubUtil.GetVersion."
}

$scriptDir = Split-Path -Parent $PSCommandPath
$repoRoot = (Resolve-Path (Join-Path $scriptDir "..")).Path
if ([string]::IsNullOrWhiteSpace($ReleaseRoot)) {
    $ReleaseRoot = Join-Path $repoRoot "artifacts\release\$Version"
}

$stageDir = Join-Path $ReleaseRoot "stage"
$outDir = Join-Path $ReleaseRoot "output"
$manifestPath = Join-Path $outDir "stage-manifest.json"

Write-Host "`n==> Verifying BreadJ Wallpaper Release Artifacts (v$Version)" -ForegroundColor Cyan

# 1. A downloaded installer can be checked without staging. Stage-only checks require both.
$hasManifest = Test-Path -LiteralPath $manifestPath -PathType Leaf
$hasStage = Test-Path -LiteralPath $stageDir -PathType Container
if (($StageOnly -or $hasStage) -and -not $hasManifest) {
    throw "stage-manifest.json not found at $manifestPath"
}
if ($StageOnly -and -not $hasStage) {
    throw "Staging directory not found at $stageDir"
}

if ($hasManifest) {
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.version -ne $Version) {
        throw "stage-manifest.json version mismatch: expected '$Version', got '$($manifest.version)'."
    }
    Write-Pass "stage-manifest.json version = $Version ($($manifest.fileCount) files)"
}

if ($hasStage) {
    $keyBinaries = @(
        "Lively.exe",
        "Plugins/UI/Lively.UI.WinUI.exe",
        "Plugins/UI/Lively.UI.WinUI.dll",
        "Plugins/Mpv/mpv.exe"
    )
    foreach ($relativePath in $keyBinaries) {
        $hashEntry = $manifest.keyBinaries.PSObject.Properties[$relativePath]
        if ($null -eq $hashEntry -or $hashEntry.Value -notmatch '^[0-9a-fA-F]{64}$') {
            throw "Missing or invalid SHA-256 for $relativePath in stage-manifest.json."
        }
        $binPath = Join-Path $stageDir $relativePath
        if (-not (Test-Path -LiteralPath $binPath -PathType Leaf)) {
            throw "Missing staged key binary: $binPath"
        }
        $actualHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $binPath).Hash
        if ($actualHash -ne $hashEntry.Value) {
            throw "SHA-256 mismatch for staged ${relativePath}: expected $($hashEntry.Value), got $actualHash"
        }
        Write-Pass "staged $relativePath SHA-256 verified"
    }

    foreach ($asmRel in @("Lively.dll", "Plugins\UI\Lively.UI.WinUI.dll")) {
        $asmPath = Join-Path $stageDir $asmRel
        $asmVer = [System.Reflection.AssemblyName]::GetAssemblyName($asmPath).Version.ToString()
        if ($asmVer -ne $Version) {
            throw "Managed AssemblyVersion mismatch for ${asmRel}: expected '$Version', got '$asmVer'."
        }
        Write-Pass "staged $asmRel AssemblyVersion = $asmVer"
    }
}

if ($StageOnly) {
    Write-Host "`n==> Stage-only verification passed." -ForegroundColor Green
    exit 0
}

# 2. Verify Inno Setup installer filename, size, and SHA256SUMS.txt
$expectedName = "BreadJWallpaper_${Version}_x64.exe"
$installerPath = Join-Path $outDir $expectedName
$shaSumsPath = Join-Path $outDir "SHA256SUMS.txt"

if (-not (Test-Path -LiteralPath $installerPath)) {
    throw "Expected installer missing: $installerPath"
}
$installerItem = Get-Item -LiteralPath $installerPath
if ($installerItem.Length -le 0) {
    throw "Installer file is empty: $installerPath"
}
if ($installerItem.Name -notmatch "^BreadJWallpaper_\d+\.\d+\.\d+\.\d+_x64\.exe$") {
    throw "Installer name '$($installerItem.Name)' violates GithubUpdaterService naming contract."
}
Write-Pass "Installer exists and matches contract: $expectedName ($([math]::Round($installerItem.Length / 1MB, 2)) MB)"

if (-not (Test-Path -LiteralPath $shaSumsPath)) {
    throw "SHA256SUMS.txt missing: $shaSumsPath"
}
$actualInstallerHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $installerPath).Hash.ToLowerInvariant()
$sumLines = @(Get-Content -LiteralPath $shaSumsPath -Encoding UTF8 | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
$matchedLine = $sumLines | Where-Object { $_ -match "^([0-9a-fA-F]{64})\s+\*?$([regex]::Escape($expectedName))$" } | Select-Object -First 1
if (-not $matchedLine) {
    throw "SHA256SUMS.txt does not contain an entry for $expectedName."
}
$recordedHash = ([regex]::Match($matchedLine, "^([0-9a-fA-F]{64})").Groups[1].Value).ToLowerInvariant()
if ($recordedHash -ne $actualInstallerHash) {
    throw "SHA256SUMS.txt mismatch: recorded $recordedHash != actual $actualInstallerHash"
}
Write-Pass "SHA256SUMS.txt matches installer ($actualInstallerHash)"

# 3. Verify PE FileVersion of installer
$fileVerInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($installerPath)
$numericVer = "$($fileVerInfo.FileMajorPart).$($fileVerInfo.FileMinorPart).$($fileVerInfo.FileBuildPart).$($fileVerInfo.FilePrivatePart)"
if ($numericVer -ne $Version) {
    throw "Installer PE FileVersion mismatch: expected '$Version', got '$numericVer' (raw: '$($fileVerInfo.FileVersion)')."
}
Write-Pass "Installer PE FileVersion = $numericVer"

# 4. Verify Authenticode signature status
$sig = Get-AuthenticodeSignature -LiteralPath $installerPath
if ($sig.Status -eq "Valid") {
    $subject = if ($sig.SignerCertificate) { $sig.SignerCertificate.Subject } else { "(unknown)" }
    Write-Pass "Authenticode signature is Valid (Signer: $subject)"
    if (-not [string]::IsNullOrWhiteSpace($ExpectedPublisher) -and ($subject -notlike "*$ExpectedPublisher*")) {
        throw "Authenticode signer '$subject' does not match ExpectedPublisher '$ExpectedPublisher'."
    }
} elseif ($sig.Status -eq "NotSigned") {
    if ($RequireSigned) {
        throw "Installer is not signed, but -RequireSigned was specified."
    }
    Write-Warn "Installer is NotSigned (acceptable for internal/draft builds; configure signing before public GA)."
} else {
    throw "Installer has an invalid Authenticode signature status: $($sig.Status) ($($sig.StatusMessage))"
}

Write-Host "`n==> All release verification checks passed." -ForegroundColor Green
