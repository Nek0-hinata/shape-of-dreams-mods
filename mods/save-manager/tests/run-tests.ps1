param(
    [string]$GameDir
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Shape of Dreams"
}
$Managed = Join-Path $GameDir "Shape of Dreams_Data\Managed"
$ModRoot = Split-Path -Parent $PSScriptRoot
$RepoRoot = Split-Path -Parent (Split-Path -Parent $ModRoot)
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

Write-Host "=== [1/3] Building ShapeOfDreamsSaveManager.dll ==="
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ModRoot "build.ps1") -GameDir $GameDir
if ($LASTEXITCODE -ne 0) {
    throw "save-manager build failed with exit code $LASTEXITCODE"
}

Write-Host "=== [2/3] Compiling and running pure-C# Core tests ==="
$TestOutDir = Join-Path $ModRoot "obj\Tests"
New-Item -ItemType Directory -Force -Path $TestOutDir | Out-Null
$TestExe = Join-Path $TestOutDir "DreamtraceCoreTests.exe"
$CoreSources = @(Get-ChildItem -LiteralPath (Join-Path $ModRoot "Core") -File -Filter "*.cs" | Select-Object -ExpandProperty FullName)
$TestSource = Join-Path $PSScriptRoot "DreamtraceCoreTests.cs"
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
    "/resource:$ModRoot\localization\zh-CN.json,Dreamtrace.Localization.zh-CN.json" `
    "/resource:$ModRoot\localization\en-US.json,Dreamtrace.Localization.en-US.json" `
    $AllTestSources

if ($LASTEXITCODE -ne 0) {
    throw "Core test compilation failed with exit code $LASTEXITCODE"
}

$FixturePath = Join-Path $RepoRoot "build-temp\room-restore-20261011\official-entry.json"
$MonoExe = "C:\Program Files\Unity\Hub\Editor\6000.0.58f2\Editor\Data\MonoBleedingEdge\bin\mono.exe"
if (-not (Test-Path -LiteralPath $MonoExe)) {
    $FoundMono = Get-ChildItem -Path "C:\Program Files\Unity\Hub\Editor" -Filter "mono.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
    if ($FoundMono) { $MonoExe = $FoundMono }
}
if (Test-Path -LiteralPath $MonoExe) {
    Write-Host "Running Core tests on Unity Mono: $MonoExe"
    & $MonoExe $TestExe $FixturePath
} else {
    Write-Host "Unity Mono not found; running Core tests on .NET CLR"
    & $TestExe $FixturePath
}
if ($LASTEXITCODE -ne 0) {
    throw "Core unit tests failed with exit code $LASTEXITCODE"
}

Write-Host "=== [3/3] Compiled-DLL reflection and patch contract audit ==="
$ModDll = Join-Path $ModRoot "bin\Release\ShapeOfDreamsSaveManager.dll"
$script:ResolveDir = $Managed
$script:ModDir = Split-Path -Parent $ModDll
[System.AppDomain]::CurrentDomain.add_AssemblyResolve({
    param($sender, $args)
    $simple = ($args.Name -split ',')[0] + ".dll"
    foreach ($dir in @($script:ModDir, $script:ResolveDir)) {
        $candidate = Join-Path $dir $simple
        if (Test-Path -LiteralPath $candidate) {
            return [System.Reflection.Assembly]::LoadFrom($candidate)
        }
    }
    return $null
})

$modAsm = [System.Reflection.Assembly]::LoadFrom($ModDll)
$dewCore = [System.Reflection.Assembly]::LoadFrom((Join-Path $Managed "Dew.Core.dll"))
Add-Type -Path (Join-Path $Managed "Mono.CecilX.dll")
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

# 1. Legacy root cleanup check
$rootCs = @(Get-ChildItem -LiteralPath $ModRoot -File -Filter "*.cs" | Select-Object -ExpandProperty Name)
Assert-Contract ($rootCs.Count -eq 1 -and $rootCs[0] -eq "ShapeOfDreamsSaveManager.cs") "Root contains only ShapeOfDreamsSaveManager.cs (found: $($rootCs -join ', '))"

