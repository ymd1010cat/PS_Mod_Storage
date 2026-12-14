$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$lines = New-Object System.Collections.Generic.List[string]
$t = $a.MainModule.Types | Where-Object { $_.Name -eq "MachinePrinter" } | Select-Object -First 1
$lines.Add("=== MachinePrinter fields ===")
foreach ($f in $t.Fields) { $lines.Add("  " + $f.FieldType.Name + " " + $f.Name + " static=" + $f.IsStatic) }
$lines.Add("=== MachinePrinter methods ===")
foreach ($m in $t.Methods) {
    $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
    $lines.Add("  " + $m.ReturnType.Name + " " + $m.Name + "(" + $ps + ")")
}
$lines.Add("=== MachinePrinter literals (stamp/print/recipe) ===")
foreach ($m in $t.Methods) {
    if (-not $m.HasBody) { continue }
    foreach ($ins in $m.Body.Instructions) {
        if ($ins.OpCode.Name -eq "ldstr" -and $ins.Operand -is [string]) {
            $v = $ins.Operand
            if ($v -match "stamp|Stamp|print|Print|recipe|Recipe|label|Label") { $lines.Add("  " + $m.Name + " -> " + $v) }
        }
    }
}
[System.IO.File]::WriteAllLines("C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-printer-members.txt", $lines)
Write-Host ("wrote " + $lines.Count)
