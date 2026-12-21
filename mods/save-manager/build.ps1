$ErrorActionPreference = "Stop"

$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Shape of Dreams"
$Managed = Join-Path $GameDir "Shape of Dreams_Data\Managed"
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$OutDir = Join-Path $PSScriptRoot "bin\Release"
$OutDll = Join-Path $OutDir "ShapeOfDreamsSaveManager.dll"
$CompileDir = Join-Path $PSScriptRoot "obj\Release"
$CompileDll = Join-Path $CompileDir "ShapeOfDreamsSaveManager.dll"
$CompilePdb = Join-Path $CompileDir "ShapeOfDreamsSaveManager.pdb"
$OutPdb = Join-Path $OutDir "ShapeOfDreamsSaveManager.pdb"

if (-not (Test-Path $Csc)) {
    $Csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}

if (-not (Test-Path $Csc)) {
    throw "Could not find csc.exe. Install Visual Studio Build Tools or .NET SDK."
}

if (-not (Test-Path $Managed)) {
    throw "Could not find Shape of Dreams managed DLL directory: $Managed"
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
New-Item -ItemType Directory -Force -Path $CompileDir | Out-Null

& $Csc `
    /noconfig `
    /nostdlib+ `
    /target:library `
    /optimize+ `
    /debug:pdbonly `
    /pdb:$CompilePdb `
    /codepage:65001 `
    /out:$CompileDll `
    /reference:"$Managed\mscorlib.dll" `
    /reference:"$Managed\netstandard.dll" `
    /reference:"$Managed\System.dll" `
    /reference:"$Managed\System.Core.dll" `
    /reference:"$Managed\Assembly-CSharp.dll" `
    /reference:"$Managed\Dew.Core.dll" `
    /reference:"$Managed\Dew.UI.dll" `
    /reference:"$Managed\0Harmony.dll" `
    /reference:"$Managed\Mirror.dll" `
    /reference:"$Managed\Newtonsoft.Json.dll" `
    /reference:"$Managed\UnityEngine.CoreModule.dll" `
    /reference:"$Managed\UnityEngine.AssetBundleModule.dll" `
    /reference:"$Managed\UnityEngine.AudioModule.dll" `
    /reference:"$Managed\UnityEngine.IMGUIModule.dll" `
    /reference:"$Managed\UnityEngine.UIModule.dll" `
    /reference:"$Managed\UnityEngine.UI.dll" `
    /reference:"$Managed\Unity.TextMeshPro.dll" `
    /reference:"$Managed\UnityEngine.TextRenderingModule.dll" `
    /reference:"$Managed\UnityEngine.InputLegacyModule.dll" `
    "/resource:$PSScriptRoot\localization\catalog.json,Dreamtrace.Localization.json" `
    "$PSScriptRoot\SaveManagerLocalization.cs" `
    "$PSScriptRoot\ShapeOfDreamsSaveManager.cs" `
    "$PSScriptRoot\SaveStorage.cs" `
    "$PSScriptRoot\SnapshotContract.cs" `
    "$PSScriptRoot\TitleContinueRefresh.cs" `
    "$PSScriptRoot\StageAutoSaveTracker.cs" `
    "$PSScriptRoot\StageEntryCheckpoint.cs" `
    "$PSScriptRoot\RestoreBarrier.cs" `
    "$PSScriptRoot\RestoreMode.cs" `
    "$PSScriptRoot\ConnectedSessionHotLoad.cs" `
    "$PSScriptRoot\DirectRestoreActorProtection.cs" `
    "$PSScriptRoot\SafeSessionHotLoadBridge.cs" `
    "$PSScriptRoot\StatusEffectIconGuard.cs" `
    "$PSScriptRoot\SaveManagerRuntimeUI.cs" `
    "$PSScriptRoot\NativeSaveManagerUI.cs"

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Copy-Item -LiteralPath $CompileDll -Destination $OutDll -Force
Copy-Item -LiteralPath $CompilePdb -Destination $OutPdb -Force
Write-Host "Built $OutDll"

