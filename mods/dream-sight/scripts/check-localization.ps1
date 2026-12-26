param(
    [switch]$StrictOrphans
)

$ErrorActionPreference = "Stop"

$ModRoot = Split-Path -Parent $PSScriptRoot
$CatalogPath = Join-Path $ModRoot "localization\catalog.json"
$Langs = @("en-US","zh-CN","zh-TW","ja-JP","ko-KR","ru-RU","de-DE","fr-FR","es-MX","it-IT","pt-BR","pl-PL","tr-TR")

if (-not (Test-Path -LiteralPath $CatalogPath)) {
    throw "Catalog not found: $CatalogPath"
}

function Read-CatalogJson {
    param([Parameter(Mandatory = $true)][string]$Path)

    $raw = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    $result = New-Object 'System.Collections.Generic.Dictionary[string, System.Collections.Generic.Dictionary[string, string]]' ([System.StringComparer]::Ordinal)

    $useSystemTextJson = ($PSVersionTable.PSEdition -eq "Core")
    if (-not $useSystemTextJson) {
        try {
            Add-Type -AssemblyName System.Web.Extensions -ErrorAction Stop
            $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
            $serializer.MaxJsonLength = 67108864
            $parsed = $serializer.DeserializeObject($raw)
            if ($null -eq $parsed -or -not ($parsed -is [System.Collections.IDictionary])) {
                throw "Catalog JSON root must be an object."
            }
            foreach ($entryKey in $parsed.Keys) {
                $langMap = New-Object 'System.Collections.Generic.Dictionary[string, string]' ([System.StringComparer]::Ordinal)
                $entryVal = $parsed[$entryKey]
                if ($entryVal -is [System.Collections.IDictionary]) {
                    foreach ($langKey in $entryVal.Keys) {
                        $val = $entryVal[$langKey]
                        $langMap[[string]$langKey] = if ($null -eq $val) { $null } else { [string]$val }
                    }
                }
                $result[[string]$entryKey] = $langMap
            }
            return ,$result
        } catch {
            if ($null -eq ('System.Text.Json.JsonDocument' -as [type])) { throw }
            $useSystemTextJson = $true
        }
    }

    if ($useSystemTextJson) {
        if ($null -eq ('System.Text.Json.JsonDocument' -as [type])) {
            Add-Type -AssemblyName System.Text.Json -ErrorAction Stop
        }
        $doc = [System.Text.Json.JsonDocument]::Parse($raw)
        try {
            if ($doc.RootElement.ValueKind -ne [System.Text.Json.JsonValueKind]::Object) {
                throw "Catalog JSON root must be an object."
            }
            foreach ($prop in $doc.RootElement.EnumerateObject()) {
                $langMap = New-Object 'System.Collections.Generic.Dictionary[string, string]' ([System.StringComparer]::Ordinal)
                if ($prop.Value.ValueKind -eq [System.Text.Json.JsonValueKind]::Object) {
                    foreach ($langProp in $prop.Value.EnumerateObject()) {
                        if ($langProp.Value.ValueKind -eq [System.Text.Json.JsonValueKind]::Null) {
                            $langMap[$langProp.Name] = $null
                        } elseif ($langProp.Value.ValueKind -eq [System.Text.Json.JsonValueKind]::String) {
                            $langMap[$langProp.Name] = $langProp.Value.GetString()
                        } else {
                            $langMap[$langProp.Name] = $langProp.Value.ToString()
                        }
                    }
                }
                $result[$prop.Name] = $langMap
            }
        } finally {
            $doc.Dispose()
        }
    }
    return ,$result
}

function Unescape-CSharpString {
    param([string]$Lit)
    if ($null -eq $Lit -or -not $Lit.Contains('\')) { return $Lit }
    return [System.Text.RegularExpressions.Regex]::Unescape($Lit)
}

function Get-PlaceholderSignature {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return "" }
    $scrubbed = $Text.Replace("{{", "").Replace("}}", "")
    $matches = [regex]::Matches($scrubbed, '\{[0-9]+(?::[^}]+)?\}')
    $list = @()
    foreach ($m in $matches) { $list += $m.Value }
    return ($list | Sort-Object) -join ","
}

$catalog = Read-CatalogJson -Path $CatalogPath
$sep = [string][char]0x1F
$locRegex = [regex]'\b(?:Loc\.)?T\s*\(\s*"((?:\\.|[^"\\])*)"\s*,\s*"((?:\\.|[^"\\])*)"\s*\)'
$skipDirs = @("ui-project","qa","build-temp","bin","obj","tests","workshop",".git")

$seen = New-Object 'System.Collections.Generic.Dictionary[string, string]' ([System.StringComparer]::Ordinal)
$csFiles = Get-ChildItem -LiteralPath $ModRoot -Recurse -File -Filter "*.cs"
foreach ($f in $csFiles) {
    $rel = $f.FullName.Substring($ModRoot.Length).TrimStart('\','/')
    $parts = $rel -split '[\\/]'
    $skip = $false
    for ($i = 0; $i -lt $parts.Length - 1; $i++) {
        if ($skipDirs -contains $parts[$i]) { $skip = $true; break }
    }
    if ($skip) { continue }
    $txt = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
    foreach ($m in $locRegex.Matches($txt)) {
        $zh = Unescape-CSharpString $m.Groups[1].Value
        $en = Unescape-CSharpString $m.Groups[2].Value
        $k = $zh + $sep + $en
        if (-not $seen.ContainsKey($k)) { $seen[$k] = $en }
    }
}

$missing = 0; $empty = 0; $phMismatch = 0; $orphans = 0
foreach ($kv in $seen.GetEnumerator()) {
    $k = $kv.Key; $en = $kv.Value
    if (-not $catalog.ContainsKey($k)) {
        Write-Host "MISSING KEY: $($k.Replace($sep, ' ||| '))"
        $missing++
        continue
    }
    $entry = $catalog[$k]
    $expected = Get-PlaceholderSignature $en
    foreach ($lang in $Langs) {
        if (-not $entry.ContainsKey($lang)) {
            Write-Host "MISSING LANG [$lang]: $en"
            $missing++
            continue
        }
        $val = $entry[$lang]
        if ([string]::IsNullOrWhiteSpace($val)) {
            Write-Host "EMPTY TRANSLATION [$lang]: $en"
            $empty++
            continue
        }
        $got = Get-PlaceholderSignature $val
        if ($got -ne $expected) {
            Write-Host "PLACEHOLDER MISMATCH [$lang]: expected=($expected) got=($got) in '$val'"
            $phMismatch++
        }
    }
}

foreach ($k in $catalog.Keys) {
    if (-not $seen.ContainsKey($k)) {
        $orphans++
        Write-Host "ORPHAN KEY: $($k.Replace($sep, ' ||| '))"
    }
}

Write-Host "Checked $($seen.Count) unique Loc.T keys ($($catalog.Count) catalog entries) across $($Langs.Count) languages. Missing=$missing, Empty=$empty, PlaceholderMismatch=$phMismatch, Orphans=$orphans"
if ($missing -gt 0 -or $empty -gt 0 -or $phMismatch -gt 0 -or ($StrictOrphans -and $orphans -gt 0)) {
    exit 1
}
