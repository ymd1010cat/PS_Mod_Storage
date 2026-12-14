$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\stamp-research.txt"
$lines = New-Object System.Collections.Generic.List[string]

$patterns = @(
    "Stamp", "stamp", "Voucher", "voucher", "Ration", "ration",
    "FakeGenuine", "fakeGenuine", "RealCounterfeit", "realCounterfeit", "FakeCounterfeit", "fakeCounterfeit",
    "Crime", "crime", "Illegal", "illegal", "ContrabandValue", "Suspicion", "suspicion",
    "Reputation", "reputation", "Faction", "faction"
)

$lines.Add("=== types matching patterns ===")
foreach ($t in $a.MainModule.Types) {
    foreach ($p in $patterns) {
        if ($t.Name -match $p) { $lines.Add("  TYPE " + $t.FullName + "  (pattern " + $p + ")"); break }
    }
}

$lines.Add("")
$lines.Add("=== fields/methods matching Stamp/Voucher/Ration/Crime/Illegal ===")
foreach ($t in $a.MainModule.Types) {
    $all = @($t) + @($t.NestedTypes)
    foreach ($x in $all) {
        foreach ($f in $x.Fields) {
            if ($f.Name -match "Stamp|Voucher|Ration|Crime|Illegal|Counterfeit|Reputation|Faction") {
                $lines.Add("  FIELD " + $x.FullName + "::" + $f.Name + "  type=" + $f.FieldType.Name + " static=" + $f.IsStatic)
            }
        }
        foreach ($m in $x.Methods) {
            if ($m.Name -match "Stamp|Voucher|Ration|Crime|Illegal|Counterfeit|WrongItem|Mislabel|Expose") {
                $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
                $lines.Add("  METHOD " + $x.FullName + "::" + $m.Name + "(" + $ps + ")")
            }
        }
    }
}

$lines.Add("")
$lines.Add("=== literals matching stamp/voucher/ration/crime/illegal ===")
foreach ($t in $a.MainModule.Types) {
    $all = @($t) + @($t.NestedTypes)
    foreach ($x in $all) {
        foreach ($m in $x.Methods) {
            if (-not $m.HasBody) { continue }
            $lits = @()
            foreach ($ins in $m.Body.Instructions) {
                if ($ins.OpCode.Name -eq "ldstr" -and $ins.Operand -is [string]) { $lits += $ins.Operand }
            }
            $dl = $lits | Where-Object { $_ -match "stamp|Stamp|voucher|Voucher|ration|Ration|crime|Crime|illegal|Illegal" }
            if ($dl) { $lines.Add("  " + $x.FullName + "::" + $m.Name + " -> " + (($dl | Select-Object -First 12) -join " | ")) }
        }
    }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count + " lines -> " + $out)
