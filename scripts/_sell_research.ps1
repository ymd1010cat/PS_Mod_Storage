$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$dir = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist"
$lines = New-Object System.Collections.Generic.List[string]

$lines.Add("=== Buy/Sell/Price/Purchase methods in key classes ===")
foreach ($tn in @("StoreClient", "StoreClientManager", "EmporiumEntry", "PriceHelper", "SecData", "StoreReputation", "SecData")) {
    $t = $a.MainModule.Types | Where-Object { $_.Name -eq $tn } | Select-Object -First 1
    if (-not $t) { continue }
    $lines.Add("### " + $tn)
    foreach ($m in $t.Methods) {
        if ($m.Name -match "Buy|Sell|Price|Purchase|Pay|Checkout|HandItem|Take|Give|Criminal|Crime|Rep|Faction|Mislabel|Expose") {
            $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
            $lines.Add("  " + $m.ReturnType.Name + " " + $m.Name + "(" + $ps + ")")
        }
    }
}

$lines.Add("")
$lines.Add("=== CommitCrime callers ===")
foreach ($tt in $a.MainModule.Types) {
    $all = @($tt) + @($tt.NestedTypes)
    foreach ($x in $all) {
        foreach ($m in $x.Methods) {
            if (-not $m.HasBody) { continue }
            $ins = $m.Body.Instructions
            for ($i = 0; $i -lt $ins.Count; $i++) {
                if ($ins[$i].ToString() -match "SecData::CommitCrime") {
                    $ctx = @()
                    for ($j = [Math]::Max(0, $i - 3); $j -le [Math]::Min($ins.Count - 1, $i + 1); $j++) { $ctx += $ins[$j].ToString() }
                    $lines.Add("  " + $x.FullName + "::" + $m.Name + "  " + ($ctx -join " | "))
                }
            }
        }
    }
}

$lines.Add("")
$lines.Add("=== SecData::SellMislabeledWater ===")
$sd = $a.MainModule.Types | Where-Object { $_.Name -eq "SecData" } | Select-Object -First 1
$mth = $sd.Methods | Where-Object { $_.Name -eq "SellMislabeledWater" } | Select-Object -First 1
if ($mth) { foreach ($ins in $mth.Body.Instructions) { $lines.Add("  " + $ins) } }

$lines.Add("")
$lines.Add("=== StoreReputation::ModReputation ===")
$sr = $a.MainModule.Types | Where-Object { $_.Name -eq "StoreReputation" } | Select-Object -First 1
$mr = $sr.Methods | Where-Object { $_.Name -eq "ModReputation" } | Select-Object -First 1
if ($mr) { foreach ($ins in $mr.Body.Instructions) { $lines.Add("  " + $ins) } }

[System.IO.File]::WriteAllLines((Join-Path $dir "il-sell-research.txt"), $lines)
Write-Host ("wrote " + $lines.Count + " lines")
