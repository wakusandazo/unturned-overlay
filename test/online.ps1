# 公開したリリースを、古い版 (v1 と名乗るもの) が見つけられるか
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$v = [regex]::Match([IO.File]::ReadAllText("$pwd\Overlay.cs"), 'const int Version = (\d+);').Groups[1].Value
for ($i = 0; $i -lt 20; $i++) {   # 公開した版が「最新」として返ってくるまで待つ
  $r = Invoke-RestMethod "https://api.github.com/repos/$env:GITHUB_REPOSITORY/releases/latest" -Headers @{ Authorization = "Bearer $env:GH_TOKEN" }
  if ($r.tag_name -eq "v$v") { break }
  Start-Sleep 10
}
$want = $r.assets[0].digest.Substring(7)
Start-Sleep 150
$s = [IO.File]::ReadAllText("$pwd\Overlay.cs") -replace 'const int Version = \d+;', 'const int Version = 1;'
[IO.File]::WriteAllText("$pwd\work\Old.cs", $s, (New-Object Text.UTF8Encoding $true))
./test/build.ps1 -Out work\UnturnedOverlayOld.exe -Source work\Old.cs
Remove-Item "$([Environment]::GetFolderPath('MyDocuments'))\UnturnedOverlay\config.xml" -ErrorAction SilentlyContinue
Start-Process "$pwd\work\UnturnedOverlayOld.exe" "/tray"
Start-Sleep 25
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Get-Process UnturnedOverlayNext -ErrorAction SilentlyContinue | Stop-Process -Force
$b = [Windows.Forms.SystemInformation]::VirtualScreen
$bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
[Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
$bmp.Save("$pwd\6-online-update.png")
$c = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), "更新する"
$e = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants, $c)
if ($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
Start-Sleep 15
$app = "$([Environment]::GetFolderPath('MyDocuments'))\UnturnedOverlay"
$running = Get-Process | Where-Object Name -like "UnturnedOverlay*" | ForEach-Object Path
"running: $running" | Add-Content result.txt
$ok = $running -like "*UnturnedOverlay-v$v.exe" -and (Get-FileHash "$app\UnturnedOverlay.exe").Hash -eq $want -and -not (Get-Process UnturnedOverlayOld -ErrorAction SilentlyContinue)
if ($ok) { "ok: one-click update from the published release" | Add-Content result.txt } else { "NG: one-click update" | Add-Content result.txt; exit 1 }
