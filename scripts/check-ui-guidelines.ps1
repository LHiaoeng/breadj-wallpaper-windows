<#
.SYNOPSIS
    Lightweight static UI guideline check for Lively.UI.WinUI.

.DESCRIPTION
    Checks XAML files under src/Lively/Lively.UI.WinUI (excluding bin/obj and Styles/Tokens.xaml) for:
    1. Hardcoded #RGB / #RRGGBB / #AARRGGBB color literals outside Styles/Tokens.xaml.
    2. Unsupported <Style.Resources> blocks in WinUI 3.
    3. Non-standard CornerRadius integer values outside the approved scale.
    Also verifies zh-CN/Resources.resw and en-US/Resources.resw key parity when requested or changed.
#>
[CmdletBinding()]
param(
    [switch]$All,
    [string[]]$Paths,
    [switch]$CheckResw
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$uiRoot = Join-Path $repoRoot 'src\Lively\Lively.UI.WinUI'
$tokensRelative = 'src/Lively/Lively.UI.WinUI/Styles/Tokens.xaml'

$allowedRadii = @(0, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 24, 50)
$hexPattern = '(?i)(?<!&)#(?:[0-9A-F]{3}|[0-9A-F]{6}|[0-9A-F]{8})\b'

function Normalize-RepoPath {
    param([string]$InputPath)
    if ([string]::IsNullOrWhiteSpace($InputPath)) {
        return $null
    }
    $resolved = if ([System.IO.Path]::IsPathRooted($InputPath)) {
        $InputPath
    }
    else {
        Join-Path $repoRoot $InputPath
    }
    if (-not (Test-Path -LiteralPath $resolved)) {
        return $null
    }
    $full = (Resolve-Path -LiteralPath $resolved).Path
    if ($full.StartsWith($repoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        return $full.Substring($repoRoot.Length).TrimStart('\', '/').Replace('\', '/')
    }
    return $full.Replace('\', '/')
}

$targetXamlRelPaths = New-Object System.Collections.Generic.List[string]
$shouldCheckResw = [bool]$CheckResw

if ($Paths -and $Paths.Count -gt 0) {
    foreach ($rawPath in $Paths) {
        foreach ($p in ($rawPath -split ',')) {
            $rel = Normalize-RepoPath $p.Trim()
            if (-not $rel) {
                continue
            }
            if ($rel -like '*.resw') {
                $shouldCheckResw = $true
                continue
            }
            if ($rel -like 'src/Lively/Lively.UI.WinUI/*.xaml' -and
                $rel -notmatch '/(bin|obj)/' -and
                $rel -ine $tokensRelative) {
                $targetXamlRelPaths.Add($rel)
            }
        }
    }
}
elseif ($All) {
    $shouldCheckResw = $true
    $xamlFiles = Get-ChildItem -Path $uiRoot -Recurse -Filter '*.xaml' -File | Where-Object {
        $_.FullName -notmatch '\\(bin|obj)\\' -and
        $_.FullName -notlike '*\Styles\Tokens.xaml'
    }
    foreach ($f in $xamlFiles) {
        $targetXamlRelPaths.Add((Normalize-RepoPath $f.FullName))
    }
}
else {
    $gitLines = & git -C $repoRoot status --porcelain -- src/Lively/Lively.UI.WinUI
    foreach ($line in $gitLines) {
        if ([string]::IsNullOrWhiteSpace($line) -or $line.Length -lt 4) {
            continue
        }
        $entry = $line.Substring(3).Trim()
        if ($entry -match ' -> (.+)$') {
            $entry = $Matches[1].Trim()
        }
        $entry = $entry.Trim('"').Replace('\', '/')
        if ($entry -like '*.resw') {
            $shouldCheckResw = $true
            continue
        }
        if ($entry -like '*.xaml' -and
            $entry -notmatch '/(bin|obj)/' -and
            $entry -ine $tokensRelative -and
            (Test-Path -LiteralPath (Join-Path $repoRoot $entry))) {
            $targetXamlRelPaths.Add($entry)
        }
    }
}

$violations = New-Object System.Collections.Generic.List[string]
$uniqueXamlPaths = $targetXamlRelPaths | Sort-Object -Unique

foreach ($relPath in $uniqueXamlPaths) {
    $fullPath = Join-Path $repoRoot $relPath
    $lines = Get-Content -LiteralPath $fullPath -Encoding UTF8
    $inComment = $false
    $strippedLines = New-Object System.Collections.Generic.List[string]

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $lineNum = $i + 1
        $text = $lines[$i]

        # Strip XML comments across single or multiple lines.
        if ($inComment) {
            $endIdx = $text.IndexOf('-->')
            if ($endIdx -lt 0) {
                $strippedLines.Add('')
                continue
            }
            $text = $text.Substring($endIdx + 3)
            $inComment = $false
        }

        while ($true) {
            $startIdx = $text.IndexOf('<!--')
            if ($startIdx -lt 0) {
                break
            }
            $endIdx = $text.IndexOf('-->', $startIdx + 4)
            if ($endIdx -ge 0) {
                $text = $text.Remove($startIdx, ($endIdx - $startIdx) + 3)
            }
            else {
                $text = $text.Substring(0, $startIdx)
                $inComment = $true
                break
            }
        }

        $strippedLines.Add($text)
        if ([string]::IsNullOrWhiteSpace($text)) {
            continue
        }

        if ($text -match '<Style\.Resources\b') {
            $violations.Add("${relPath}:${lineNum}: Unsupported <Style.Resources> in WinUI 3; use a Styles/Buttons.xaml ControlTemplate or element <Button.Resources>.")
        }

        $hexMatches = [regex]::Matches($text, $hexPattern)
        foreach ($m in $hexMatches) {
            $violations.Add("${relPath}:${lineNum}: Hardcoded color literal '$($m.Value)' outside Styles/Tokens.xaml; reference a semantic ThemeResource brush.")
        }

        $radiusMatches = [regex]::Matches($text, 'CornerRadius="([^"]+)"')
        foreach ($rm in $radiusMatches) {
            $rawRadius = $rm.Groups[1].Value.Trim()
            if ($rawRadius.StartsWith('{')) {
                continue
            }
            $parts = $rawRadius -split '[,\s]+' | Where-Object { $_ -ne '' }
            foreach ($part in $parts) {
                [double]$parsed = 0
                if ([double]::TryParse($part, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) {
                    $rounded = [int][Math]::Round($parsed)
                    if ([Math]::Abs($parsed - $rounded) -gt 0.001 -or $allowedRadii -notcontains $rounded) {
                        $violations.Add("${relPath}:${lineNum}: Non-standard CornerRadius '$rawRadius'; use Styles/Tokens.xaml constants or approved scale ($($allowedRadii -join '/')).")
                        break
                    }
                }
            }
        }
    }

    # Multi-line check: FlyoutPresenter styles must inherit DefaultFlyoutPresenterStyle to preserve Win11 rounded corners & shadow.
    $strippedDoc = $strippedLines -join "`n"
    $flyoutStyleMatches = [regex]::Matches($strippedDoc, '<Style\b([^>]*\bTargetType="FlyoutPresenter"[^>]*)>')
    foreach ($fm in $flyoutStyleMatches) {
        if ($fm.Groups[1].Value -notmatch '\bBasedOn=') {
            $lineNum = ($strippedDoc.Substring(0, $fm.Index) -split "`n").Count
            $violations.Add("${relPath}:${lineNum}: FlyoutPresenter Style missing BasedOn=`"{StaticResource DefaultFlyoutPresenterStyle}`"; inherit it to keep native rounded corners and shadow.")
        }
    }
}

if ($shouldCheckResw) {
    $zhPath = Join-Path $uiRoot 'Strings\zh-CN\Resources.resw'
    $enPath = Join-Path $uiRoot 'Strings\en-US\Resources.resw'
    if ((Test-Path -LiteralPath $zhPath) -and (Test-Path -LiteralPath $enPath)) {
        [xml]$zhXml = Get-Content -LiteralPath $zhPath -Encoding UTF8
        [xml]$enXml = Get-Content -LiteralPath $enPath -Encoding UTF8

        $zhKeys = @{}
        foreach ($d in $zhXml.root.data) {
            if ($d.name) { $zhKeys[$d.name] = $true }
        }
        $enKeys = @{}
        foreach ($d in $enXml.root.data) {
            if ($d.name) { $enKeys[$d.name] = $true }
        }

        foreach ($k in ($zhKeys.Keys | Sort-Object)) {
            if (-not $enKeys.ContainsKey($k)) {
                $violations.Add("src/Lively/Lively.UI.WinUI/Strings/en-US/Resources.resw: Missing key '$k' (present in zh-CN).")
            }
        }
        foreach ($k in ($enKeys.Keys | Sort-Object)) {
            if (-not $zhKeys.ContainsKey($k)) {
                $violations.Add("src/Lively/Lively.UI.WinUI/Strings/zh-CN/Resources.resw: Missing key '$k' (present in en-US).")
            }
        }
    }
}

Write-Host "Checked $($uniqueXamlPaths.Count) XAML file(s)$(if ($shouldCheckResw) { ' + resw parity' })."
if ($violations.Count -gt 0) {
    Write-Host "Found $($violations.Count) UI guideline violation(s):" -ForegroundColor Red
    foreach ($v in $violations) {
        Write-Host "  - $v" -ForegroundColor Red
    }
    exit 1
}

Write-Host 'UI guideline check passed with 0 violations.' -ForegroundColor Green
exit 0
