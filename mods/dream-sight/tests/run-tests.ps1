param(
    [string]$GameDir,
    [switch]$SkipLocCheck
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
if (-not (Test-Path -LiteralPath $Csc)) { throw "Could not find csc.exe." }
if (-not (Test-Path -LiteralPath $Managed)) { throw "Could not find Managed DLLs: $Managed" }

Write-Host "=== [1/3] Localization check & building ShapeOfDreamsDreamSight.dll ==="
if (-not $SkipLocCheck) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ModRoot "scripts\check-localization.ps1") -StrictOrphans
    if ($LASTEXITCODE -ne 0) { throw "Localization check failed." }
}

& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ModRoot "build.ps1") -GameDir $GameDir
if ($LASTEXITCODE -ne 0) { throw "dream-sight build failed." }

Write-Host ""
Write-Host "=== [2/3] Compiling and running DreamSightCoreTests ==="
$ModDll = Join-Path $ModRoot "bin\Release\ShapeOfDreamsDreamSight.dll"
$TestOutDir = Join-Path $ModRoot "obj\Tests"
New-Item -ItemType Directory -Force -Path $TestOutDir | Out-Null
$TestExe = Join-Path $TestOutDir "ShapeOfDreamsDreamSight.Tests.exe"
$CoreSources = @(Get-ChildItem -LiteralPath (Join-Path $ModRoot "Core") -Recurse -File -Filter "*.cs" | Select-Object -ExpandProperty FullName)
$TestSource = Join-Path $PSScriptRoot "DreamSightCoreTests.cs"

& $Csc `
    /noconfig `
    /nostdlib+ `
    /target:exe `
    /optimize+ `
    /codepage:65001 `
    /out:$TestExe `
    /reference:"$Managed\mscorlib.dll" `
    /reference:"$Managed\netstandard.dll" `
    /reference:"$Managed\System.dll" `
    /reference:"$Managed\System.Core.dll" `
    /reference:"$Managed\Newtonsoft.Json.dll" `
    $CoreSources `
    $TestSource

if ($LASTEXITCODE -ne 0) { throw "DreamSightCoreTests compilation failed." }
Copy-Item -LiteralPath (Join-Path $Managed "Newtonsoft.Json.dll") -Destination (Join-Path $TestOutDir "Newtonsoft.Json.dll") -Force

$Mono = Join-Path $GameDir "MonoBleedingEdge\EmbedRuntime\mono.exe"
if (Test-Path -LiteralPath $Mono) {
    & $Mono $TestExe
} else {
    & $TestExe
}
if ($LASTEXITCODE -ne 0) { throw "DreamSightCoreTests failed." }

Write-Host ""
Write-Host "=== [3/3] Mono.CecilX Binary Contract Audit ==="
Add-Type -Path (Join-Path $Managed "Mono.CecilX.dll")
$resolver = New-Object Mono.CecilX.DefaultAssemblyResolver
$resolver.AddSearchDirectory($Managed)
$rp = New-Object Mono.CecilX.ReaderParameters
$rp.AssemblyResolver = $resolver
$asm = [Mono.CecilX.AssemblyDefinition]::ReadAssembly($ModDll, $rp)
try {
    $mod = $asm.MainModule
    $meta = Get-Content -LiteralPath (Join-Path $ModRoot "about\metadata.json") -Raw -Encoding UTF8 | ConvertFrom-Json

    # 1. Version parity
    $expectedVer = "$($meta.modVer).0"
    if ($asm.Name.Version.ToString() -ne $expectedVer) {
        throw "Version mismatch: metadata=$($meta.modVer) vs assembly=$($asm.Name.Version)"
    }

    # 2. Embedded localization resource
    $hasLoc = $mod.Resources | Where-Object { $_.Name -eq "ShapeOfDreamsDreamSight.Localization.json" }
    if ($null -eq $hasLoc) { throw "Missing embedded localization resource!" }

    # 3. Zero AssetBundleModule reference
    $abRef = $mod.AssemblyReferences | Where-Object { $_.Name -like "*AssetBundle*" }
    if ($null -ne $abRef) { throw "Forbidden AssetBundle reference detected: $($abRef.Name)" }

    # 4. Entrypoint inherits ModBehaviour & console command methods exist
    $entry = $mod.GetType("ShapeOfDreamsDreamSight.ShapeOfDreamsDreamSight")
    if ($null -eq $entry -or $entry.BaseType.Name -ne "ModBehaviour") {
        throw "Entrypoint must inherit ModBehaviour."
    }
    foreach ($cmdMethod in @("CmdToggleWindow","CmdCyclePreset","CmdPerfDiagnostics","CmdSaveConfig")) {
        $m = $entry.Methods | Where-Object { $_.Name -eq $cmdMethod -and $_.IsPublic -and -not $_.IsStatic }
        if ($null -eq $m) { throw "Missing public instance console command method: $cmdMethod" }
    }

    # 5. IL audit: zero Harmony.PatchAll, zero isAlteringGameplay=true, zero server mutation calls
    $forbiddenCalls = @("HarmonyLib.Harmony::PatchAll", "Mirror.NetworkServer::Destroy", "Actor::CustomDestroyRoutine", "Actor::DealDamage", "Actor::DoHeal", "Actor::GiveShield")
    foreach ($t in $mod.Types) {
        foreach ($m in $t.Methods) {
            if (-not $m.HasBody) { continue }
            $insts = $m.Body.Instructions
            for ($i = 0; $i -lt $insts.Count; $i++) {
                $op = $insts[$i]
                if ($null -ne $op.Operand) {
                    $opStr = $op.Operand.ToString()
                    foreach ($forb in $forbiddenCalls) {
                        if ($opStr.Contains($forb)) {
                            throw "Forbidden IL reference '$forb' found in $($t.FullName)::$($m.Name)"
                        }
                    }
                    # Guarantee isAlteringGameplay is NEVER set to true (ldc.i4.1 before stfld isAlteringGameplay)
                    if ($opStr.Contains("::isAlteringGameplay") -and $op.OpCode.Name -eq "stfld") {
                        if ($i -gt 0 -and $insts[$i - 1].OpCode.Name -ne "ldc.i4.0") {
                            throw "Pure-Client violation: isAlteringGameplay assigned non-false in $($t.FullName)::$($m.Name)"
                        }
                    }
                }
            }
        }
    }

    Write-Host "Mono.CecilX contract audit PASSED (Pure-Client isAlteringGameplay=false, 0 AssetBundles, 0 PatchAll, 0 server mutations)."
} finally {
    $asm.Dispose()
}
