$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$dir = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist"
$lines = New-Object System.Collections.Generic.List[string]

$ifl = $a.MainModule.Types | Where-Object { $_.Name -eq "ItemFeatureList" } | Select-Object -First 1
foreach ($name in @("StampAuthenticity", "StampFakeAuthenticity", "StampCounterfeit", "StampFakeCounterfeit")) {
    $m = $ifl.Methods | Where-Object { $_.Name -eq $name -and $_.HasBody } | Select-Object -First 1
    if (-not $m) { $lines.Add("NOT FOUND " + $name); continue }
    $lines.Add("########## ItemFeatureList::" + $name)
    foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
    $lines.Add("")
}

$lines.Add("=== ItemFeature fields ===")
$if = $a.MainModule.Types | Where-Object { $_.Name -eq "ItemFeature" } | Select-Object -First 1
foreach ($f in $if.Fields) { $lines.Add("  " + $f.FieldType.Name + " " + $f.Name) }

$lines.Add("")
$lines.Add("=== StoreClient fields/methods ===")
$sc = $a.MainModule.Types | Where-Object { $_.Name -eq "StoreClient" } | Select-Object -First 1
foreach ($f in $sc.Fields) { $lines.Add("  FIELD " + $f.FieldType.Name + " " + $f.Name) }
foreach ($m in $sc.Methods) {
    $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
    $lines.Add("  METHOD " + $m.ReturnType.Name + " " + $m.Name + "(" + $ps + ")")
}

$lines.Add("")
$lines.Add("=== playerCash writes ===")
foreach ($tt in $a.MainModule.Types) {
    $all = @($tt) + @($tt.NestedTypes)
    foreach ($x in $all) {
        foreach ($m in $x.Methods) {
            if (-not $m.HasBody) { continue }
            $ins = $m.Body.Instructions
            for ($i = 0; $i -lt $ins.Count; $i++) {
                if ($ins[$i].ToString() -match "PlayerStore::playerCash") {
                    $ctx = @()
                    for ($j = [Math]::Max(0, $i - 4); $j -le [Math]::Min($ins.Count - 1, $i + 4); $j++) { $ctx += $ins[$j].ToString() }
                    $lines.Add("  " + $x.FullName + "::" + $m.Name + "  " + ($ctx -join " | "))
                    break
                }
            }
        }
    }
}

[System.IO.File]::WriteAllLines((Join-Path $dir "il-stamp-sale.txt"), $lines)
Write-Host ("wrote " + $lines.Count + " lines")
