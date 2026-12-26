param(
    [string]$Mod = "all",
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Shape of Dreams",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$ModsDir = Join-Path $RepoRoot "mods"
$BuildScript = Join-Path $PSScriptRoot "build-all.ps1"
$GameModsDir = Join-Path $GameDir "Mods"

$FolderMap = @{
    "skill-control" = "ShapeOfDreamsSkillControl"
    "save-manager"  = "ShapeOfDreamsSaveManager"
    "dream-pact"    = "ShapeOfDreamsDreamPact"
    "dream-sight"   = "ShapeOfDreamsDreamSight"
    "star-chart"    = "ShapeOfDreamsStarChart"
}

$AllowedAboutFiles = @(
    "metadata.json",
    "description.txt",
    "changelog.txt",
    "icon.png",
    "preview.png",
    "publishedfileid.txt"
)

function Normalize-Version4 {
    param([string]$VersionText)
    if ([string]::IsNullOrWhiteSpace($VersionText)) {
        return $null
    }
    $clean = ($VersionText.Trim() -split '[-+]')[0]
    $parts = $clean -split '\.'
    if ($parts.Count -lt 2 -or $parts.Count -gt 4) {
        return $null
    }
    $nums = @()
    foreach ($part in $parts) {
        $n = 0
        if (-not [int]::TryParse($part, [ref]$n) -or $n -lt 0) {
            return $null
        }
        $nums += $n
    }
    while ($nums.Count -lt 4) {
        $nums += 0
    }
    return ($nums -join '.')
}

if (-not $SkipBuild) {
    $buildParams = @{
        Mod     = $Mod
        GameDir = $GameDir
    }
    $global:LASTEXITCODE = 0
    & $BuildScript @buildParams
    if ($LASTEXITCODE -ne 0) {
        throw "build-all.ps1 failed with exit code $LASTEXITCODE"
    }
}

$Selected = @()
if ($Mod -eq "all" -or [string]::IsNullOrWhiteSpace($Mod)) {
    $Selected = @($FolderMap.Keys | Sort-Object)
} else {
    if (-not $FolderMap.ContainsKey($Mod)) {
        throw "Unknown mod '$Mod'. Expected one of: $(($FolderMap.Keys | Sort-Object) -join ', ')"
    }
    $Selected = @($Mod)
}

foreach ($name in $Selected) {
    $srcDir = Join-Path $ModsDir $name
    $releaseDir = Join-Path $srcDir "bin\Release"
    $aboutDir = Join-Path $srcDir "about"
    $metaPath = Join-Path $aboutDir "metadata.json"

    if (-not (Test-Path -LiteralPath $metaPath)) {
        throw "Missing metadata.json for '$name': $metaPath"
    }
    $meta = Get-Content -LiteralPath $metaPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $expectedVer = Normalize-Version4 -VersionText ([string]$meta.modVer)
    if ([string]::IsNullOrWhiteSpace($expectedVer)) {
        throw "Invalid modVer '$($meta.modVer)' in $metaPath"
    }

    $dlls = @(Get-ChildItem -LiteralPath $releaseDir -Filter "*.dll" -File -ErrorAction SilentlyContinue)
    if ($dlls.Count -eq 0) {
        throw "No release DLL found for '$name' in $releaseDir"
    }

    $dllsToValidate = @()
    if ($null -ne $meta.assemblies -and @($meta.assemblies).Count -gt 0) {
        foreach ($relAsm in @($meta.assemblies)) {
            $asmPath = Join-Path $srcDir ([string]$relAsm)
            if (-not (Test-Path -LiteralPath $asmPath -PathType Leaf)) {
                throw "Assembly listed in metadata.json not found for '$name': $asmPath"
            }
            $dllsToValidate += Get-Item -LiteralPath $asmPath
        }
    } else {
        $dllsToValidate = $dlls
    }

    foreach ($dll in $dllsToValidate) {
        $fvi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll.FullName)
        $rawDllVer = if (-not [string]::IsNullOrWhiteSpace($fvi.FileVersion)) { $fvi.FileVersion } else { $fvi.ProductVersion }
        $actualVer = Normalize-Version4 -VersionText $rawDllVer
        if ($actualVer -ne $expectedVer) {
            throw "Version mismatch for '$name': about/metadata.json modVer='$($meta.modVer)' ($expectedVer) != $($dll.Name) FileVersion='$rawDllVer' ($actualVer). Sync versions and rebuild before deploying."
        }
    }

    $destDir = Join-Path $GameModsDir $FolderMap[$name]
    $destBin = Join-Path $destDir "bin\Release"
    $destAbout = Join-Path $destDir "about"

    New-Item -ItemType Directory -Force -Path $destBin, $destAbout | Out-Null

    foreach ($dll in $dlls) {
        Copy-Item -LiteralPath $dll.FullName -Destination (Join-Path $destBin $dll.Name) -Force
    }

    if (Test-Path -LiteralPath $aboutDir) {
        foreach ($aboutFile in $AllowedAboutFiles) {
            $srcAboutFile = Join-Path $aboutDir $aboutFile
            if (Test-Path -LiteralPath $srcAboutFile -PathType Leaf) {
                Copy-Item -LiteralPath $srcAboutFile -Destination (Join-Path $destAbout $aboutFile) -Force
            }
        }
    }

    $srcAudio = Join-Path $srcDir "audio"
    if (Test-Path -LiteralPath $srcAudio -PathType Container) {
        $destAudio = Join-Path $destDir "audio"
        if (Test-Path -LiteralPath $destAudio) {
            Remove-Item -LiteralPath $destAudio -Recurse -Force
        }
        Copy-Item -LiteralPath $srcAudio -Destination $destAudio -Recurse -Force
    }

    $stalePaths = @(
        (Join-Path $destDir "about\screenshots"),
        (Join-Path $destDir "docs"),
        (Join-Path $destDir "assets"),
        (Join-Path $destDir "metadata.json"),
        (Join-Path $destDir "README.md")
    )
    foreach ($stalePath in $stalePaths) {
        if (Test-Path -LiteralPath $stalePath) {
            Remove-Item -LiteralPath $stalePath -Recurse -Force
            Write-Host "Pruned stale path: $stalePath"
        }
    }
    $stalePreviews = @(Get-ChildItem -LiteralPath $destAbout -Filter "ui-preview*.png" -File -ErrorAction SilentlyContinue)
    foreach ($stalePreview in $stalePreviews) {
        Remove-Item -LiteralPath $stalePreview.FullName -Force
        Write-Host "Pruned stale file: $($stalePreview.FullName)"
    }

    Write-Host "Deployed $name v$($meta.modVer) -> $destDir"
}
