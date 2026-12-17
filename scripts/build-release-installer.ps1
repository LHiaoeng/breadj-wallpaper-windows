<#
.SYNOPSIS
    Build BreadJ Wallpaper (x64) Release payload and Inno Setup installer.
.DESCRIPTION
    1. Validates 4-part version (X.Y.Z.W) required by GithubUtil.GetVersion / GithubUpdaterService.
    2. Builds Lively.UI.WinUI (Release|x64) and Lively (Release|x64) with unified AssemblyVersion/FileVersion.
    3. Stages a clean Release payload with fresh Plugins\UI (SHA-256 verified) and Plugins\Mpv.
    4. Downloads/reuses Inno Setup prerequisites (VC++ Redist, .NET 9 Desktop Runtime, netcorecheck).
    5. Compiles src/installer/Script_x64.iss -> BreadJWallpaper_{Version}_x64.exe + SHA256SUMS.txt + release-notes.
#>
[CmdletBinding()]
param(
    [string]$Version,
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [ValidateSet("x64")]
    [string]$Platform = "x64",
    [string]$OutputRoot,
    [string]$MpvDir,
    [switch]$DownloadMpv,
    [switch]$SkipInstaller,
    [switch]$SkipDepsDownload,
    [switch]$IncludeSymbols,
    [string]$IsccPath,
    [string]$SignPfxPath,
    [string]$SignPfxPassword,
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [switch]$RequireChangelog
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Write-Step([string]$Message) {
    Write-Host "`n==> $Message" -ForegroundColor Cyan
}

function Assert-ExitCode([string]$StepName) {
    if ($LASTEXITCODE -ne 0) {
        throw "$StepName failed with exit code $LASTEXITCODE."
    }
}

function Resolve-RepoRoot {
    $scriptDir = Split-Path -Parent $PSCommandPath
    return (Resolve-Path (Join-Path $scriptDir "..")).Path
}

function Get-ReleaseChangelogText([string]$RepoRoot, [string]$Version, [switch]$RequireChangelog) {
    $changelogPath = Join-Path $RepoRoot "CHANGELOG.md"
    if (Test-Path -LiteralPath $changelogPath -PathType Leaf) {
        $versionPrefix = if ($RequireChangelog) { 'v' } else { 'v?' }
        $versionHeading = "(?i)^##\s+${versionPrefix}$([regex]::Escape($Version))(?:\s|$|\()"
        $found = $false
        $lines = [System.Collections.Generic.List[string]]::new()
        foreach ($line in (Get-Content -LiteralPath $changelogPath -Encoding UTF8)) {
            if (-not $found) {
                $found = $line -match $versionHeading
                continue
            }
            if ($line -match '^##\s+') { break }
            if ($lines.Count -gt 0 -or -not [string]::IsNullOrWhiteSpace($line)) {
                $lines.Add($line)
            }
        }
        while ($lines.Count -gt 0 -and [string]::IsNullOrWhiteSpace($lines[$lines.Count - 1])) {
            $lines.RemoveAt($lines.Count - 1)
        }
        if ($lines.Count -gt 0) { return ($lines -join "`n") }
    }

    if ($RequireChangelog) {
        throw "CHANGELOG.md 缺少版本 v$Version 的非空更新日志章节，请先补充后再触发正式 CI 发版。"
    }

    if (Get-Command git -CommandType Application -ErrorAction SilentlyContinue) {
        $ErrorActionPreference = "SilentlyContinue"
        $exitCodeVariable = Get-Variable LASTEXITCODE -Scope Global -ErrorAction SilentlyContinue
        $savedExitCode = if ($null -ne $exitCodeVariable) { $exitCodeVariable.Value }
        $savedOutputEncoding = [Console]::OutputEncoding
        try {
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
            $previousTag = git -C $RepoRoot describe --tags --abbrev=0 --match "v*.*.*.*" 'HEAD^' 2>$null
            $range = if ($LASTEXITCODE -eq 0 -and $previousTag) { "$previousTag..HEAD" } else { "HEAD" }
            $subjects = git -C $RepoRoot -c i18n.logOutputEncoding=utf-8 log --no-merges '--pretty=format:- %s' -n 20 $range -- 2>$null
            if ($LASTEXITCODE -eq 0 -and $subjects) { return ($subjects -join "`n") }
        } finally {
            # Keep optional Git failures from becoming the caller's process exit code.
            if ($null -ne $exitCodeVariable) {
                $global:LASTEXITCODE = $savedExitCode
            } else {
                Remove-Variable LASTEXITCODE -Scope Global -ErrorAction SilentlyContinue
            }
            [Console]::OutputEncoding = $savedOutputEncoding
        }
    }

    return "- 常规体验优化与问题修复。"
}

function Get-DefaultVersion([string]$LivelyCsprojPath) {
    [xml]$xml = Get-Content -LiteralPath $LivelyCsprojPath -Raw -Encoding UTF8
    $node = $xml.SelectSingleNode("//PropertyGroup/AssemblyVersion")
    $ver = if ($node) { $node.InnerText } else { $null }
    if ([string]::IsNullOrWhiteSpace($ver)) {
        throw "Failed to read <AssemblyVersion> from $LivelyCsprojPath."
    }
    return $ver.Trim()
}

function Resolve-BuildOutputDir([string]$BaseTfmDir, [string]$Platform, [string]$ExeName) {
    $candidates = @(
        (Join-Path $BaseTfmDir "win-$Platform"),
        $BaseTfmDir
    ) | Where-Object { Test-Path -LiteralPath (Join-Path $_ $ExeName) }

    $best = $candidates |
        Sort-Object { (Get-Item -LiteralPath (Join-Path $_ $ExeName)).LastWriteTimeUtc } -Descending |
        Select-Object -First 1

    if (-not $best) {
        throw "Expected $ExeName build output missing under $BaseTfmDir"
    }
    return $best
}

function Resolve-Iscc([string]$ExplicitPath) {
    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        if (Test-Path -LiteralPath $ExplicitPath) { return (Resolve-Path $ExplicitPath).Path }
        throw "Specified ISCC.exe not found: $ExplicitPath"
    }

    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $candidates = @(
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe",
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    return $null
}

function Resolve-SignTool {
    $cmd = Get-Command signtool -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $kitsRoot = "C:\Program Files (x86)\Windows Kits\10\bin"
    if (Test-Path -LiteralPath $kitsRoot) {
        $found = Get-ChildItem -Path $kitsRoot -Filter "signtool.exe" -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match "\\x64\\signtool\.exe$" } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    return $null
}

function Invoke-FileDownload([string]$Url, [string]$DestPath, [string]$Label) {
    $destDir = Split-Path -Parent $DestPath
    if (-not (Test-Path -LiteralPath $destDir)) {
        New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    }
    if ((Test-Path -LiteralPath $DestPath) -and ((Get-Item -LiteralPath $DestPath).Length -gt 0)) {
        Write-Host "  [cached] $Label -> $DestPath"
        return
    }
    Write-Host "  [download] $Label <- $Url"
    $tmpPath = "$DestPath.tmp"
    if (Test-Path -LiteralPath $tmpPath) { Remove-Item -LiteralPath $tmpPath -Force }
    Invoke-WebRequest -Uri $Url -OutFile $tmpPath -UseBasicParsing
    if (-not (Test-Path -LiteralPath $tmpPath) -or ((Get-Item -LiteralPath $tmpPath).Length -le 0)) {
        throw "Downloaded file is empty: $Label"
    }
    Move-Item -LiteralPath $tmpPath -Destination $DestPath -Force
}

function Copy-DirectoryClean([string]$SourceDir, [string]$DestDir, [string[]]$ExcludeDirs = @()) {
    if (Test-Path -LiteralPath $DestDir) {
        Remove-Item -LiteralPath $DestDir -Recurse -Force
    }
    New-Item -ItemType Directory -Path $DestDir -Force | Out-Null

    $robocopyArgs = @($SourceDir, $DestDir, "/E", "/NFL", "/NDL", "/NJH", "/NJS", "/NC", "/NS", "/NP")
    if ($ExcludeDirs.Count -gt 0) {
        $robocopyArgs += "/XD"
        $robocopyArgs += $ExcludeDirs
    }
    & robocopy @robocopyArgs | Out-Null
    if ($LASTEXITCODE -ge 8) {
        throw "robocopy failed ($SourceDir -> $DestDir) with exit code $LASTEXITCODE."
    }
    $global:LASTEXITCODE = 0
}

function Ensure-MpvPlugin([string]$PreferredMpvDir, [string]$DepsDir, [switch]$AllowDownload) {
    $mpvExe = Join-Path $PreferredMpvDir "mpv.exe"
    if (Test-Path -LiteralPath $mpvExe) {
        return $PreferredMpvDir
    }

    $cachedMpvDir = Join-Path $DepsDir "mpv"
    if (Test-Path -LiteralPath (Join-Path $cachedMpvDir "mpv.exe")) {
        return $cachedMpvDir
    }

    if (-not $AllowDownload) {
        throw "Plugins\Mpv\mpv.exe not found at '$PreferredMpvDir'. Place mpv binaries there or pass -DownloadMpv."
    }

    $sevenZip = Get-Command 7z -ErrorAction SilentlyContinue
    if (-not $sevenZip) {
        $default7z = "C:\Program Files\7-Zip\7z.exe"
        if (Test-Path -LiteralPath $default7z) {
            $sevenZipPath = $default7z
        } else {
            throw "7z.exe is required to extract mpv archive when -DownloadMpv is used."
        }
    } else {
        $sevenZipPath = $sevenZip.Source
    }

    Write-Host "  [download] Fetching latest x86_64 mpv release from shinchiro/mpv-winbuild-cmake..."
    $headers = @{ "User-Agent" = "BreadJWallpaper-ReleaseBuilder" }
    $ghToken = if (-not [string]::IsNullOrWhiteSpace($env:GH_TOKEN)) { $env:GH_TOKEN } else { $env:GITHUB_TOKEN }
    if (-not [string]::IsNullOrWhiteSpace($ghToken)) {
        $headers["Authorization"] = "Bearer $ghToken"
    }

    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/shinchiro/mpv-winbuild-cmake/releases/latest" -Headers $headers
    $asset = $release.assets |
        Where-Object { $_.name -match "^mpv-x86_64-\d+.*\.7z$" -and $_.name -notmatch "v3" } |
        Select-Object -First 1
    if (-not $asset) {
        $asset = $release.assets | Where-Object { $_.name -match "^mpv-x86_64-.*\.7z$" } | Select-Object -First 1
    }
    if (-not $asset) {
        throw "Could not find an x86_64 mpv .7z asset in shinchiro/mpv-winbuild-cmake latest release."
    }

    $archivePath = Join-Path $DepsDir $asset.name
    Invoke-FileDownload -Url $asset.browser_download_url -DestPath $archivePath -Label $asset.name

    if (Test-Path -LiteralPath $cachedMpvDir) {
        Remove-Item -LiteralPath $cachedMpvDir -Recurse -Force
    }
    New-Item -ItemType Directory -Path $cachedMpvDir -Force | Out-Null

    & $sevenZipPath x $archivePath "-o$cachedMpvDir" -y | Out-Null
    Assert-ExitCode "7z extract mpv"

    if (-not (Test-Path -LiteralPath (Join-Path $cachedMpvDir "mpv.exe"))) {
        throw "Extracted mpv archive does not contain mpv.exe at $cachedMpvDir."
    }

    # Remove downloaded archive so CI caches only the extracted mpv directory
    if (Test-Path -LiteralPath $archivePath) {
        Remove-Item -LiteralPath $archivePath -Force
    }
    return $cachedMpvDir
}

# --- Main ---

$repoRoot = Resolve-RepoRoot
$livelyCsproj = Join-Path $repoRoot "src\Lively\Lively\Lively.csproj"
$winUiCsproj = Join-Path $repoRoot "src\Lively\Lively.UI.WinUI\Lively.UI.WinUI.csproj"
$issPath = Join-Path $repoRoot "src\installer\Script_x64.iss"

if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = Get-DefaultVersion -LivelyCsprojPath $livelyCsproj
}
if ($Version -notmatch "^\d+\.\d+\.\d+\.\d+$") {
    throw "Version '$Version' must be a 4-part version (X.Y.Z.W), required by GithubUtil.GetVersion."
}

