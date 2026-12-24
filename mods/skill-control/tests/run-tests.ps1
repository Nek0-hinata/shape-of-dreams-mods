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
if (-not (Test-Path -LiteralPath $Csc)) {
    throw "Could not find csc.exe."
}
if (-not (Test-Path -LiteralPath $Managed)) {
    throw "Could not find Shape of Dreams managed DLL directory: $Managed"
}

Write-Host "=== [1/3] Localization check & building ShapeOfDreamsSkillControl.dll ==="
if (-not $SkipLocCheck) {
    $LocScript = Join-Path $ModRoot "scripts\check-localization.ps1"
    if (-not (Test-Path -LiteralPath $LocScript)) {
        throw "Localization check script not found: $LocScript"
    }
    $global:LASTEXITCODE = 0
    & powershell -NoProfile -ExecutionPolicy Bypass -File $LocScript
    if ($LASTEXITCODE -ne 0) {
        throw "Localization check failed with exit code $LASTEXITCODE"
    }
} else {
    Write-Host "Skipping check-localization.ps1 (-SkipLocCheck)."
}

$global:LASTEXITCODE = 0
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ModRoot "build.ps1") -GameDir $GameDir
if ($LASTEXITCODE -ne 0) {
    throw "skill-control build failed with exit code $LASTEXITCODE"
}

Write-Host ""
Write-Host "=== [2/3] Compiling and running SkillControlTests on Unity Mono ==="
$ModDll = Join-Path $ModRoot "bin\Release\ShapeOfDreamsSkillControl.dll"
if (-not (Test-Path -LiteralPath $ModDll)) {
    throw "Built mod DLL not found: $ModDll"
}

$TestOutDir = Join-Path $ModRoot "obj\Tests"
New-Item -ItemType Directory -Force -Path $TestOutDir | Out-Null
$TestExe = Join-Path $TestOutDir "ShapeOfDreamsSkillControl.Tests.exe"
$TestSource = Join-Path $PSScriptRoot "SkillControlTests.cs"

Copy-Item -LiteralPath $ModDll -Destination (Join-Path $TestOutDir "ShapeOfDreamsSkillControl.dll") -Force

# Prepare a headless-runtime copy of UnityEngine.CoreModule.dll in obj\Tests so standalone mono.exe
# (without UnityPlayer.dll) can initialize UnityEngine.Object and invoke Time/Debug without missing-icall faults.
Add-Type -Path (Join-Path $Managed "Mono.CecilX.dll")
$shimResolver = New-Object Mono.CecilX.DefaultAssemblyResolver
$shimResolver.AddSearchDirectory($Managed)
$shimParams = New-Object Mono.CecilX.ReaderParameters
$shimParams.AssemblyResolver = $shimResolver
$coreModShim = [Mono.CecilX.ModuleDefinition]::ReadModule((Join-Path $Managed "UnityEngine.CoreModule.dll"), $shimParams)
try {
    function Set-HeadlessBody($mod, [string]$typeName, [string]$methodName, [string]$kind) {
        $t = $mod.Types | Where-Object { $_.FullName -eq $typeName } | Select-Object -First 1
        if ($null -eq $t) { return }
        foreach ($m in @($t.Methods | Where-Object { $_.Name -eq $methodName -and $_.IsInternalCall })) {
            $m.IsInternalCall = $false
            $m.IsManaged = $true
            $body = New-Object Mono.CecilX.Cil.MethodBody($m)
            $il = $body.GetILProcessor()
            if ($kind -eq "int_m1") {
                $il.Append($il.Create([Mono.CecilX.Cil.OpCodes]::Ldc_I4_M1))
            } elseif ($kind -eq "float_0") {
                $il.Append($il.Create([Mono.CecilX.Cil.OpCodes]::Ldc_R4, [single]0.0))
            } elseif ($kind -eq "intptr_0") {
                $il.Append($il.Create([Mono.CecilX.Cil.OpCodes]::Ldc_I4_0))
                $il.Append($il.Create([Mono.CecilX.Cil.OpCodes]::Conv_I))
            }
            $il.Append($il.Create([Mono.CecilX.Cil.OpCodes]::Ret))
            $m.Body = $body
        }
    }
    Set-HeadlessBody $coreModShim "UnityEngine.Object" "GetOffsetOfInstanceIDInCPlusPlusObject" "int_m1"
    Set-HeadlessBody $coreModShim "UnityEngine.Time" "get_time" "float_0"
    Set-HeadlessBody $coreModShim "UnityEngine.Time" "get_unscaledTime" "float_0"
    Set-HeadlessBody $coreModShim "UnityEngine.DebugLogHandler" "Internal_Log_Injected" "void"
    Set-HeadlessBody $coreModShim "UnityEngine.DebugLogHandler" "Internal_LogException_Injected" "void"
    Set-HeadlessBody $coreModShim "UnityEngine.ResourcesAPIInternal" "Load_Injected" "intptr_0"
    Set-HeadlessBody $coreModShim "Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility" "CreateMarker_Injected" "intptr_0"
    Set-HeadlessBody $coreModShim "Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility" "CreateMarker_Unsafe" "intptr_0"
    Set-HeadlessBody $coreModShim "Unity.Profiling.LowLevel.Unsafe.ProfilerUnsafeUtility" "CreateMarker__Unmanaged" "intptr_0"
    $coreModShim.Write((Join-Path $TestOutDir "UnityEngine.CoreModule.dll"))
} finally {
    $coreModShim.Dispose()
}

