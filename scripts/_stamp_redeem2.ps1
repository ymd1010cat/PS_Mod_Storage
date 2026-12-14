$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-stamp-redeem2.txt"
$lines = New-Object System.Collections.Generic.List[string]

$nested = $a.MainModule.Types | Where-Object { $_.Name -eq "CommissaryData/<>c" } | Select-Object -First 1
if (-not $nested) {
    $cd = $a.MainModule.Types | Where-Object { $_.Name -eq "CommissaryData" } | Select-Object -First 1
    $nested = $cd.NestedTypes | Where-Object { $_.Name -like "*<>c*" } | Select-Object -First 1
}
if ($nested) {
    $m = $nested.Methods | Where-Object { $_.Name -like "*RedeemAllStampInInventory*" } | Select-Object -First 1
    if ($m) {
        $lines.Add("########## CommissaryData lambda " + $m.Name)
        foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
    } else { $lines.Add("lambda not found; nested methods: " + (($nested.Methods | ForEach-Object { $_.Name }) -join ", ")) }
} else { $lines.Add("CommissaryData/<>c not found") }

$lines.Add("")
$st = $a.MainModule.Types | Where-Object { $_.Name -eq "StampUI" } | Select-Object -First 1
$m2 = $st.Methods | Where-Object { $_.Name -eq "OnInit" } | Select-Object -First 1
if ($m2) {
    $lines.Add("########## StampUI::OnInit")
    foreach ($ins in $m2.Body.Instructions) { $lines.Add("  " + $ins) }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
