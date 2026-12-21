$ErrorActionPreference = "Stop"

$ModRoot = Split-Path -Parent $PSScriptRoot
$CatalogPath = Join-Path $ModRoot "localization\catalog.json"
$Langs = @("en-US","zh-CN","zh-TW","ja-JP","ko-KR","ru-RU","de-DE","fr-FR","es-MX","it-IT","pt-BR","pl-PL","tr-TR")

if (-not (Test-Path -LiteralPath $CatalogPath)) {
    throw "Catalog not found: $CatalogPath"
}

Add-Type -AssemblyName System.Web.Extensions
$serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$serializer.MaxJsonLength = 67108864
$raw = [System.IO.File]::ReadAllText($CatalogPath, [System.Text.Encoding]::UTF8)
$catalog = $serializer.DeserializeObject($raw)
$dict = New-Object 'System.Collections.Generic.Dictionary[string, object]' ([System.StringComparer]::Ordinal)
foreach ($entryKey in $catalog.Keys) {
    $dict[$entryKey] = $catalog[$entryKey]
}

$files = Get-ChildItem -Path $ModRoot -Recurse -Filter "*.cs" | Where-Object { $_.FullName -notmatch '\\(ui-project|qa|build-temp|bin|obj)\\' }
$pattern = [regex]'\b(?:Loc\.)?T\s*\(\s*"((?:\\.|[^"\\])*)"\s*,\s*"((?:\\.|[^"\\])*)"\s*\)'
$sep = [char]0x001f
$missing = 0
$phMismatch = 0
$seenKeys = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::Ordinal)
$phRegex = [regex]'\{[0-9]+(?::[^}]+)?\}'

foreach ($f in $files) {
    $txt = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
    foreach ($m in $pattern.Matches($txt)) {
        $zh = [System.Text.RegularExpressions.Regex]::Unescape($m.Groups[1].Value)
        $en = [System.Text.RegularExpressions.Regex]::Unescape($m.Groups[2].Value)
        $k = "$zh$sep$en"
        [void]$seenKeys.Add($k)
        if (-not $dict.ContainsKey($k)) {
            Write-Host "MISSING KEY: $($f.Name): $zh ||| $en" -ForegroundColor Red
            $missing++
            continue
        }
        $entry = $dict[$k]
        $expected = (($phRegex.Matches($en) | ForEach-Object { $_.Value }) | Sort-Object) -join ","
        foreach ($lang in $Langs) {
            if (-not $entry.ContainsKey($lang) -or [string]::IsNullOrEmpty([string]$entry[$lang])) {
                Write-Host "MISSING LANG [$lang]: $en" -ForegroundColor Red
                $missing++
                continue
            }
            $val = [string]$entry[$lang]
            $got = (($phRegex.Matches($val) | ForEach-Object { $_.Value }) | Sort-Object) -join ","
            if ($got -ne $expected) {
                Write-Host "PLACEHOLDER MISMATCH [$lang]: expected=($expected) got=($got) in '$val'" -ForegroundColor Red
                $phMismatch++
            }
        }
    }
}

Write-Host "Checked $($seenKeys.Count) unique Loc.T keys across $($Langs.Count) languages. Missing=$missing, PlaceholderMismatch=$phMismatch"
if ($missing -gt 0 -or $phMismatch -gt 0) {
    exit 1
}
