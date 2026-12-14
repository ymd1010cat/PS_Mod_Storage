$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-ruined.txt"
$lines = New-Object System.Collections.Generic.List[string]
$t = $a.MainModule.Types | Where-Object { $_.Name -eq "RuinedMachineHelper" } | Select-Object -First 1
$lines.Add("=== RuinedMachineHelper fields ===")
foreach ($f in $t.Fields) { $lines.Add("  " + $f.FieldType.Name + " " + $f.Name + " static=" + $f.IsStatic + " const=" + $f.Constant) }
foreach ($n in @("CanDismantleWith", "GetDismantleYield", "CreateRuinedMachineTooltip", "RequestDismantle", "Dismantle")) {
    $ms = $t.Methods | Where-Object { $_.Name -eq $n -and $_.HasBody }
    foreach ($m in $ms) {
        $lines.Add("########## " + $n + " (" + $m.Parameters.Count + " params)")
        foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
    }
}
[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