# 2. Forbidden legacy/hack patterns in active source (ignoring // comment lines)
$activeFiles = @(Get-ChildItem -LiteralPath $ModRoot -File -Filter "*.cs")
foreach ($sub in @("Core", "Capture", "Recovery", "Patches", "UI")) {
    $subDir = Join-Path $ModRoot $sub
    if (Test-Path -LiteralPath $subDir) {
        $activeFiles += Get-ChildItem -LiteralPath $subDir -Recurse -File -Filter "*.cs"
    }
}
$forbiddenPatterns = @(
    "SafeSessionHotLoadBridge",
    "<StartGame>b__29_0",
    "harmony.PatchAll(",
    "UserCode_",
    "isDestroyedOnRoomChange",
    "UI_InGame_StatusEffectIcons",
    "LegacySlotImporter",
    "ProtocolBarrier"
)
$forbiddenHits = New-Object System.Collections.Generic.List[string]
foreach ($file in $activeFiles) {
    $lines = Get-Content -LiteralPath $file.FullName
    foreach ($line in $lines) {
        if ($line.TrimStart().StartsWith("//", [System.StringComparison]::Ordinal)) { continue }
        foreach ($pat in $forbiddenPatterns) {
            if ($line.Contains($pat)) {
                $forbiddenHits.Add("$($file.Name):$pat")
            }
        }
        # Session recovery itself must remain pure native without ChatManager protocol hacks.
        if (($file.Name -eq "SessionRecoveryService.cs" -or $file.Name -eq "RecoveryPatches.cs") -and $line.Contains("ChatManager")) {
            $forbiddenHits.Add("$($file.Name):ChatManager")
        }
    }
}
Assert-Contract ($forbiddenHits.Count -eq 0) "Zero forbidden legacy/hack references in active source ($($forbiddenHits -join '; '))"

# 3. Embedded localization resources
$resNames = @($modAsm.GetManifestResourceNames())
Assert-Contract ($resNames -contains "Dreamtrace.Localization.zh-CN.json") "Embedded resource Dreamtrace.Localization.zh-CN.json"
Assert-Contract ($resNames -contains "Dreamtrace.Localization.en-US.json") "Embedded resource Dreamtrace.Localization.en-US.json"

# 4. Entrypoint & public console commands
$mainType = $modAsm.GetType("ShapeOfDreamsSaveManager.ShapeOfDreamsSaveManager", $true)
$modBase = $dewCore.GetType("ModBehaviour", $true)
Assert-Contract ($modBase.IsAssignableFrom($mainType)) "ShapeOfDreamsSaveManager inherits ModBehaviour"
foreach ($cmd in @("CmdSave", "CmdSaveNamed", "CmdLoadLatest", "CmdList", "CmdAutoSave", "CmdExportLatest")) {
    $m = $mainType.GetMethod($cmd, [System.Reflection.BindingFlags]"Instance,Public")
    Assert-Contract ($null -ne $m) "Public console command method $cmd"
}

# 5. All 4 PatchHost capability targets & native runtime APIs via Mono.CecilX
function Check-CecilMethod($cecilMod, [string]$typeName, [string]$methodName, [int]$expectedCount) {
    $t = $cecilMod.Types | Where-Object { $_.FullName -eq $typeName } | Select-Object -First 1
    if ($null -eq $t) {
        Assert-Contract $false "Type $typeName exists"
        return
    }
    $matches = @($t.Methods | Where-Object { $_.Name -eq $methodName })
    Assert-Contract ($matches.Count -eq $expectedCount) "Method $typeName.$methodName count == $expectedCount (got $($matches.Count))"
}

