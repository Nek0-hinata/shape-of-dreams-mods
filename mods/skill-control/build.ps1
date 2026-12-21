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
$OutDll = Join-Path $OutDir "ShapeOfDreamsSkillControl.dll"
$Sources = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter "*.cs" | Select-Object -ExpandProperty FullName)
foreach ($sourceFolder in @('Telemetry','Analytics','Prediction','Network','UI','SkillControl','Diagnostics','Properties')) {
    $folderPath = Join-Path $PSScriptRoot $sourceFolder
    if (Test-Path $folderPath) {
        $Sources += Get-ChildItem -LiteralPath $folderPath -Recurse -File -Filter "*.cs" | Select-Object -ExpandProperty FullName
    }
}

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
Remove-Item -LiteralPath (Join-Path $OutDir "ShapeOfDreamsSkillControl.pdb") -ErrorAction SilentlyContinue

$CatalogPath = Join-Path $PSScriptRoot "localization\catalog.json"
$ResourceArgs = @()
if (Test-Path -LiteralPath $CatalogPath) {
    $ResourceArgs += "/resource:$CatalogPath,ShapeOfDreamsSkillControl.Localization.json"
}

& $Csc `
    /noconfig `
    /nostdlib+ `
    /target:library `
    /optimize+ `
    /debug- `
    /codepage:65001 `
    /out:$OutDll `
    $ResourceArgs `
    /reference:"$Managed\mscorlib.dll" `
    /reference:"$Managed\netstandard.dll" `
    /reference:"$Managed\System.dll" `
    /reference:"$Managed\System.Core.dll" `
    /reference:"$Managed\System.IO.Compression.dll" `
    /reference:"$Managed\Assembly-CSharp.dll" `
    /reference:"$Managed\Dew.Core.dll" `
    /reference:"$Managed\Dew.Contents.dll" `
    /reference:"$Managed\Dew.UI.dll" `
    /reference:"$Managed\0Harmony.dll" `
    /reference:"$Managed\Mirror.dll" `
    /reference:"$Managed\Newtonsoft.Json.dll" `
    /reference:"$Managed\com.rlabrecque.steamworks.net.dll" `
    /reference:"$Managed\Sirenix.Serialization.dll" `
    /reference:"$Managed\UnityEngine.CoreModule.dll" `
    /reference:"$Managed\UnityEngine.AssetBundleModule.dll" `
    /reference:"$Managed\UnityEngine.InputLegacyModule.dll" `
    /reference:"$Managed\UnityEngine.TextRenderingModule.dll" `
    /reference:"$Managed\UnityEngine.UIModule.dll" `
    /reference:"$Managed\UnityEngine.UI.dll" `
    /reference:"$Managed\Unity.TextMeshPro.dll" `
    $Sources

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host "Built $OutDll"
