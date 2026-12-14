# 只读静态扫描：列出创意工坊模组中使用了“受限 API”（reflection-external 等）的项。
# 不做任何绕过/注入；仅生成报告，供决定向作者反馈或寻找公开 API 替代方案。
param(
    [string]$WorkshopRoot = "D:\SteamLibrary\steamapps\workshop\content\4348910",
    [string]$GameDir = "D:\SteamLibrary\steamapps\common\Probably Stolen",
    [string]$OutFile = "dist/workshop-api-scan.txt"
)

$ErrorActionPreference = "Stop"
$managed = Join-Path $GameDir "Probably Stolen_Data\Managed"
Add-Type -Path (Join-Path $managed "DseCecil.dll")

$patterns = @(
    @("Assembly.GetType(计算名)", "System.Reflection.Assembly::GetType"),
    @("Type.GetType(string)", "System.Type::GetType(System.String"),
    @("Type.GetMethod", "System.Type::GetMethod"),
    @("Type.GetField", "System.Type::GetField"),
    @("Type.GetProperty", "System.Type::GetProperty"),
    @("Type.GetMethods/GetNestedTypes", "System.Type::GetMethods"),
    @("MethodBase.Invoke", "System.Reflection.MethodBase::Invoke"),
    @("AccessTools.Method", "HarmonyLib.AccessTools::Method"),
    @("Harmony.Patch", "HarmonyLib.Harmony::Patch"),
    @("Activator.CreateInstance", "System.Activator::CreateInstance"),
    @("AppDomain.GetAssemblies", "System.AppDomain::GetAssemblies")
)

$rows = New-Object System.Collections.Generic.List[object]
$detail = New-Object System.Collections.Generic.List[string]

Get-ChildItem $WorkshopRoot -Directory | ForEach-Object {
    $dir = $_
    $manifestPath = Join-Path $dir.FullName "manifest.xml"
    if (-not (Test-Path $manifestPath)) { return }
    try { [xml]$m = Get-Content $manifestPath -Raw } catch { return }
    $id = $m.Manifest.ID
    if ([string]::IsNullOrEmpty($id)) { return }
    $caps = @()
    if ($m.Manifest.Capabilities -and $m.Manifest.Capabilities.Capability) {
        $caps = @($m.Manifest.Capabilities.Capability)
    }

    $hits = @()
    $scannedDlls = @()
    foreach ($dll in Get-ChildItem $dir.FullName -Filter *.dll -File) {
        $scannedDlls += $dll.Name
        try { $asm = [DseCecil.AssemblyDefinition]::ReadAssembly($dll.FullName) } catch { continue }
        foreach ($t in $asm.MainModule.Types) {
            $all = @($t) + @($t.NestedTypes)
            foreach ($x in $all) {
                foreach ($method in $x.Methods) {
                    if (-not $method.HasBody) { continue }
                    foreach ($ins in $method.Body.Instructions) {
                        $s = $ins.ToString()
                        foreach ($p in $patterns) {
                            if ($s -match [regex]::Escape($p[1])) {
                                $hits += [pscustomobject]@{ Api = $p[0]; Where = ($x.FullName + "::" + $method.Name) }
                                break
                            }
                        }
                    }
                }
            }
        }
    }

    $apiKinds = @($hits | ForEach-Object { $_.Api } | Sort-Object -Unique)
    $rows.Add([pscustomobject]@{
        ID = $id
        Name = $m.Manifest.Name
        Version = $m.Manifest.ModVersion
        DeclaresReflection = ($caps -contains "reflection-external")
        ApiKindCount = $apiKinds.Count
        ApiKinds = ($apiKinds -join ", ")
    })
    if ($apiKinds.Count -gt 0) {
        $detail.Add("### " + $id + " (" + $m.Manifest.Name + " " + $m.Manifest.ModVersion + ")")
        $detail.Add("capabilities: " + ($caps -join ", "))
        $detail.Add("dll: " + ($scannedDlls -join ", "))
        $hits | Group-Object Api | Sort-Object Name | ForEach-Object {
            $detail.Add("  [" + $_.Name + "] x" + $_.Count + "  e.g. " + ($_.Group[0].Where))
        }
        $detail.Add("")
    }
}

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("=== 创意工坊模组受限 API 静态扫描（只读） ===")
$lines.Add("workshop: " + $WorkshopRoot)
$lines.Add("")
$lines.Add(($rows | Sort-Object ID | Format-Table -AutoSize | Out-String))
$lines.Add("=== 明细 ===")
$lines.AddRange($detail)

$dest = Join-Path (Get-Location) $OutFile
$dir = Split-Path -Parent $dest
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
[System.IO.File]::WriteAllLines($dest, $lines)
Write-Host ("扫描 " + $rows.Count + " 个模组；使用了受限 API 的：" + (@($rows | Where-Object { $_.ApiKindCount -gt 0 }).Count))
Write-Host ("报告：" + $dest)
$rows | Sort-Object ID | Format-Table ID, Version, DeclaresReflection, ApiKindCount -AutoSize
