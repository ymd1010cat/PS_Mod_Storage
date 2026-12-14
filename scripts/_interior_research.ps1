$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\interior-research.txt"
$lines = New-Object System.Collections.Generic.List[string]

$lines.Add("=== types matching Interior/Dismantle/Disassemble/Breakdown/Repair/Scrap/Salvage ===")
foreach ($t in $a.MainModule.Types) {
    if ($t.Name -match "Interior|Dismantle|Disassemble|Breakdown|Repair|Scrap|Salvage|Maintenance|Overhaul") { $lines.Add("  TYPE " + $t.FullName) }
}

$lines.Add("")
$lines.Add("=== methods matching Dismantle/Disassemble/Repair/Remove/Scrap/Salvage ===")
foreach ($t in $a.MainModule.Types) {
    $all = @($t) + @($t.NestedTypes)
    foreach ($x in $all) {
        foreach ($m in $x.Methods) {
            if ($m.Name -match "Dismantle|Disassemble|Breakdown|Repair|Scrap|Salvage|Overhaul|InternalPart|MachinePart") {
                $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
                $lines.Add("  " + $x.FullName + "::" + $m.Name + "(" + $ps + ")")
            }
        }
    }
}

$lines.Add("")
$lines.Add("=== literals containing 拆除/拆解/内部/Dismantle/Disassemble/Interior ===")
foreach ($t in $a.MainModule.Types) {
    $all = @($t) + @($t.NestedTypes)
    foreach ($x in $all) {
        foreach ($m in $x.Methods) {
            if (-not $m.HasBody) { continue }
            $lits = @()
            foreach ($ins in $m.Body.Instructions) {
                if ($ins.OpCode.Name -eq "ldstr" -and $ins.Operand -is [string]) { $lits += $ins.Operand }
            }
            $dl = $lits | Where-Object { $_ -match "拆除|拆解|内部|dismantle|Dismantle|disassembl|Disassembl|interior|Interior" }
            if ($dl) { $lines.Add("  " + $x.FullName + "::" + $m.Name + " -> " + (($dl | Select-Object -First 10) -join " | ")) }
        }
    }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
