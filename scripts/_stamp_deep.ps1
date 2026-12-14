$managed = "D:\SteamLibrary\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")
$a = [DseCecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed "Assembly-CSharp.dll"))
$dir = "C:\Users\ymd10\Documents\DSHWork\Probably_Stolen\dist"
$lines = New-Object System.Collections.Generic.List[string]

$t = $a.MainModule.Types | Where-Object { $_.Name -eq "InsStampHelper" } | Select-Object -First 1
$lines.Add("=== InsStampHelper methods ===")
foreach ($m in $t.Methods) {
    $ps = ($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", "
    $lines.Add("  " + $m.ReturnType.Name + " " + $m.Name + "(" + $ps + ")")
}
$lines.Add("")
foreach ($name in @("Init", "SetGenuine", "SetCounterfeit", "IsCounterfeit", "IsGenuine", "GetAmount", "GetIssueCount", "Validate")) {
    $m = $t.Methods | Where-Object { $_.Name -eq $name -and $_.HasBody } | Select-Object -First 1
    if (-not $m) { continue }
    $lines.Add("########## InsStampHelper::" + $name)
    foreach ($ins in $m.Body.Instructions) { $lines.Add("  " + $ins) }
    $lines.Add("")
}

$lines.Add("=== ItemFeatureList stamp feature methods ===")
$ifl = $a.MainModule.Types | Where-Object { $_.Name -eq "ItemFeatureList" } | Select-Object -First 1
foreach ($m in $ifl.Methods | Where-Object { $_.Name -match "Stamp" }) {
    $lines.Add("  " + $m.ReturnType.Name + " " + $m.Name + "(" + (($m.Parameters | ForEach-Object { $_.ParameterType.Name + " " + $_.Name }) -join ", ") + ")")
}

$lines.Add("")
$lines.Add("=== references to StampAuthenticity / StampFakeAuthenticity / StampCounterfeit / StampFakeCounterfeit ===")
foreach ($tt in $a.MainModule.Types) {
    $all = @($tt) + @($tt.NestedTypes)
    foreach ($x in $all) {
        foreach ($m in $x.Methods) {
            if (-not $m.HasBody) { continue }
            foreach ($ins in $m.Body.Instructions) {
                $s = $ins.ToString()
                if ($s -match "ItemFeatureList::Stamp(Authenticity|FakeAuthenticity|Counterfeit|FakeCounterfeit)") {
                    $lines.Add("  " + $x.FullName + "::" + $m.Name + "  " + $s)
                }
            }
        }
    }
}

[System.IO.File]::WriteAllLines((Join-Path $dir "il-stamp-deep.txt"), $lines)
Write-Host ("wrote " + $lines.Count + " lines")
