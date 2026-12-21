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

    $destDir = Join-Path $GameModsDir $FolderMap[$name]
    $destBin = Join-Path $destDir "bin\Release"
    $destAbout = Join-Path $destDir "about"

    New-Item -ItemType Directory -Force -Path $destBin, $destAbout | Out-Null

    $dlls = @(Get-ChildItem -LiteralPath $releaseDir -Filter "*.dll" -File)
    if ($dlls.Count -eq 0) {
        throw "No release DLL found for '$name' in $releaseDir"
    }
    foreach ($dll in $dlls) {
        Copy-Item -LiteralPath $dll.FullName -Destination (Join-Path $destBin $dll.Name) -Force
    }

    if (Test-Path -LiteralPath $aboutDir) {
        Copy-Item -Path (Join-Path $aboutDir "*") -Destination $destAbout -Recurse -Force
    }
    Copy-Item -LiteralPath $metaPath -Destination (Join-Path $destDir "metadata.json") -Force

    if ($name -eq "save-manager") {
        $bundleSrc = Join-Path $srcDir "assets\savemanager_ui"
        if (Test-Path -LiteralPath $bundleSrc) {
            $destAssets = Join-Path $destDir "assets"
            New-Item -ItemType Directory -Force -Path $destAssets | Out-Null
            Copy-Item -LiteralPath $bundleSrc -Destination (Join-Path $destAssets "savemanager_ui") -Force
        }
    }

    Write-Host "Deployed $name v$($meta.modVer) -> $destDir"
}
