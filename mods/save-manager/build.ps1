param(
    [string]$OutDir,
    [string]$GameDir
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Shape of Dreams"
}
$Managed = Join-Path $GameDir "Shape of Dreams_Data\Managed"
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $PSScriptRoot "bin\Release"
} elseif (-not [System.IO.Path]::IsPathRooted($OutDir)) {
    $OutDir = Join-Path $PSScriptRoot $OutDir
}
$OutDll = Join-Path $OutDir "ShapeOfDreamsSaveManager.dll"
$CompileDir = Join-Path $PSScriptRoot "obj\Release"
$CompileDll = Join-Path $CompileDir "ShapeOfDreamsSaveManager.dll"
$CompilePdb = Join-Path $CompileDir "ShapeOfDreamsSaveManager.pdb"
$OutPdb = Join-Path $OutDir "ShapeOfDreamsSaveManager.pdb"

$Sources = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter "*.cs" | Select-Object -ExpandProperty FullName)
foreach ($folder in @("Core", "Capture", "Recovery", "Patches", "UI", "Properties")) {
    $folderPath = Join-Path $PSScriptRoot $folder
    if (Test-Path -LiteralPath $folderPath) {
        $Sources += Get-ChildItem -LiteralPath $folderPath -Recurse -File -Filter "*.cs" | Select-Object -ExpandProperty FullName
    }
}

if (-not (Test-Path -LiteralPath $Csc)) {
    $Csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path -LiteralPath $Csc)) {
    throw "Could not find csc.exe."
}
if (-not (Test-Path -LiteralPath $Managed)) {
    throw "Could not find Shape of Dreams managed DLL directory: $Managed"
}

New-Item -ItemType Directory -Force -Path $OutDir, $CompileDir | Out-Null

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
    /reference:"$Managed\System.IO.Compression.dll" `
    /reference:"$Managed\Assembly-CSharp.dll" `
    /reference:"$Managed\Dew.Core.dll" `
    /reference:"$Managed\Dew.UI.dll" `
    /reference:"$Managed\0Harmony.dll" `
    /reference:"$Managed\Mirror.dll" `
    /reference:"$Managed\Newtonsoft.Json.dll" `
    /reference:"$Managed\Sirenix.Serialization.dll" `
    /reference:"$Managed\UnityEngine.CoreModule.dll" `
    /reference:"$Managed\UnityEngine.UIModule.dll" `
    /reference:"$Managed\UnityEngine.UI.dll" `
    /reference:"$Managed\Unity.TextMeshPro.dll" `
    /reference:"$Managed\UnityEngine.TextRenderingModule.dll" `
    /reference:"$Managed\UnityEngine.InputLegacyModule.dll" `
    /reference:"$Managed\UnityEngine.AudioModule.dll" `
    /reference:"$Managed\UnityEngine.UnityWebRequestModule.dll" `
    /reference:"$Managed\UnityEngine.UnityWebRequestAudioModule.dll" `
    "/resource:$PSScriptRoot\localization\zh-CN.json,Dreamtrace.Localization.zh-CN.json" `
    "/resource:$PSScriptRoot\localization\en-US.json,Dreamtrace.Localization.en-US.json" `
    $Sources

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Copy-Item -LiteralPath $CompileDll -Destination $OutDll -Force
Copy-Item -LiteralPath $CompilePdb -Destination $OutPdb -Force
Write-Host "Built $OutDll"
