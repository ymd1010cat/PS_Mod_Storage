$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$out = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist\api-check.txt"
$lines = New-Object System.Collections.Generic.List[string]

function FieldInfo($typeName, $fieldName) {
    $t = $a.MainModule.Types | Where-Object { $_.Name -eq $typeName } | Select-Object -First 1
    $f = $t.Fields | Where-Object { $_.Name -eq $fieldName } | Select-Object -First 1
    if ($f) { $lines.Add("FIELD $typeName::$fieldName type=" + $f.FieldType.Name + " public=" + $f.IsPublic + " static=" + $f.IsStatic + " constant=" + $f.Constant) }
    else { $lines.Add("FIELD $typeName::$fieldName NOT FOUND") }
}
function MethodInfo2($typeName, $methodName, $paramCount) {
    $t = $a.MainModule.Types | Where-Object { $_.Name -eq $typeName } | Select-Object -First 1
    foreach ($m in $t.Methods) {
        if ($m.Name -eq $methodName -and ($paramCount -lt 0 -or $m.Parameters.Count -eq $paramCount)) {
            $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
            $lines.Add("METHOD $typeName::$methodName($ps) public=" + $m.IsPublic + " static=" + $m.IsStatic + " returns=" + $m.ReturnType.Name)
        }
    }
}

FieldInfo "StoreClient" "clientFaction"
FieldInfo "StoreClient" "reputationPenalty"
FieldInfo "StoreClient" "reportDegradesFaction"
FieldInfo "MachinePrinter" "PRINTER_TAG"
FieldInfo "MachinePrinter" "PRINTER_MATERIAL_TAG"
FieldInfo "GameItem" "itemFeatures"
FieldInfo "GameItem" "unitValue"
FieldInfo "InsStampHelper" "STAMP_AMOUNT"
MethodInfo2 "InsStampHelper" "SetGenuine" 2
MethodInfo2 "InsStampHelper" "SetCounterfeit" 2
MethodInfo2 "ItemFeatureList" "StampFakeAuthenticity" 0
MethodInfo2 "GameItem" "AddItemFeature" 1
MethodInfo2 "GameItem" "RemoveItemFeature" 1
MethodInfo2 "PlayerStore" "FindAllItem" -1
MethodInfo2 "PlayerStore" "SellItem" -1
MethodInfo2 "StoreClient" "OnItemBought" 2
MethodInfo2 "StoreReputation" "ModReputation" 3
MethodInfo2 "StoreReputation" "IsFactionValid" 1
MethodInfo2 "StoreReputation" "GetFactionNameByID" 1
MethodInfo2 "SecData" "CommitCrime" 2

$lines.Add("")
$lines.Add("=== StoreReputation.ModReputation(String,Int32,Boolean) IL ===")
$sr = $a.MainModule.Types | Where-Object { $_.Name -eq "StoreReputation" } | Select-Object -First 1
$m = $sr.Methods | Where-Object { $_.Name -eq "ModReputation" -and $_.Parameters.Count -eq 3 } | Select-Object -First 1
if ($m) { foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) } }

$lines.Add("")
$lines.Add("=== PlayerStore.FindAllItem methods ===")
$ps = $a.MainModule.Types | Where-Object { $_.Name -eq "PlayerStore" } | Select-Object -First 1
foreach ($m2 in $ps.Methods | Where-Object { $_.Name -match "FindAllItem|FindAll" }) {
    $ps2 = ($m2.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
    $lines.Add("  " + $m2.ReturnType.Name + " " + $m2.Name + "(" + $ps2 + ") static=" + $m2.IsStatic + " public=" + $m2.IsPublic)
}

[System.IO.File]::WriteAllLines($out, $lines)
Write-Host ("wrote " + $lines.Count)
