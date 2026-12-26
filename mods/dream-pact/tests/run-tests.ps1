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

Write-Host "=== [1/3] Building ShapeOfDreamsDreamPact.dll & Checking 13-Language Localization ==="
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ModRoot "scripts\check-localization.ps1") -StrictOrphans
if ($LASTEXITCODE -ne 0) {
    throw "Localization check failed with exit code $LASTEXITCODE"
}

& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ModRoot "build.ps1") -GameDir $GameDir
if ($LASTEXITCODE -ne 0) {
    throw "dream-pact build failed with exit code $LASTEXITCODE"
}

Write-Host "=== [2/3] Compiling and running pure-C# Core tests ==="
$TestOutDir = Join-Path $ModRoot "obj\Tests"
New-Item -ItemType Directory -Force -Path $TestOutDir | Out-Null
$TestExe = Join-Path $TestOutDir "DreamPactCoreTests.exe"
$CoreSources = @(Get-ChildItem -LiteralPath (Join-Path $ModRoot "Core") -File -Filter "*.cs" | Select-Object -ExpandProperty FullName)
$TestSource = Join-Path $PSScriptRoot "DreamPactCoreTests.cs"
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

Write-Host "=== [3/3] Compiled-DLL reflection and Mono.CecilX contract audit ==="
$ModDll = Join-Path $ModRoot "bin\Release\ShapeOfDreamsDreamPact.dll"
Add-Type -Path (Join-Path $Managed "Mono.CecilX.dll")
$cecilMod = [Mono.CecilX.ModuleDefinition]::ReadModule($ModDll)
$cecilCore = [Mono.CecilX.ModuleDefinition]::ReadModule((Join-Path $Managed "Dew.Core.dll"))
$cecilUi = [Mono.CecilX.ModuleDefinition]::ReadModule((Join-Path $Managed "Dew.UI.dll"))

$failures = New-Object System.Collections.Generic.List[string]
function Assert-Contract([bool]$ok, [string]$message) {
    if ($ok) {
        Write-Host "OK: $message"
    } else {
        Write-Host "FAIL: $message"
        $failures.Add($message)
    }
}

$meta = Get-Content -LiteralPath (Join-Path $ModRoot "about\metadata.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$fvi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($ModDll)
Assert-Contract ($fvi.FileVersion -eq ($meta.modVer + ".0")) "AssemblyFileVersion ($($fvi.FileVersion)) matches metadata.json modVer ($($meta.modVer))"

$hasAssetBundleRef = $false
foreach ($ar in $cecilMod.AssemblyReferences) {
    if ($ar.Name -like "*AssetBundle*") { $hasAssetBundleRef = $true }
}
Assert-Contract (-not $hasAssetBundleRef) "Zero UnityEngine.AssetBundleModule reference"

$hasEmbeddedLoc = $false
foreach ($res in $cecilMod.Resources) {
    if ($res.Name -eq "ShapeOfDreamsDreamPact.Localization.json") { $hasEmbeddedLoc = $true }
}
Assert-Contract $hasEmbeddedLoc "Embedded resource ShapeOfDreamsDreamPact.Localization.json present"

$entryType = $cecilMod.GetType("ShapeOfDreamsDreamPact.ShapeOfDreamsDreamPact")
Assert-Contract ($null -ne $entryType -and $entryType.BaseType.Name -eq "ModBehaviour") "Entrypoint inherits ModBehaviour"

$cmdNames = @("CmdToggleWindow", "CmdStatus", "CmdAudit", "CmdSave")
foreach ($cn in $cmdNames) {
    $m = $entryType.Methods | Where-Object { $_.Name -eq $cn -and $_.IsPublic -and (-not $_.IsStatic) } | Select-Object -First 1
    Assert-Contract ($null -ne $m) "Console command method $cn is public instance method"
}

$allSrc = Get-ChildItem -LiteralPath $ModRoot -Recurse -File -Filter "*.cs" | Where-Object { $_.FullName -notlike "*\tests\*" }
$usesPatchAll = $false
foreach ($f in $allSrc) {
    $lines = Get-Content -LiteralPath $f.FullName -Encoding UTF8
    foreach ($line in $lines) {
        $trim = $line.Trim()
        if ($trim.StartsWith("//")) { continue }
        if ($trim -match '\.PatchAll\s*\(') { $usesPatchAll = $true }
    }
}
Assert-Contract (-not $usesPatchAll) "Never calls harmony.PatchAll() in production source"

$descBytes = (Get-Item -LiteralPath (Join-Path $ModRoot "about\description.txt")).Length
Assert-Contract ($descBytes -lt 8000) "about/description.txt ($descBytes bytes) < 8,000 byte Steam limit"

# Verify critical Dew.Core / Dew.UI Harmony targets exist
Assert-Contract ($null -ne $cecilCore.GetType("DewPlayer")) "Dew.Core.DewPlayer present"
Assert-Contract ($null -ne $cecilCore.GetType("HeroSkill")) "Dew.Core.HeroSkill present"
Assert-Contract ($null -ne $cecilCore.GetType("ZoneManager")) "Dew.Core.ZoneManager present"
Assert-Contract ($null -ne $cecilUi.GetType("UI_InGame_SkillButton_EditSkill")) "Dew.UI.UI_InGame_SkillButton_EditSkill present"
Assert-Contract ($null -ne $cecilUi.GetType("UI_InGame_GemSlot_EditSkill")) "Dew.UI.UI_InGame_GemSlot_EditSkill present"
Assert-Contract ($null -ne $cecilUi.GetType("UI_Title_CreateLobbyView")) "Dew.UI.UI_Title_CreateLobbyView present"
Assert-Contract ($null -ne $cecilUi.GetType("UI_Title_FindLobby_LobbyItem")) "Dew.UI.UI_Title_FindLobby_LobbyItem present"

if ($failures.Count -gt 0) {
    throw "Contract audit failed with $($failures.Count) failure(s)."
}

Write-Host "ALL DreamPact TESTS & CONTRACT AUDITS PASSED!"
