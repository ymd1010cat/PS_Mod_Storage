$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\label-research.txt"
$lines = New-Object System.Collections.Generic.List[string]

$lines.Add("=== types matching Label/Labeler/LabelPrinter ===")
foreach ($t in $a.MainModule.Types) {
    if ($t.Name -match "Label|label") { $lines.Add("  TYPE " + $t.FullName) }
}

$lines.Add("")
$lines.Add("=== literals containing label/Label/label_printer ===")
foreach ($t in $a.MainModule.Types) {
    $all = @($t) + @($t.NestedTypes)
    foreach ($x in $all) {
        foreach ($m in $x.Methods) {
            if (-not $m.HasBody) { continue }
            $lits = @()
            foreach ($ins in $m.Body.Instructions) {
                if ($ins.OpCode.Name -eq "ldstr" -and $ins.Operand -is [string]) { $lits += $ins.Operand }
            }
            $dl = $lits | Where-Object { $_ -match "label|Label|LABEL" }
            if ($dl) { $lines.Add("  " + $x.FullName + "::" + $m.Name + " -> " + (($dl | Select-Object -First 12) -join " | ")) }
        }
    }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