# cap.stagecheckpoint
Check-CecilMethod $cecilCore "GameManager" "SaveContinueData" 1
Check-CecilMethod $cecilCore "ZoneManager" "InvokeOnRoomLoaded" 1
Check-CecilMethod $cecilCore "GameManager" "OnStart" 1

# cap.sessionrecovery
Check-CecilMethod $cecilCore "DewNetworkManager" "Start" 1
Check-CecilMethod $cecilCore "DewPersistence" "ApplyGameData" 1
Check-CecilMethod $cecilCore "GameManager" "SaveContinueDataMidRun" 1

# cap.menuintegration
Check-CecilMethod $cecilUi "UI_Common_MenuView" "Start" 1
Check-CecilMethod $cecilUi "UI_Title_TitleView" "Start" 1

# cap.wiperecovery & native chat co-op voting APIs
Check-CecilMethod $cecilCore "GameManager" "CheckGameOver" 1
Check-CecilMethod $cecilCore "ChatManager" "BroadcastMessage" 1
Check-CecilMethod $cecilCore "ChatManager" "CmdSendChatMessage" 1
$chatType = $cecilCore.Types | Where-Object { $_.FullName -eq "ChatManager" } | Select-Object -First 1
$chatEvtField = $null
if ($null -ne $chatType) {
    $chatEvtField = $chatType.Fields | Where-Object { $_.Name -eq "ClientEvent_OnMessageReceived" } | Select-Object -First 1
}
Assert-Contract ($null -ne $chatEvtField) "Field ChatManager.ClientEvent_OnMessageReceived exists"

$cecilMod = [Mono.CecilX.ModuleDefinition]::ReadModule($ModDll)
$patchHostDef = $cecilMod.Types | Where-Object { $_.FullName -eq "ShapeOfDreamsSaveManager.Patches.PatchHost" } | Select-Object -First 1
$patchHostCtorDef = $null
if ($null -ne $patchHostDef) {
    $patchHostCtorDef = $patchHostDef.Methods | Where-Object { $_.Name -eq ".ctor" } | Select-Object -First 1
}
$capKeys = @()
if ($null -ne $patchHostCtorDef -and $patchHostCtorDef.HasBody) {
    foreach ($ins in $patchHostCtorDef.Body.Instructions) {
        if ($ins.OpCode.Name -eq "ldstr" -and $ins.Operand -is [string] -and $ins.Operand.StartsWith("cap.")) {
            $capKeys += $ins.Operand
        }
    }
}
Assert-Contract ($capKeys.Count -eq 4 -and ($capKeys -contains "cap.wiperecovery")) "PatchHost registers 4 isolated capabilities including cap.wiperecovery (got: $($capKeys -join ', '))"
$wipePatchType = $modAsm.GetType("ShapeOfDreamsSaveManager.Recovery.WipeGameOverGuardPatch", $false)
Assert-Contract ($null -ne $wipePatchType) "Patch class WipeGameOverGuardPatch exists in compiled DLL"

# Native recovery runtime APIs
Check-CecilMethod $cecilCore "DewNetworkManager" "RestartSession" 1
Check-CecilMethod $cecilCore "GameSettingsManager" "Lobby_UpdateCanJoinAndGameStarted" 1
Check-CecilMethod $cecilCore "TransitionManager" "PlayGame" 1
$dpType = $cecilCore.Types | Where-Object { $_.FullName -eq "DewPersistence" } | Select-Object -First 1
$gdType = $dpType.NestedTypes | Where-Object { $_.Name -eq "GameData" } | Select-Object -First 1
$gmpCount = @($gdType.Methods | Where-Object { $_.Name -eq "GetMaxPlayers" }).Count
Assert-Contract ($gmpCount -eq 1) "Method DewPersistence/GameData.GetMaxPlayers count == 1 (got $gmpCount)"

if ($failures.Count -gt 0) {
    throw "Contract audit failed with $($failures.Count) failure(s)."
}

Write-Host "=== ALL SAVE-MANAGER CHECKS PASSED ==="
