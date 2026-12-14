$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$dir = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist"
New-Item -ItemType Directory -Force -Path $dir | Out-Null

function DumpMethods($typeName, $methodNames, $fileName) {
    $lines = New-Object System.Collections.Generic.List[string]
    $t = $a.MainModule.Types | Where-Object { $_.Name -eq $typeName } | Select-Object -First 1
    if (-not $t) { $lines.Add("TYPE NOT FOUND " + $typeName) }
    else {
        foreach ($name in $methodNames) {
            $m = $t.Methods | Where-Object { $_.Name -eq $name -and $_.HasBody } | Select-Object -First 1
            if (-not $m) { $lines.Add("METHOD NOT FOUND " + $typeName + "::" + $name); continue }
            $lines.Add("########## " + $typeName + "::" + $name)
            foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
            $lines.Add("")
        }
    }
    [System.IO.File]::WriteAllLines((Join-Path $dir $fileName), $lines)
    Write-Host ("wrote " + $fileName + " (" + $lines.Count + ")")
}

DumpMethods "InsStampHelper" @("SetCounterfeit", ".cctor") "il-stamp-helper.txt"
DumpMethods "MiscItemDirectory" @("FoodStamp", "StampGuide") "il-foodstamp.txt"
DumpMethods "PreBuiltItemHelper" @("CreateStamp", "CreateFakeStamp", "CreateRealStamp", "CreateRandomStamp") "il-prebuilt-stamp.txt"
DumpMethods "MachinePrinter" @("StampPrintMaterials") "il-printer-stamp.txt"
DumpMethods "SecData" @("CommitCrime", ".ctor", ".cctor") "il-secdata-crime.txt"
DumpMethods "VendingMachineHelper" @("TrackMislabelledSale", "SettleMislabelledSales", "SettleMislabelRep", "IsMislabelled") "il-mislabel.txt"
