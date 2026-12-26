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
                        if ($null -eq $val) {
                            $langMap[[string]$langKey] = $null
                        } else {
                            $langMap[[string]$langKey] = [string]$val
                        }
                    }
                }
                $result[[string]$entryKey] = $langMap
            }
            return ,$result
        } catch {
            if ($null -eq ('System.Text.Json.JsonDocument' -as [type])) {
                throw
            }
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
        return ,$result
    }
}

function Unescape-CSharpString {
    param([AllowEmptyString()][string]$Literal)

    if ([string]::IsNullOrEmpty($Literal) -or $Literal.IndexOf('\') -lt 0) {
        return $Literal
    }

    $sb = New-Object System.Text.StringBuilder ($Literal.Length)
    $len = $Literal.Length
    for ($i = 0; $i -lt $len; $i++) {
        $ch = $Literal[$i]
        if ($ch -ne '\' -or ($i + 1) -ge $len) {
            [void]$sb.Append($ch)
            continue
        }

        $i++
        $esc = [string]$Literal[$i]
        switch -CaseSensitive ($esc) {
            '"'  { [void]$sb.Append('"'); break }
            "'"  { [void]$sb.Append("'"); break }
            '\'  { [void]$sb.Append('\'); break }
            '0'  { [void]$sb.Append([char]0); break }
            'a'  { [void]$sb.Append([char]7); break }
            'b'  { [void]$sb.Append([char]8); break }
            'f'  { [void]$sb.Append([char]12); break }
            'n'  { [void]$sb.Append([char]10); break }
            'r'  { [void]$sb.Append([char]13); break }
            't'  { [void]$sb.Append([char]9); break }
            'v'  { [void]$sb.Append([char]11); break }
            'u'  {
                if (($i + 4) -lt $len) {
                    $hex = $Literal.Substring($i + 1, 4)
                    if ($hex -match '^[0-9a-fA-F]{4}$') {
                        [void]$sb.Append([char]([System.Convert]::ToInt32($hex, 16)))
                        $i += 4
                        break
                    }
                }
                throw "Invalid \u escape sequence in C# string literal: '$Literal'"
            }
            'U'  {
                if (($i + 8) -lt $len) {
                    $hex = $Literal.Substring($i + 1, 8)
                    if ($hex -match '^[0-9a-fA-F]{8}$') {
                        [void]$sb.Append([char]::ConvertFromUtf32([System.Convert]::ToInt32($hex, 16)))
                        $i += 8
                        break
                    }
                }
                throw "Invalid \U escape sequence in C# string literal: '$Literal'"
            }
            'x'  {
                $hexLen = 0
                while ($hexLen -lt 4 -and ($i + 1 + $hexLen) -lt $len) {
                    $hc = $Literal[$i + 1 + $hexLen]
                    if (($hc -ge '0' -and $hc -le '9') -or ($hc -ge 'a' -and $hc -le 'f') -or ($hc -ge 'A' -and $hc -le 'F')) {
                        $hexLen++
                    } else {
                        break
                    }
                }
                if ($hexLen -gt 0) {
                    $hex = $Literal.Substring($i + 1, $hexLen)
                    [void]$sb.Append([char]([System.Convert]::ToInt32($hex, 16)))
                    $i += $hexLen
                    break
                }
                throw "Invalid \x escape sequence in C# string literal: '$Literal'"
            }
            default {
                throw "Unsupported C# escape sequence '\$esc' in string literal: '$Literal'"
            }
        }
    }

    return $sb.ToString()
}

function Get-PlaceholdersSignature {
    param(
        [AllowEmptyString()][string]$Text,
        [regex]$PlaceholderRegex
    )
    if ([string]::IsNullOrEmpty($Text)) {
        return ""
    }
    $scrubbed = $Text -replace '\{\{|\}\}', ''
    return (($PlaceholderRegex.Matches($scrubbed) | ForEach-Object { $_.Value }) | Sort-Object) -join ","
}

$dict = Read-CatalogJson -Path $CatalogPath

$files = Get-ChildItem -Path $ModRoot -Recurse -Filter "*.cs" | Where-Object {
    $_.FullName -notmatch '\\(ui-project|qa|build-temp|bin|obj|tests|workshop)\\'
}

$pattern = [regex]'\b(?:Loc\.)?T\s*\(\s*"((?:\\.|[^"\\])*)"\s*,\s*"((?:\\.|[^"\\])*)"\s*\)'
$sep = [char]0x001f
$phRegex = [regex]'\{[0-9]+(?::[^}]+)?\}'

$seenKeys = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::Ordinal)
$keySourceFile = New-Object 'System.Collections.Generic.Dictionary[string, string]' ([System.StringComparer]::Ordinal)
$keyEnglish = New-Object 'System.Collections.Generic.Dictionary[string, string]' ([System.StringComparer]::Ordinal)