$global:LASTEXITCODE = 0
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
    /reference:"$Managed\System.IO.Compression.dll" `
    /reference:"$Managed\Dew.Core.dll" `
    /reference:"$Managed\Dew.Contents.dll" `
    /reference:"$Managed\Dew.UI.dll" `
    /reference:"$Managed\0Harmony.dll" `
    /reference:"$Managed\Mirror.dll" `
    /reference:"$Managed\Newtonsoft.Json.dll" `
    /reference:"$Managed\com.rlabrecque.steamworks.net.dll" `
    /reference:"$Managed\Sirenix.Serialization.dll" `
    /reference:"$Managed\UnityEngine.CoreModule.dll" `
    /reference:"$Managed\UnityEngine.InputLegacyModule.dll" `
    /reference:"$Managed\UnityEngine.TextRenderingModule.dll" `
    /reference:"$Managed\UnityEngine.UIModule.dll" `
    /reference:"$Managed\UnityEngine.UI.dll" `
    /reference:"$Managed\Unity.TextMeshPro.dll" `
    /reference:"$ModDll" `
    $TestSource

if ($LASTEXITCODE -ne 0) {
    throw "SkillControlTests compilation failed with exit code $LASTEXITCODE"
}

$MonoCandidates = @(Get-ChildItem -Path "C:\Program Files\Unity\Hub\Editor\*\Editor\Data\MonoBleedingEdge\bin\mono.exe" -ErrorAction SilentlyContinue | Sort-Object FullName)
$MonoExe = $null
if ($MonoCandidates.Count -gt 0) {
    $MonoExe = $MonoCandidates[0].FullName
}
if ([string]::IsNullOrWhiteSpace($MonoExe) -or -not (Test-Path -LiteralPath $MonoExe)) {
    throw "Unity Mono (mono.exe) not found under C:\Program Files\Unity\Hub\Editor\*\Editor\Data\MonoBleedingEdge\bin\mono.exe"
}

Write-Host "Running SkillControlTests on Unity Mono: $MonoExe"
$global:LASTEXITCODE = 0
& $MonoExe $TestExe $Managed
$testExit = $LASTEXITCODE
if ($testExit -ne 0) {
    throw "SkillControlTests failed with exit code $testExit"
}

Write-Host ""
Write-Host "=== [3/3] Compiled-DLL & source contract audit ==="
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

try {
    # 1. AssemblyVersion == 2.0.0.0
    $asmVersion = $cecilMod.Assembly.Name.Version.ToString()
    Assert-Contract ($asmVersion -eq "2.0.0.0") "AssemblyVersion == 2.0.0.0 (got $asmVersion)"

    # 2. Embedded localization resource
    $locRes = $cecilMod.Resources | Where-Object { $_.Name -eq "ShapeOfDreamsSkillControl.Localization.json" } | Select-Object -First 1
    $locBytes = if ($null -ne $locRes -and $locRes -is [Mono.CecilX.EmbeddedResource]) { $locRes.GetResourceData().Length } else { 0 }
    Assert-Contract ($null -ne $locRes -and $locBytes -gt 1024) "Embedded resource ShapeOfDreamsSkillControl.Localization.json present ($locBytes bytes)"

    # 3. Zero forbidden assembly references
    $refNames = @($cecilMod.AssemblyReferences | ForEach-Object { $_.Name })
    Assert-Contract (-not ($refNames -contains "UnityEngine.AssetBundleModule")) "Zero UnityEngine.AssetBundleModule assembly reference"
    Assert-Contract (-not ($refNames -contains "Assembly-CSharp")) "Zero Assembly-CSharp assembly reference"

    # 4. Entrypoint & console commands contract
    $mainType = $cecilMod.Types | Where-Object { $_.FullName -eq "ShapeOfDreamsSkillControl.ShapeOfDreamsSkillControl" } | Select-Object -First 1
    Assert-Contract ($null -ne $mainType -and $mainType.BaseType -ne $null -and $mainType.BaseType.Name -eq "ModBehaviour") "Entrypoint ShapeOfDreamsSkillControl inherits ModBehaviour"
    foreach ($cmd in @("CmdToggleWindow", "CmdResetStats", "CmdSaveConfig")) {
        $m = if ($null -ne $mainType) { $mainType.Methods | Where-Object { $_.Name -eq $cmd -and $_.IsPublic -and -not $_.IsStatic } | Select-Object -First 1 } else { $null }
        Assert-Contract ($null -ne $m) "Public instance console command $cmd"
    }
} finally {
    $cecilMod.Dispose()
}

# 5. Zero TODO-v2-wire-strip in active source
$activeCs = Get-ChildItem -LiteralPath $ModRoot -Recurse -File -Filter "*.cs" | Where-Object {
    $_.FullName -notmatch '\\(ui-project|qa|build-temp|bin|obj|tests|workshop)\\'
}
$todoHits = New-Object System.Collections.Generic.List[string]
foreach ($file in $activeCs) {
    $content = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
    if ($content.IndexOf("TODO-v2-wire-strip", [System.StringComparison]::Ordinal) -ge 0) {
        $todoHits.Add($file.Name)
    }
}
Assert-Contract ($todoHits.Count -eq 0) "Zero TODO-v2-wire-strip markers in source ($($todoHits -join ', '))"

if ($failures.Count -gt 0) {
    throw "Compiled-DLL audit failed with $($failures.Count) failure(s)."
}

Write-Host ""
Write-Host "=== ALL SKILL-CONTROL CHECKS PASSED ==="