if ($RequireChangelog) {
    Get-ReleaseChangelogText -RepoRoot $repoRoot -Version $Version -RequireChangelog:$RequireChangelog | Out-Null
}

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $repoRoot "artifacts\release"
}
$explicitMpvDir = $PSBoundParameters.ContainsKey("MpvDir") -and (-not [string]::IsNullOrWhiteSpace($MpvDir))
if (-not $explicitMpvDir) {
    $MpvDir = Join-Path $repoRoot "src\Lively\Lively\Plugins\Mpv"
}

$versionRoot = Join-Path $OutputRoot $Version
$stageDir = Join-Path $versionRoot "stage"
$outDir = Join-Path $versionRoot "output"
$depsDir = Join-Path $OutputRoot "_deps"

Write-Step "BreadJ Wallpaper Release Builder"
Write-Host "  Version       : $Version"
Write-Host "  Configuration : $Configuration|$Platform"
Write-Host "  StageDir      : $stageDir"
Write-Host "  OutputDir     : $outDir"

# 1. Build Lively.UI.WinUI
Write-Step "Building Lively.UI.WinUI ($Configuration|$Platform, v$Version)"
& dotnet build $winUiCsproj `
    -c $Configuration `
    -p:Platform=$Platform `
    -p:IsMsixRelease=false `
    -p:AssemblyVersion=$Version `
    -p:FileVersion=$Version `
    -p:Version=$Version `
    -clp:ErrorsOnly
Assert-ExitCode "dotnet build Lively.UI.WinUI"

$winUiBuildDir = Resolve-BuildOutputDir `
    -BaseTfmDir (Join-Path $repoRoot "src\Lively\Lively.UI.WinUI\bin\$Platform\$Configuration\net9.0-windows10.0.22621.0") `
    -Platform $Platform `
    -ExeName "Lively.UI.WinUI.exe"