foreach ($f in $files) {
    $txt = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
    foreach ($m in $pattern.Matches($txt)) {
        $zh = Unescape-CSharpString -Literal $m.Groups[1].Value
        $en = Unescape-CSharpString -Literal $m.Groups[2].Value
        $k = "$zh$sep$en"
        if ($seenKeys.Add($k)) {
            $keySourceFile[$k] = $f.Name
            $keyEnglish[$k] = $en
        }
    }
}

$missing = 0
$emptyTranslations = 0
$phMismatch = 0

foreach ($k in ($seenKeys | Sort-Object)) {
    $en = $keyEnglish[$k]
    $srcName = $keySourceFile[$k]
    if (-not $dict.ContainsKey($k)) {
        $displayKey = $k.Replace([string]$sep, " ||| ")
        Write-Host "MISSING KEY: ${srcName}: $displayKey" -ForegroundColor Red
        $missing++
        continue
    }

    $entry = $dict[$k]
    $expected = Get-PlaceholdersSignature -Text $en -PlaceholderRegex $phRegex
    foreach ($lang in $Langs) {
        if (-not $entry.ContainsKey($lang)) {
            Write-Host "MISSING LANG [$lang]: $en" -ForegroundColor Red
            $missing++
            continue
        }
        $val = $entry[$lang]
        if ([string]::IsNullOrWhiteSpace($val)) {
            Write-Host "EMPTY TRANSLATION [$lang]: $en" -ForegroundColor Red
            $emptyTranslations++
            continue
        }
        $got = Get-PlaceholdersSignature -Text $val -PlaceholderRegex $phRegex
        if ($got -ne $expected) {
            Write-Host "PLACEHOLDER MISMATCH [$lang]: expected=($expected) got=($got) in '$val'" -ForegroundColor Red
            $phMismatch++
        }
    }
}

$orphanKeys = New-Object 'System.Collections.Generic.List[string]'
foreach ($catalogKey in ($dict.Keys | Sort-Object)) {
    if (-not $seenKeys.Contains($catalogKey)) {
        [void]$orphanKeys.Add($catalogKey)
        $displayKey = $catalogKey.Replace([string]$sep, " ||| ")
        Write-Host "ORPHAN KEY (unused in .cs): $displayKey" -ForegroundColor Yellow

        $entry = $dict[$catalogKey]
        $parts = $catalogKey.Split($sep)
        $baseline = if ($parts.Length -ge 2) { $parts[1] } elseif ($entry.ContainsKey("en-US")) { $entry["en-US"] } else { "" }
        $expected = Get-PlaceholdersSignature -Text $baseline -PlaceholderRegex $phRegex
        foreach ($lang in $Langs) {
            if (-not $entry.ContainsKey($lang)) {
                Write-Host "MISSING LANG (orphan) [$lang]: $baseline" -ForegroundColor Red
                $missing++
                continue
            }
            $val = $entry[$lang]
            if ([string]::IsNullOrWhiteSpace($val)) {
                Write-Host "EMPTY TRANSLATION (orphan) [$lang]: $baseline" -ForegroundColor Red
                $emptyTranslations++
                continue
            }
            $got = Get-PlaceholdersSignature -Text $val -PlaceholderRegex $phRegex
            if ($got -ne $expected) {
                Write-Host "PLACEHOLDER MISMATCH (orphan) [$lang]: expected=($expected) got=($got) in '$val'" -ForegroundColor Red
                $phMismatch++
            }
        }
    }
}

Write-Host "Checked $($seenKeys.Count) unique Loc.T keys ($($dict.Count) catalog entries) across $($Langs.Count) languages. Missing=$missing, Empty=$emptyTranslations, PlaceholderMismatch=$phMismatch, Orphans=$($orphanKeys.Count)"

if ($missing -gt 0 -or $emptyTranslations -gt 0 -or $phMismatch -gt 0) {
    exit 1
}
if ($StrictOrphans -and $orphanKeys.Count -gt 0) {
    Write-Host "Strict orphan check enabled: failing due to $($orphanKeys.Count) orphan key(s)." -ForegroundColor Red
    exit 1
}
