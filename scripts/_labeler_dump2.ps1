$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-labeler2.txt"
$lines = New-Object System.Collections.Generic.List[string]

$t = $a.MainModule.Types | Where-Object { $_.Name -eq "LabelerHelper" } | Select-Object -First 1
foreach ($n in @("OnTargetItem", "CanEditLabel", "IsEditableLabelFeature", "GetEditableLabelCount")) {
    $m = $t.Methods | Where-Object { $_.Name -eq $n -and $_.HasBody } | Select-Object -First 1
    if (-not $m) { continue }
    $lines.Add("########## LabelerHelper::" + $n)
    foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
    $lines.Add("")
}

$u = $a.MainModule.Types | Where-Object { $_.Name -eq "LabelerUIManager" } | Select-Object -First 1
$m2 = $u.Methods | Where-Object { $_.Name -eq "OpenUI" -and $_.HasBody } | Select-Object -First 1
if ($m2) {
    $lines.Add("########## LabelerUIManager::OpenUI")
    foreach ($ins in $m2.Body.Instructions) { $lines.Add("  " + $ins) }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