# 2. Build Lively core
Write-Step "Building Lively ($Configuration|$Platform, v$Version)"
& dotnet build $livelyCsproj `
    -c $Configuration `
    -p:Platform=$Platform `
    -p:AssemblyVersion=$Version `
    -p:FileVersion=$Version `
    -p:Version=$Version `
    -clp:ErrorsOnly
Assert-ExitCode "dotnet build Lively"

$livelyBuildDir = Resolve-BuildOutputDir `
    -BaseTfmDir (Join-Path $repoRoot "src\Lively\Lively\bin\$Platform\$Configuration\net9.0-windows10.0.18362.0") `
    -Platform $Platform `
    -ExeName "Lively.exe"

# 3. Stage clean Release payload
Write-Step "Staging Release payload and verifying fresh Plugins\UI & Plugins\Mpv"
$staleUiPluginDir = Join-Path $livelyBuildDir "Plugins\UI"
Copy-DirectoryClean -SourceDir $livelyBuildDir -DestDir $stageDir -ExcludeDirs @($staleUiPluginDir)

$stagedUiDir = Join-Path $stageDir "Plugins\UI"
Copy-DirectoryClean -SourceDir $winUiBuildDir -DestDir $stagedUiDir

# Verify fresh WinUI binaries via SHA-256
foreach ($file in @("Lively.UI.WinUI.exe", "Lively.UI.WinUI.dll")) {
    $srcHash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $winUiBuildDir $file)).Hash
    $dstHash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $stagedUiDir $file)).Hash
    if ($srcHash -ne $dstHash) {
        throw "SHA-256 mismatch for staged $file ($srcHash != $dstHash)."
    }
    Write-Host "  [verified] Plugins\UI\$file SHA-256 = $dstHash"
}

# Ensure Plugins\Mpv exists in stage (explicit -MpvDir always overrides)
$stagedMpvDir = Join-Path $stageDir "Plugins\Mpv"
if ($explicitMpvDir -or (-not (Test-Path -LiteralPath (Join-Path $stagedMpvDir "mpv.exe")))) {
    $resolvedMpv = Ensure-MpvPlugin -PreferredMpvDir $MpvDir -DepsDir $depsDir -AllowDownload:$DownloadMpv
    Copy-DirectoryClean -SourceDir $resolvedMpv -DestDir $stagedMpvDir
}
if (-not (Test-Path -LiteralPath (Join-Path $stagedMpvDir "mpv.exe"))) {
    throw "Staged Plugins\Mpv\mpv.exe is missing."
}

# Strip PDBs unless -IncludeSymbols
if (-not $IncludeSymbols) {
    $pdbs = Get-ChildItem -Path $stageDir -Filter "*.pdb" -Recurse -File
    foreach ($pdb in $pdbs) {
        Remove-Item -LiteralPath $pdb.FullName -Force
    }
    Write-Host "  [cleaned] Removed $($pdbs.Count) .pdb symbol file(s) from stage."
}

# Prune non-Windows / non-x64 native runtimes (e.g. linux-*, osx-*, win-arm64, win-x86) to reduce installer size
$keepRuntimeDirs = @("win", "win-x64", "win10-x64")
$prunedRuntimes = 0
foreach ($rtRoot in @((Join-Path $stageDir "runtimes"), (Join-Path $stageDir "Plugins\UI\runtimes"))) {
    if (Test-Path -LiteralPath $rtRoot) {
        Get-ChildItem -LiteralPath $rtRoot -Directory | Where-Object { $keepRuntimeDirs -notcontains $_.Name } | ForEach-Object {
            Remove-Item -LiteralPath $_.FullName -Recurse -Force
            $prunedRuntimes++
        }
    }
}
if ($prunedRuntimes -gt 0) {
    Write-Host "  [cleaned] Pruned $prunedRuntimes non-win-x64 runtime director(ies)."
}

# Verify embedded FileVersion and managed AssemblyVersion match requested Version
foreach ($relPath in @("Lively.exe", "Plugins\UI\Lively.UI.WinUI.dll")) {
    $fullPath = Join-Path $stageDir $relPath
    $fileVer = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($fullPath).FileVersion
    if ($fileVer -ne $Version) {
        throw "FileVersion mismatch for ${relPath}: expected '$Version', got '$fileVer'."
    }
    Write-Host "  [version] $relPath FileVersion = $fileVer"
}

foreach ($asmRel in @("Lively.dll", "Plugins\UI\Lively.UI.WinUI.dll")) {
    $asmFullPath = Join-Path $stageDir $asmRel
    $asmVer = [System.Reflection.AssemblyName]::GetAssemblyName($asmFullPath).Version.ToString()
    if ($asmVer -ne $Version) {
        throw "AssemblyVersion mismatch for ${asmRel}: expected '$Version', got '$asmVer'."
    }
    Write-Host "  [version] $asmRel AssemblyVersion = $asmVer"
}

function Write-StageManifest {
    $stageFiles = Get-ChildItem -LiteralPath $stageDir -Recurse -File
    $totalBytes = ($stageFiles | Measure-Object -Property Length -Sum).Sum
    $manifest = [ordered]@{
        version       = $Version
        configuration = "$Configuration|$Platform"
        builtAtUtc    = (Get-Date).ToUniversalTime().ToString("o")
        fileCount     = $stageFiles.Count
        totalBytes    = $totalBytes
        keyBinaries   = [ordered]@{
            "Lively.exe"                     = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $stageDir "Lively.exe")).Hash
            "Plugins/UI/Lively.UI.WinUI.exe" = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $stageDir "Plugins\UI\Lively.UI.WinUI.exe")).Hash
            "Plugins/UI/Lively.UI.WinUI.dll" = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $stageDir "Plugins\UI\Lively.UI.WinUI.dll")).Hash
            "Plugins/Mpv/mpv.exe"            = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $stageDir "Plugins\Mpv\mpv.exe")).Hash
        }
    }
    $manifestPath = Join-Path $outDir "stage-manifest.json"
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    Write-Host "  [manifest] $manifestPath ($($stageFiles.Count) files, $([math]::Round($totalBytes / 1MB, 2)) MB)"
}

New-Item -ItemType Directory -Path $outDir -Force | Out-Null
if ($SkipInstaller) {
    Write-StageManifest
    Write-Step "SkipInstaller specified; Release build and staging completed successfully."
    exit 0
}

# 4. Prepare Inno Setup prerequisites
Write-Step "Checking Inno Setup prerequisites in $depsDir"
$vcRedistPath = Join-Path $depsDir "VC\VC_redist.x64.exe"
$dotnetDesktopPath = Join-Path $depsDir "dotnetcore\windowsdesktop-runtime-9.0.11-win-x64.exe"
$netcoreCheckPath = Join-Path $depsDir "dotnetcore\netcorecheck.exe"

if (-not $SkipDepsDownload) {
    Invoke-FileDownload -Url "https://aka.ms/vs/17/release/vc_redist.x64.exe" -DestPath $vcRedistPath -Label "VC_redist.x64.exe"
    Invoke-FileDownload -Url "https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/9.0.11/windowsdesktop-runtime-9.0.11-win-x64.exe" -DestPath $dotnetDesktopPath -Label "windowsdesktop-runtime-9.0.11-win-x64.exe"
    Invoke-FileDownload -Url "https://go.microsoft.com/fwlink/?linkid=2135504" -DestPath $netcoreCheckPath -Label "netcorecheck.exe (x64)"
}

foreach ($req in @($vcRedistPath, $dotnetDesktopPath, $netcoreCheckPath)) {
    if (-not (Test-Path -LiteralPath $req)) {
        throw "Missing Inno Setup prerequisite: $req"
    }
}

# 5. Locate ISCC.exe
$resolvedIscc = Resolve-Iscc -ExplicitPath $IsccPath
if (-not $resolvedIscc) {
    throw "ISCC.exe (Inno Setup 6) not found. Install via 'winget install JRSoftware.InnoSetup' or pass -IsccPath, or use -SkipInstaller to test build/staging only."
}

# 6 & 7. Optional Authenticode signing + Compile Inno Setup installer
$isccArgs = @(
    "/DMyAppVersion=$Version",
    "/DReleaseDir=$stageDir",
    "/DDepsDir=$depsDir",
    "/DOutputDir=$outDir"
)

$isSigned = $false
$signWrapperPath = $null
try {
    if (-not [string]::IsNullOrWhiteSpace($SignPfxPath)) {
        if (-not (Test-Path -LiteralPath $SignPfxPath)) {
            throw "SignPfxPath not found: $SignPfxPath"
        }
        $signTool = Resolve-SignTool
        if (-not $signTool) {
            throw "signtool.exe not found in PATH or Windows Kits 10."
        }

        $hasSignPwd = -not [string]::IsNullOrWhiteSpace($SignPfxPassword)
        Write-Step "Signing staged executables with signtool.exe"
        foreach ($binRel in @("Lively.exe", "Plugins\UI\Lively.UI.WinUI.exe")) {
            $binPath = Join-Path $stageDir $binRel
            $signArgs = @("sign", "/fd", "SHA256", "/f", $SignPfxPath)
            if ($hasSignPwd) { $signArgs += @("/p", $SignPfxPassword) }
            $signArgs += @("/tr", $TimestampUrl, "/td", "SHA256", $binPath)
            & $signTool @signArgs
            Assert-ExitCode "signtool $binRel"
        }

        # Use a temp wrapper + env var so ISCC.exe never receives password on its command line
        $signWrapperPath = Join-Path $env:TEMP ("breadj-sign-" + [Guid]::NewGuid().ToString("N") + ".cmd")
        if ($hasSignPwd) {
            $env:BREADJ_SIGN_PFX_PWD = $SignPfxPassword
            $wrapperContent = "@echo off`r`n`"$signTool`" sign /fd SHA256 /f `"$SignPfxPath`" /p `"%BREADJ_SIGN_PFX_PWD%`" /tr `"$TimestampUrl`" /td SHA256 %1`r`n"
        } else {
            $wrapperContent = "@echo off`r`n`"$signTool`" sign /fd SHA256 /f `"$SignPfxPath`" /tr `"$TimestampUrl`" /td SHA256 %1`r`n"
        }
        [IO.File]::WriteAllText($signWrapperPath, $wrapperContent, [Text.Encoding]::ASCII)

        $isccArgs += "/DUseSignTool"
        $isccArgs += "/Ssigntool=`"$signWrapperPath`" `$f"
        $isSigned = $true
    }

    Write-Step "Compiling Inno Setup installer via $resolvedIscc"
    $isccArgs += $issPath
    & $resolvedIscc @isccArgs
    Assert-ExitCode "ISCC.exe"
} finally {
    if ($signWrapperPath -and (Test-Path -LiteralPath $signWrapperPath)) {
        Remove-Item -LiteralPath $signWrapperPath -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path Env:\BREADJ_SIGN_PFX_PWD) {
        Remove-Item Env:\BREADJ_SIGN_PFX_PWD -ErrorAction SilentlyContinue
    }
}

