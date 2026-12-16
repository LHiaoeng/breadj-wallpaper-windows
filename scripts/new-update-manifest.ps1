<#
.SYNOPSIS
    Generates a schema-compliant latest.json update manifest from verified BreadJ Wallpaper release outputs.

.DESCRIPTION
    Reads BreadJWallpaper_<Version>_x64.exe and SHA256SUMS.txt from the release output directory,
    recomputes and cross-checks the installer SHA-256, and writes UTF-8 (no BOM) latest.json
    matching docs/release-checklist.md §1.1 and docs/adr/0007-windows-app-update-distribution.md.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [string]$OutputDir,

    [string]$OutFile,

    [string]$BaiduUrl = '',
    [string]$BaiduCode = '',
    [ValidateSet('exe', 'zip')]
    [string]$BaiduFormat = 'exe',
    [string]$BaiduNote = '',

    [string]$AlipanUrl = '',
    [string]$AlipanCode = '',
    [ValidateSet('exe', 'zip')]
    [string]$AlipanFormat = 'exe',
    [string]$AlipanNote = '',

    [string]$PrimaryDownloadUrl = '',
    [string]$FallbackDownloadUrl = '',

    [string]$Changelog = '',
    [string]$PublishedAt = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:AllowedDownloadHosts = @(
    'oss.breadj.com',
    'img.chromaart.lol',
    'github.com',
    'objects.githubusercontent.com',
    'release-assets.githubusercontent.com'
)

