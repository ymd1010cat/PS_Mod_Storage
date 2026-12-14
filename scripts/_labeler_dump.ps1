$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-labeler.txt"
$lines = New-Object System.Collections.Generic.List[string]

foreach ($tn in @("LabelerHelper", "LabelerUIManager", "LabelerElement", "LabelerBlueUIManager", "ToolDirectory")) {
    $t = $a.MainModule.Types | Where-Object { $_.Name -eq $tn } | Select-Object -First 1
    if (-not $t) { continue }
    $lines.Add("########## " + $tn + " FIELDS")
    foreach ($f in $t.Fields) { $lines.Add("  " + $f.FieldType.Name + " " + $f.Name) }
    $lines.Add("########## " + $tn + " METHODS")
    foreach ($m in $t.Methods) {
        $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
        $lines.Add("  " + $m.ReturnType.Name + " " + $m.Name + "(" + $ps + ")")
    }
    $lines.Add("")
}

$lines.Add("=== LabelerHelper method bodies (init/handle/label) ===")
$t2 = $a.MainModule.Types | Where-Object { $_.Name -eq "LabelerHelper" } | Select-Object -First 1
foreach ($m in $t2.Methods) {
    if ($m.HasBody -and $m.Name -match "Init|Handle|Label|Apply|Open|Start|Line") {
        $lines.Add("########## LabelerHelper::" + $m.Name)
        foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
        $lines.Add("")
    }
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
