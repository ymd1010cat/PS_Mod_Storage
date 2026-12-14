$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-antitamper2.txt"
$lines = New-Object System.Collections.Generic.List[string]
$t = $a.MainModule.Types | Where-Object { $_.Name -eq "RuinedMachineHelper" } | Select-Object -First 1
foreach ($n in @("IsAntiTamperPowered", "IsAntiTamperArmed", "GetTriggeredAntiTampers", "FireAntiTampers", "SendDisarmSignal", "ExtractAntiTamper", "OnWireCutterUsed", "OnWelderUsed", "OnScrewdriverUsed", "TryTamper")) {
    $m = $t.Methods | Where-Object { $_.Name -eq $n -and $_.HasBody } | Select-Object -First 1
    if (-not $m) { continue }
    $lines.Add("########## " + $n)
    foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
    $lines.Add("")
}

$lines.Add("=== tooltip loc keys and surrounding ldstr in CreateRuinedMachineTooltip ===")
$m = $t.Methods | Where-Object { $_.Name -eq "CreateRuinedMachineTooltip" -and $_.HasBody } | Select-Object -First 1
$n2 = 0
foreach ($ins in $m.Body.Instructions) {
    if ($ins.OpCode.Name -eq "ldstr" -and $ins.Operand -is [string]) { $lines.Add("  " + $ins.Operand) ; $n2++ }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