function Resolve-NormalizedPath {
    param([Parameter(Mandatory = $true)][string]$Path)
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

function Assert-HttpsUrl {
    param(
        [string]$Value,
        [string]$ParamName
    )

    if ([string]::IsNullOrWhiteSpace($Value)) {
        return $null
    }

    $trimmed = $Value.Trim()
    $uri = $null
    if (-not [System.Uri]::TryCreate($trimmed, [System.UriKind]::Absolute, [ref]$uri) -or
        -not [string]::Equals($uri.Scheme, 'https', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Parameter -$ParamName must be an absolute HTTPS URL. Got: '$Value'"
    }

    return $uri.AbsoluteUri
}

function Assert-AllowedDownloadUrl {
    param(
        [string]$Value,
        [string]$ParamName
    )

    $validated = Assert-HttpsUrl -Value $Value -ParamName $ParamName
    if ($null -eq $validated) {
        return $null
    }

    $uri = [System.Uri]$validated
    $hostName = $uri.Host
    if ([string]::IsNullOrEmpty($hostName)) {
        throw "Parameter -$ParamName has an empty host: '$Value'"
    }

    $allowed = $false
    foreach ($candidate in $script:AllowedDownloadHosts) {
        if ([string]::Equals($hostName, $candidate, [System.StringComparison]::OrdinalIgnoreCase)) {
            $allowed = $true
            break
        }
    }

    if (-not $allowed -and -not $hostName.StartsWith('.') -and -not $hostName.Contains('..')) {
        if (($hostName.EndsWith('.breadj.com', [System.StringComparison]::OrdinalIgnoreCase) -and $hostName.Length -gt '.breadj.com'.Length) -or
            ($hostName.EndsWith('.chromaart.lol', [System.StringComparison]::OrdinalIgnoreCase) -and $hostName.Length -gt '.chromaart.lol'.Length)) {
            $allowed = $true
        }
    }

    if (-not $allowed) {
        throw "Parameter -$ParamName host '$hostName' is not in the client allowed download host list."
    }

    return $validated
}

function New-MirrorEntry {
    param(
        [Parameter(Mandatory = $true)][string]$Provider,
        [Parameter(Mandatory = $true)][string]$Label,
        [Parameter(Mandatory = $true)][string]$Url,
        [string]$Code = '',
        [string]$Format = 'exe',
        [string]$Note = ''
    )

    return [ordered]@{
        provider = $Provider
        label    = $Label
        url      = $Url
        code     = $Code.Trim()
        format   = $Format
        note     = $Note.Trim()
    }
}

$normalizedVersion = $Version.Trim().TrimStart('v', 'V')
if ($normalizedVersion -notmatch '^\d+\.\d+\.\d+\.\d+$') {
    throw "Version '$Version' must be a 4-part version (X.Y.Z.W)."
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "artifacts\release\$normalizedVersion\output"
}
$OutputDir = Resolve-NormalizedPath -Path $OutputDir

if ([string]::IsNullOrWhiteSpace($OutFile)) {
    $OutFile = Join-Path $OutputDir 'latest.json'
}
$OutFile = Resolve-NormalizedPath -Path $OutFile

$expectedFileName = "BreadJWallpaper_${normalizedVersion}_x64.exe"
$installerPath = Join-Path $OutputDir $expectedFileName
$shaSumsPath = Join-Path $OutputDir 'SHA256SUMS.txt'

if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) {
    throw "Installer not found: $installerPath"
}
if (-not (Test-Path -LiteralPath $shaSumsPath -PathType Leaf)) {
    throw "SHA256SUMS.txt not found: $shaSumsPath"
}

$installerInfo = Get-Item -LiteralPath $installerPath
$actualSha256 = (Get-FileHash -LiteralPath $installerPath -Algorithm SHA256).Hash.ToLowerInvariant()

$expectedSha256 = $null
foreach ($line in @(Get-Content -LiteralPath $shaSumsPath -Encoding UTF8)) {
    if ($null -eq $line) {
        continue
    }

    $trimmed = $line.Trim()
    if ([string]::IsNullOrEmpty($trimmed) -or $trimmed.StartsWith('#')) {
        continue
    }

    if ($trimmed -match '^([0-9a-fA-F]{64})\s+\*?(.+)$') {
        $entryHash = $Matches[1].ToLowerInvariant()
        $entryFile = [System.IO.Path]::GetFileName($Matches[2].Trim())
        if ([string]::Equals($entryFile, $expectedFileName, [System.StringComparison]::OrdinalIgnoreCase)) {
            $expectedSha256 = $entryHash
            break
        }
    }
}

if ([string]::IsNullOrEmpty($expectedSha256)) {
    throw "SHA256SUMS.txt does not contain an entry for '$expectedFileName'."
}
if (-not [string]::Equals($actualSha256, $expectedSha256, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "SHA-256 mismatch for '$expectedFileName'. Actual=$actualSha256, SHA256SUMS.txt=$expectedSha256"
}

$validatedPrimary = Assert-AllowedDownloadUrl -Value $PrimaryDownloadUrl -ParamName 'PrimaryDownloadUrl'
$validatedFallback = Assert-AllowedDownloadUrl -Value $FallbackDownloadUrl -ParamName 'FallbackDownloadUrl'
$validatedBaidu = Assert-HttpsUrl -Value $BaiduUrl -ParamName 'BaiduUrl'
$validatedAlipan = Assert-HttpsUrl -Value $AlipanUrl -ParamName 'AlipanUrl'

if ($null -eq $validatedPrimary -and $null -ne $validatedFallback) {
    throw 'FallbackDownloadUrl cannot be set when PrimaryDownloadUrl is omitted.'
}

$mirrors = New-Object System.Collections.ArrayList
if ($null -ne $validatedBaidu) {
    [void]$mirrors.Add((New-MirrorEntry -Provider 'baidu' -Label '百度网盘' -Url $validatedBaidu -Code $BaiduCode -Format $BaiduFormat -Note $BaiduNote))
}
if ($null -ne $validatedAlipan) {
    [void]$mirrors.Add((New-MirrorEntry -Provider 'alipan' -Label '阿里云盘' -Url $validatedAlipan -Code $AlipanCode -Format $AlipanFormat -Note $AlipanNote))
}

if ([string]::IsNullOrWhiteSpace($Changelog)) {
    $notesPath = Join-Path $OutputDir "release-notes-${normalizedVersion}.md"
    if (Test-Path -LiteralPath $notesPath -PathType Leaf) {
        $Changelog = ([System.IO.File]::ReadAllText($notesPath, [System.Text.Encoding]::UTF8)).Trim()
    } else {
        $Changelog = ''
    }
}

if ([string]::IsNullOrWhiteSpace($PublishedAt)) {
    $PublishedAt = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ssK')
}

$manifest = [ordered]@{
    version             = $normalizedVersion
    architecture        = 'x64'
    fileName            = $expectedFileName
    fileSizeBytes       = [int64]$installerInfo.Length
    sha256              = $actualSha256
    publishedAt         = $PublishedAt
    primaryDownloadUrl  = $validatedPrimary
    fallbackDownloadUrl = $validatedFallback
    githubReleaseUrl    = "https://github.com/LHiaoeng/breadj-wallpaper-windows/releases/tag/v$normalizedVersion"
    mirrors             = @($mirrors.ToArray())
    changelog           = $Changelog
}

$outParent = Split-Path -Path $OutFile -Parent
if (-not [string]::IsNullOrWhiteSpace($outParent) -and -not (Test-Path -LiteralPath $outParent)) {
    New-Item -ItemType Directory -Path $outParent -Force | Out-Null
}

$json = $manifest | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText($OutFile, $json + "`n", (New-Object System.Text.UTF8Encoding($false)))

Write-Host "Generated update manifest: $OutFile"
Write-Host "  version:       $normalizedVersion"
Write-Host "  fileName:      $expectedFileName ($($installerInfo.Length) bytes)"
Write-Host "  sha256:        $actualSha256"
Write-Host "  mirrors:       $($mirrors.Count)"
Write-Host "  directUrlMode: $(if ($null -ne $validatedPrimary) { 'enabled' } else { 'website-download-page' })"
