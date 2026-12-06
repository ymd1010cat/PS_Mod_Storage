param(
    [string]$GameDir = $env:PS_GAME_DIR,
    [string]$Configuration = "Release",
    [switch]$SkipBuild,
    [switch]$OmitDescription
)
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$modRoot = Join-Path $root "mods\commissary-mixed-pay"
$docsDir = Join-Path $root "docs\workshop-commissary"
$distRoot = Join-Path $root "dist\workshop-commissary"
$content = Join-Path $distRoot "content"
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Read-Utf8([string]$path) {
    $s = Get-Content -LiteralPath $path -Encoding UTF8 -Raw
    if ($null -eq $s) { return '' }
    # also strip a UTF-8 BOM: Windows PowerShell Set-Content -Encoding utf8 writes one
    return $s.Trim().TrimStart([char]0xFEFF).Trim()
}

# version from manifest
[xml]$manifest = Get-Content (Join-Path $modRoot "manifest.xml") -Encoding UTF8
$modId = $manifest.Manifest.ID
$version = $manifest.Manifest.ModVersion
$dllName = ($manifest.Manifest.Assemblies.Assembly | Select-Object -First 1)
Write-Host "packaging $modId v$version ($dllName)" -ForegroundColor Cyan

if (-not $SkipBuild) {
    if ([string]::IsNullOrWhiteSpace($GameDir)) {
        $GameDir = "D:\SteamLibrary\steamapps\common\Probably Stolen"
        Write-Host "PS_GAME_DIR / -GameDir not set; falling back to: $GameDir" -ForegroundColor Yellow
    }
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "build_commissary_mod.ps1") -GameDir $GameDir -Configuration $Configuration -SkipDeploy
    if ($LASTEXITCODE -ne 0) { throw "build failed ($LASTEXITCODE)" }
}

$dll = Join-Path $modRoot "bin\$Configuration\$dllName"
if (-not (Test-Path $dll)) { throw "DLL not found: $dll (run without -SkipBuild)" }
Write-Host ("DLL: {0} ({1} bytes)" -f $dll, (Get-Item $dll).Length)

# ---- stage workshop content ----
if (Test-Path $content) { Remove-Item $content -Recurse -Force }
New-Item -ItemType Directory -Force -Path $content | Out-Null
Copy-Item $dll $content
Copy-Item (Join-Path $modRoot "manifest.xml") $content
# README is NOT shipped to the workshop depot (descriptions live on the page).
Copy-Item (Join-Path $modRoot "Localization") (Join-Path $content "Localization") -Recurse

# ---- descriptions / listing text (all non-ASCII lives in these files) ----
$zh = Read-Utf8 (Join-Path $docsDir "description_zh.txt")
$zhHant = Read-Utf8 (Join-Path $docsDir "description_zh_hant.txt")
$en = Read-Utf8 (Join-Path $docsDir "description_en.txt")
$title = Read-Utf8 (Join-Path $docsDir "title.txt")
$changenote = Read-Utf8 (Join-Path $docsDir "changenote_zh.txt")

# PublishedFileId survives repackaging; 0 = create a new workshop item.
$idFile = Join-Path $docsDir "publishedfileid.txt"
$publishedId = if (Test-Path $idFile) { Read-Utf8 $idFile } else { "0" }
$visFile = Join-Path $docsDir "visibility.txt"
$visibility = if (Test-Path $visFile) { Read-Utf8 $visFile } else { "2" }
if (-not ($visibility -match '^[0-3]$')) { throw "visibility.txt must be 0..3" }
if (-not ($publishedId -match '^\d+$')) { throw "publishedfileid.txt must contain digits only" }

New-Item -ItemType Directory -Force -Path $distRoot | Out-Null
Copy-Item (Join-Path $docsDir "description_zh.txt") $distRoot -Force
Copy-Item (Join-Path $docsDir "description_zh_hant.txt") $distRoot -Force
Copy-Item (Join-Path $docsDir "description_en.txt") $distRoot -Force
$sep = "------------------------------------------------------------"
$allDesc = "[ZH]" + "`r`n`r`n" + $zh + "`r`n`r`n" + $sep + "`r`n`r`n[ZH-HANT]" + "`r`n`r`n" + $zhHant + "`r`n`r`n" + $sep + "`r`n`r`n[EN]" + "`r`n`r`n" + $en + "`r`n"
[System.IO.File]::WriteAllText((Join-Path $distRoot "description_all.txt"), $allDesc, $utf8NoBom)
$legacy = Join-Path $distRoot "description_bilingual.txt"
if (Test-Path $legacy) { Remove-Item $legacy -Force }

# ---- workshop_item.vdf ----
# Steam KeyValues has no \" escape: a double quote inside the description ends the value
# and the remainder is parsed as keys (CKeyValuesSystem assertion + broken workshop page).
foreach ($part in @($zh, $zhHant, $en)) {
    if ($part.Contains('"')) { throw "Description text must not contain ASCII double quotes (use corner brackets)." }
}
$descEscaped = $allDesc.Replace('\', '\\')
$vdfLines = @(
    '"workshopitem"'
    '{'
    "`t`"appid`"`t`t`"4348910`""
    "`t`"publishedfileid`"`t`t`"$publishedId`""
    "`t`"contentfolder`"`t`t`"$($content.Replace('\','\\'))`""
    "`t`"previewfile`"`t`t`"$((Join-Path $distRoot 'preview.png').Replace('\','\\'))`""
    "`t`"visibility`"`t`t`"$visibility`""
    "`t`"title`"`t`t`"$title`""
)
if (-not $OmitDescription) { $vdfLines += "`t`"description`"`t`t`"$descEscaped`"" }
$vdfLines += "`t`"changenote`"`t`t`"$changenote`""
$vdfLines += '}'
$vdf = ($vdfLines -join "`r`n") + "`r`n"
[System.IO.File]::WriteAllText((Join-Path $distRoot "workshop_item.vdf"), $vdf, $utf8NoBom)

# ---- manual install zip (root folder = mod id; Windows separators, same as the existing release) ----
$pkgDir = Join-Path $root ".tmp\pkg"
if (Test-Path $pkgDir) { Remove-Item $pkgDir -Recurse -Force }
$stage = Join-Path $pkgDir $modId
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item (Join-Path $content "*") $stage -Recurse -Force
# ...but the manual-install zip keeps README/CHANGELOG for end users.
Copy-Item (Join-Path $modRoot "README.md") $stage -Force
Copy-Item (Join-Path $modRoot "CHANGELOG.md") $stage -Force
$zip = Join-Path $root "dist\$($modId)-$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($pkgDir, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Write-Host ("zip: {0} ({1} bytes)" -f $zip, (Get-Item $zip).Length)

if (-not (Test-Path (Join-Path $distRoot "preview.png"))) {
    Write-Host "WARN: preview.png missing. Run: python scripts\make_commissary_cover.py" -ForegroundColor Yellow
}

Write-Host "== dist ==" -ForegroundColor Cyan
Get-ChildItem (Join-Path $root "dist") -File | Select-Object Name, Length | Format-Table -AutoSize
Get-ChildItem $distRoot -File | Select-Object Name, Length | Format-Table -AutoSize
Write-Host "OK: packaged" -ForegroundColor Green
