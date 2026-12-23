param(
    [string]$Mod = "all",
    [string]$GameDir = ""
)

$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$ModsDir = Join-Path $RepoRoot "mods"

if (-not (Test-Path -LiteralPath $ModsDir)) {
    throw "Mods directory not found: $ModsDir"
}

$Targets = @()
if ($Mod -eq "all" -or [string]::IsNullOrWhiteSpace($Mod)) {
    $Targets = @(
        Get-ChildItem -LiteralPath $ModsDir -Directory |
            Sort-Object Name |
            ForEach-Object {
                $script = Join-Path $_.FullName "build.ps1"
                if (Test-Path -LiteralPath $script) {
                    [pscustomobject]@{
                        Name   = $_.Name
                        Dir    = $_.FullName
                        Script = $script
                    }
                }
            }
    )
} else {
    $modDir = Join-Path $ModsDir $Mod
    $script = Join-Path $modDir "build.ps1"
    if (-not (Test-Path -LiteralPath $script)) {
        throw "Build script not found for mod '$Mod': $script"
    }
    $Targets = @(
        [pscustomobject]@{
            Name   = $Mod
            Dir    = $modDir
            Script = $script
        }
    )
}

if ($Targets.Count -eq 0) {
    throw "No mod build scripts found under $ModsDir"
}

$Summary = @()
foreach ($t in $Targets) {
    Write-Host "=== Building $($t.Name) ==="
    if ($t.Name -eq "skill-control") {
        $locScript = Join-Path $t.Dir "scripts\check-localization.ps1"
        if (-not (Test-Path -LiteralPath $locScript)) {
            throw "Localization check script not found for mod '$($t.Name)': $locScript"
        }
        Write-Host "--- Checking localization ($($t.Name)) ---"
        $global:LASTEXITCODE = 0
        & $locScript
        if ($LASTEXITCODE -ne 0) {
            throw "Localization check failed for mod '$($t.Name)' with exit code $LASTEXITCODE"
        }
    }
    $cmdInfo = Get-Command $t.Script
    $invokeParams = @{}
    if (-not [string]::IsNullOrWhiteSpace($GameDir) -and $cmdInfo.Parameters.ContainsKey("GameDir")) {
        $invokeParams["GameDir"] = $GameDir
    }

    $global:LASTEXITCODE = 0
    & $t.Script @invokeParams
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed for mod '$($t.Name)' with exit code $LASTEXITCODE"
    }

    $releaseDir = Join-Path $t.Dir "bin\Release"
    $dlls = @(Get-ChildItem -LiteralPath $releaseDir -Filter "*.dll" -File -ErrorAction SilentlyContinue)
    foreach ($dll in $dlls) {
        $Summary += [pscustomobject]@{
            Mod      = $t.Name
            Dll      = $dll.Name
            SizeKB   = [math]::Round($dll.Length / 1KB, 1)
            Modified = $dll.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")
        }
    }
}

Write-Host ""
Write-Host "=== Build Summary ==="
$Summary | Format-Table -AutoSize
