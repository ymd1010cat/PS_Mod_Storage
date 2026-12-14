$ErrorActionPreference = "Stop"
$ids = @("3829418556", "3829508405", "3832184465")
$body = "itemcount=" + $ids.Count
for ($i = 0; $i -lt $ids.Count; $i++) { $body += "&publishedfileids[$i]=" + $ids[$i] }

$r = Invoke-RestMethod -Uri "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/" `
    -Method Post -Body $body -ContentType "application/x-www-form-urlencoded" -TimeoutSec 90
foreach ($f in $r.response.publishedfiledetails) {
    $upd = [DateTimeOffset]::FromUnixTimeSeconds([int64]$f.time_updated).ToLocalTime()
    $crt = [DateTimeOffset]::FromUnixTimeSeconds([int64]$f.time_created).ToLocalTime()
    Write-Host ("id=" + $f.publishedfileid + " creator=" + $f.creator + " subs=" + $f.lifetime_subscriptions + " views=" + $f.views + " created=" + $crt + " updated=" + $upd)
}

$acf = "D:\SteamLibrary\steamapps\appmanifest_4348910.acf"
if (Test-Path $acf) {
    $c = Get-Content $acf -Raw
    $m = [regex]::Match($c, '"LastUpdated"\s+"(\d+)"')
    if ($m.Success) { Write-Host ("game LastUpdated: " + ([DateTimeOffset]::FromUnixTimeSeconds([int64]$m.Groups[1].Value).ToLocalTime())) }
    $m2 = [regex]::Match($c, '"buildid"\s+"(\d+)"')
    if ($m2.Success) { Write-Host ("buildid: " + $m2.Groups[1].Value) }
}
