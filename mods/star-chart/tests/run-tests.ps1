param(
    [string]$GameDir
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Shape of Dreams"
}
$Managed = Join-Path $GameDir "Shape of Dreams_Data\Managed"
$ModRoot = Split-Path -Parent $PSScriptRoot
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $Csc)) {
    $Csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path -LiteralPath $Csc)) {
    throw "Could not find csc.exe."
}
if (-not (Test-Path -LiteralPath $Managed)) {
    throw "Could not find Shape of Dreams managed DLL directory: $Managed"
}

Write-Host "=== [1/4] Validating 13-language localization catalog ==="
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ModRoot "scripts\check-localization.ps1") -StrictOrphans
if ($LASTEXITCODE -ne 0) {
    throw "Localization check failed with exit code $LASTEXITCODE"
}

Write-Host "=== [2/4] Building ShapeOfDreamsStarChart.dll ==="
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ModRoot "build.ps1") -GameDir $GameDir
if ($LASTEXITCODE -ne 0) {
    throw "star-chart build failed with exit code $LASTEXITCODE"
}

Write-Host "=== [3/4] Compiling and running pure-C# Core unit tests ==="
$TestOutDir = Join-Path $ModRoot "obj\Tests"
New-Item -ItemType Directory -Force -Path $TestOutDir | Out-Null
$TestExe = Join-Path $TestOutDir "StarChartCoreTests.exe"
$CoreSources = @(Get-ChildItem -LiteralPath (Join-Path $ModRoot "Core") -File -Filter "*.cs" | Select-Object -ExpandProperty FullName)
$TestSource = Join-Path $PSScriptRoot "StarChartCoreTests.cs"
$AllTestSources = @($CoreSources) + @($TestSource)

Copy-Item -LiteralPath (Join-Path $Managed "Newtonsoft.Json.dll") -Destination (Join-Path $TestOutDir "Newtonsoft.Json.dll") -Force

$NetStandardRef = Join-Path (Split-Path -Parent $Csc) "netstandard.dll"
if (-not (Test-Path -LiteralPath $NetStandardRef)) {
    $NetStandardRef = Join-Path $Managed "netstandard.dll"
}

& $Csc `
    /noconfig `
    /target:exe `
    /optimize+ `
    /codepage:65001 `
    /out:$TestExe `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.IO.Compression.dll `
    /reference:"$NetStandardRef" `
    /reference:"$Managed\Newtonsoft.Json.dll" `
    $AllTestSources

if ($LASTEXITCODE -ne 0) {
    throw "Core test compilation failed with exit code $LASTEXITCODE"
}

$MonoExe = "C:\Program Files\Unity\Hub\Editor\6000.0.58f2\Editor\Data\MonoBleedingEdge\bin\mono.exe"
if (-not (Test-Path -LiteralPath $MonoExe)) {
    $FoundMono = Get-ChildItem -Path "C:\Program Files\Unity\Hub\Editor" -Filter "mono.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
    if ($FoundMono) { $MonoExe = $FoundMono }
}
if (Test-Path -LiteralPath $MonoExe) {
    Write-Host "Running Core tests on Unity Mono: $MonoExe"
    & $MonoExe $TestExe
} else {
    Write-Host "Unity Mono not found; running Core tests on .NET CLR"
    & $TestExe
}
if ($LASTEXITCODE -ne 0) {
    throw "Core unit tests failed with exit code $LASTEXITCODE"
}

Write-Host "=== [4/4] Compiled-DLL Mono.CecilX contract audit ==="
$ModDll = Join-Path $ModRoot "bin\Release\ShapeOfDreamsStarChart.dll"
Add-Type -Path (Join-Path $Managed "Mono.CecilX.dll")
$cecilMod = [Mono.CecilX.ModuleDefinition]::ReadModule($ModDll)

$failures = New-Object System.Collections.Generic.List[string]
function Assert-Contract([bool]$ok, [string]$message) {
    if ($ok) {
        Write-Host "OK: $message"
    } else {
        Write-Host "FAIL: $message"
        $failures.Add($message)
    }
}

# 1. Zero AssetBundleModule reference
$hasAssetBundle = $false
foreach ($asmRef in $cecilMod.AssemblyReferences) {
    if ($asmRef.Name -like "*AssetBundle*") { $hasAssetBundle = $true }
}
Assert-Contract (-not $hasAssetBundle) "Zero UnityEngine.AssetBundleModule reference"

# 2. Embedded 13-language catalog resource
$hasLocResource = $false
foreach ($res in $cecilMod.Resources) {
    if ($res.Name -eq "ShapeOfDreamsStarChart.Localization.json") { $hasLocResource = $true }
}
Assert-Contract $hasLocResource "Embedded ShapeOfDreamsStarChart.Localization.json present"

# 3. ModBehaviour entrypoint & public console command methods
$entryType = $cecilMod.GetType("ShapeOfDreamsStarChart.ShapeOfDreamsStarChart")
Assert-Contract ($null -ne $entryType -and $entryType.BaseType.Name -eq "ModBehaviour") "ShapeOfDreamsStarChart inherits ModBehaviour"

foreach ($cmdMethod in @("CmdToggleHub","CmdToggleOverlay","CmdExportCode","CmdExportCard","CmdImportCode","CmdListPresets","CmdUndoApply","CmdSaveAll")) {
    $found = $false
    if ($null -ne $entryType) {
        foreach ($m in $entryType.Methods) {
            if ($m.Name -eq $cmdMethod -and $m.IsPublic -and (-not $m.IsStatic)) { $found = $true }
        }
    }
    Assert-Contract $found "Public instance console command method: $cmdMethod"
}

# 4. Version parity with metadata.json
$meta = Get-Content -LiteralPath (Join-Path $ModRoot "about\metadata.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$fileVer = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($ModDll).FileVersion
Assert-Contract ($fileVer.StartsWith($meta.modVer)) "DLL FileVersion ($fileVer) matches metadata.json modVer ($($meta.modVer))"

# 5. Source contract audit: isAlteringGameplay = false, zero PatchAll, zero View subclassing
$activeFiles = @(Get-ChildItem -LiteralPath $ModRoot -Recurse -File -Filter "*.cs" | Where-Object { $_.FullName -notlike "*\tests\*" -and $_.FullName -notlike "*\obj\*" })
$allSrc = ($activeFiles | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 }) -join "`n"
Assert-Contract ($allSrc -match "isAlteringGameplay\s*=\s*false") "Explicit isAlteringGameplay = false present"
Assert-Contract ($allSrc -notmatch "isAlteringGameplay\s*=\s*true") "No isAlteringGameplay = true anywhere"
Assert-Contract ($allSrc -notmatch "PatchAll\s*\(") "Zero harmony.PatchAll() calls"
Assert-Contract ($allSrc -notmatch ":\s*View\b") "Zero native View subclassing"

$cecilMod.Dispose()

if ($failures.Count -gt 0) {
    throw "Contract audit failed with $($failures.Count) violation(s)."
}

Write-Host "ALL STARCHART TESTS AND CONTRACT AUDITS PASSED!"