$expectedInstallerName = "BreadJWallpaper_${Version}_x64.exe"
$installerPath = Join-Path $outDir $expectedInstallerName
if (-not (Test-Path -LiteralPath $installerPath) -or ((Get-Item -LiteralPath $installerPath).Length -le 0)) {
    throw "Expected installer not produced: $installerPath"
}

# 8. Generate SHA256SUMS.txt & Chinese Release Notes
Write-StageManifest
Write-Step "Generating SHA256SUMS.txt, changelog.txt and Release Notes"
$installerHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $installerPath).Hash.ToLowerInvariant()
$installerSizeMb = [math]::Round((Get-Item -LiteralPath $installerPath).Length / 1MB, 2)
$shaSumsPath = Join-Path $outDir "SHA256SUMS.txt"
"$installerHash  $expectedInstallerName" | Set-Content -LiteralPath $shaSumsPath -Encoding ASCII

$signStatusNote = if ($isSigned) {
    '已完成 Authenticode 代码签名。'
} else {
    '本安装包尚未进行代码签名，首次安装时 Windows SmartScreen 可能会提示「Windows 已保护你的电脑」，请核对下方 SHA-256 校验值后选择「仍要运行」。'
}

$changelogBody = Get-ReleaseChangelogText -RepoRoot $repoRoot -Version $Version -RequireChangelog:$RequireChangelog
$changelogPath = Join-Path $outDir "changelog.txt"
$utf8NoBom = [System.Text.UTF8Encoding]::new($false)
[System.IO.File]::WriteAllText($changelogPath, $changelogBody + "`n", $utf8NoBom)

