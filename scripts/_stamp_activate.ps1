$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\il-stamp-activate.txt"
$lines = New-Object System.Collections.Generic.List[string]

$c = $a.MainModule.Types | Where-Object { $_.Name -eq "MiscItemDirectory/<>c" } | Select-Object -First 1
foreach ($m in $c.Methods) {
    if ($m.Name -like "*FoodStamp*" -or $m.Name -like "*StampGuide*") {
        $lines.Add("########## " + $m.Name)
        if ($m.HasBody) { foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) } }
        $lines.Add("")
    }
}

$gi = $a.MainModule.Types | Where-Object { $_.Name -eq "GameItem" } | Select-Object -First 1
$lines.Add("=== GameItem.ActivateSlotItem methods ===")
foreach ($m in $gi.Methods | Where-Object { $_.Name -match "ActivateSlotItem" }) {
    $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
    $lines.Add("  " + $m.ReturnType.Name + " " + $m.Name + "(" + $ps + ") public=" + $m.IsPublic)
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
