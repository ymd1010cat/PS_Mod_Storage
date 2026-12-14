$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-antitamper.txt"
$lines = New-Object System.Collections.Generic.List[string]

$t = $a.MainModule.Types | Where-Object { $_.Name -eq "RuinedMachineHelper" } | Select-Object -First 1
$lines.Add("=== RuinedMachineHelper methods matching tamper/anti/clamp/card ===")
foreach ($m in $t.Methods) {
    if ($m.Name -match "Tamper|Anti|Clamp|Card|Open|Cut|Unscrew|Panel|Wire|Reveal|Seal|Probe|Check") {
        $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
        $lines.Add("  " + $m.ReturnType.Name + " " + $m.Name + "(" + $ps + ")")
    }
}

$lines.Add("")
$lines.Add("=== all instruction refs to ANTI_TAMPER / Tamper / Clamp / CARD_SWIPER ===")
foreach ($tt in $a.MainModule.Types) {
    $all = @($tt) + @($tt.NestedTypes)
    foreach ($x in $all) {
        foreach ($mm in $x.Methods) {
            if (-not $mm.HasBody) { continue }
            $hit = $false
            $instrs = @()
            foreach ($ins in $mm.Body.Instructions) {
                $s = $ins.ToString()
                if ($s -match "ANTI_TAMPER|Tamper|CARD_SWIPER|RUINED_CLAMP|REVERSE_CLAMP") { $hit = $true; $instrs += $s }
            }
            if ($hit) {
                $lines.Add("  " + $x.FullName + "::" + $mm.Name)
                foreach ($s2 in ($instrs | Select-Object -First 8)) { $lines.Add("      " + $s2) }
            }
        }
    }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
