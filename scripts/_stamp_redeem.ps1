$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-stamp-redeem.txt"
$lines = New-Object System.Collections.Generic.List[string]

$cd = $a.MainModule.Types | Where-Object { $_.Name -eq "CommissaryData" } | Select-Object -First 1
$m = $cd.Methods | Where-Object { $_.Name -eq "RedeemAllStampInInventory" } | Select-Object -First 1
if ($m) {
    $lines.Add("########## CommissaryData::RedeemAllStampInInventory")
    foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
}

$lines.Add("")
$lines.Add("=== methods referencing InsStampHelper / STAMP_ / StampUI ===")
foreach ($tt in $a.MainModule.Types) {
    $all = @($tt) + @($tt.NestedTypes)
    foreach ($x in $all) {
        foreach ($mm in $x.Methods) {
            if (-not $mm.HasBody) { continue }
            foreach ($ins in $mm.Body.Instructions) {
                $s = $ins.ToString()
                if ($s -match "InsStampHelper::|STAMP_" ) {
                    $lines.Add("  " + $x.FullName + "::" + $mm.Name + "  " + $s)
                    break
                }
            }
        }
    }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