$notesPath = Join-Path $outDir "release-notes-$Version.md"
$notesContent = @"
# 面包集壁纸 Windows v$Version

## 本次更新

$changelogBody

## 下载与安装

- 推荐前往[官网下载页](https://wallpaper.breadj.com/#download)，通过百度网盘或阿里云盘下载安装包。也可从下方 Assets 下载 ``$expectedInstallerName``（约 $installerSizeMb MB），无需下载 Source code。
- **系统要求**：Windows 10 1903 (18362) 或 Windows 11 (64 位 x64)。
- 支持全新安装和原地覆盖升级。覆盖升级会保留本地壁纸、应用设置和账号登录状态，安装程序会提示退出正在运行的面包集壁纸。
- **Windows 安全提示**：$signStatusNote

在安装包所在目录运行 PowerShell，核对 SHA-256：

~~~powershell
Get-FileHash .\$expectedInstallerName -Algorithm SHA256
~~~

预期 SHA-256：``$installerHash``
"@
[System.IO.File]::WriteAllText($notesPath, $notesContent + "`n", $utf8NoBom)

Write-Step "Release packaging complete!"
Write-Host "  Installer : $installerPath ($installerSizeMb MB)" -ForegroundColor Green
Write-Host "  SHA-256   : $installerHash" -ForegroundColor Green
Write-Host "  Checksums : $shaSumsPath"
Write-Host "  Changelog : $changelogPath"
Write-Host "  Notes     : $notesPath"
