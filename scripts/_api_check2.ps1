$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$lines = New-Object System.Collections.Generic.List[string]
function F($t, $n) {
    $tt = $a.MainModule.Types | Where-Object { $_.Name -eq $t } | Select-Object -First 1
    $f = $tt.Fields | Where-Object { $_.Name -eq $n } | Select-Object -First 1
    if ($f) { $lines.Add("FIELD $t::$n type=" + $f.FieldType.Name + " public=" + $f.IsPublic + " static=" + $f.IsStatic) } else { $lines.Add("FIELD $t::$n NOT FOUND") }
}
function M($t, $n, $pc) {
    $tt = $a.MainModule.Types | Where-Object { $_.Name -eq $t } | Select-Object -First 1
    foreach ($m in $tt.Methods) {
        if ($m.Name -eq $n -and $m.Parameters.Count -eq $pc) {
            $lines.Add("METHOD $t::$n public=" + $m.IsPublic + " static=" + $m.IsStatic + " returns=" + $m.ReturnType.Name + " public=" + $m.IsPublic)
        }
    }
}
F "PlayerStore" "secData"
F "GameItem" "identifier"
F "GameItem" "itemFeatures"
F "GameItem" "parentInventory"
M "GameItem" "FindAllChildItems" 0
M "GameItem" "IsTag" 1
M "GameItem" "GetTagReadonly" 1
M "GameItem" "ModifyTag" 3
M "GameItem" "AddItemFeature" 1
M "GameItem" "RemoveItemFeature" 1
M "RNG" "Roll" 1
M "StoreClient" "OnItemBought" 2
[System.IO.File]::WriteAllLines("C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\api-check2.txt", $lines)
Write-Host ("wrote " + $lines.Count)
