# GitHub の Windows 上で、作ったオーバーレイを実際に動かして画面を撮る
$ErrorActionPreference = "Continue"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
$app = "$([Environment]::GetFolderPath('MyDocuments'))\UnturnedOverlay"
$exe = "$pwd\UnturnedOverlay.exe"
mkdir $app, work -Force | Out-Null
$result = "$pwd\result.txt"
function Say($t) { $t | Tee-Object -FilePath $result -Append }
function Shot($name) {
  $b = [Windows.Forms.SystemInformation]::VirtualScreen
  $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
  [Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
  $bmp.Save("$pwd\$name.png")
}
function Alive($when) {
  $p = Get-Process UnturnedOverlay -ErrorAction SilentlyContinue
  if ($p) { Say "ok: running ($when)" } else { Say "NG: not running ($when)"; $script:bad = $true }
}
function Press($text) {
  $root = [Windows.Automation.AutomationElement]::RootElement
  $c = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $text
  $e = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $c)
  if (-not $e) { Say "NG: button not found: $text"; $script:bad = $true; return }
  $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
  Start-Sleep 1
}
"commit $env:GITHUB_SHA" | Set-Content $result

# 0. 代役のゲームを用意する
$steam = "$pwd\work\steam"
$game = "$steam\steamapps\common\Unturned"
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
mkdir "$game\Modules", "$game\Worlds\Singleplayer_0", "$game\Unturned_Data\Managed", work\fake -Force | Out-Null
New-Item HKCU:\Software\Valve\Steam -Force | Out-Null
Set-ItemProperty HKCU:\Software\Valve\Steam SteamPath $steam
& "$fw\csc.exe" /nologo /target:library "/out:$game\Unturned_Data\Managed\Assembly-CSharp.dll" test\stubs.cs
foreach ($n in "mscorlib", "System", "System.Core") { Copy-Item "$fw\$n.dll" "$game\Unturned_Data\Managed" }
Copy-Item "$game\Unturned_Data\Managed\Assembly-CSharp.dll" work\fake
& "$fw\csc.exe" /nologo "/out:work\fake\FakeGame.exe" "/r:$game\Unturned_Data\Managed\Assembly-CSharp.dll" test\fakegame.cs
if (-not (Test-Path work\fake\FakeGame.exe)) { Say "NG: fake game build"; $bad = $true }

"Items`r`n{`r`n  Respawn_Time`r`n}`r`nZombies`r`n{`r`n}`r`n" | Set-Content "$game\Worlds\Singleplayer_0\Config_NormalDifficulty.txt" -Encoding ascii

# 版の比較 (整数だけの古い版 < 1.0.0 < 1.0.1 < 1.10.0)
$check = @'
$t = [Reflection.Assembly]::LoadFrom("$pwd\UnturnedOverlay.exe").GetType("UnturnedOverlay.SelfUpdate").GetMethod("ToNumber")
$n = "v17", "v18", "v1.0.0", "v1.0.1", "v1.2.0", "v1.10.0", "v2.0.0" | ForEach-Object { $a = New-Object object[] 1; $a[0] = [string]$_.ToString(); $t.Invoke($null, $a) }
if (($n -join ",") -eq (($n | Sort-Object -Unique) -join ",") -and $n.Count -eq 7) { "ok" } else { "NG $n" }
'@
$check | Set-Content work\check.ps1 -Encoding utf8
$got = powershell -NoProfile -ExecutionPolicy Bypass -File work\check.ps1 2>&1
Say "version order: $got"
if ("$got" -ne "ok") { $bad = $true }

# 1. 初回起動
Start-Process $exe
Start-Sleep 4
Alive "first run"
Shot "1-first-run"
Stop-Process -Name UnturnedOverlay -Force -ErrorAction SilentlyContinue
Start-Sleep 1

# 2. 模擬のゲーム情報を送りながら動かす
$level = "$pwd\work\TestMap"
mkdir $level -Force | Out-Null
foreach ($n in "Map", "Chart") {
  $m = New-Object Drawing.Bitmap 1024, 1024
  $g = [Drawing.Graphics]::FromImage($m)
  $g.Clear([Drawing.Color]::FromArgb(60, 100, 150))
  $g.FillEllipse([Drawing.Brushes]::DarkOliveGreen, 120, 120, 780, 780)
  for ($i = 0; $i -lt 1024; $i += 128) { $g.DrawLine([Drawing.Pens]::Gray, $i, 0, $i, 1024); $g.DrawLine([Drawing.Pens]::Gray, 0, $i, 1024, $i) }
  $m.Save("$level\$n.png")
}
'<?xml version="1.0"?><Config><ShowMode>2</ShowMode><NightMode>0</NightMode><AskedAutoStart>true</AskedAutoStart></Config>' | Set-Content "$app\config.xml" -Encoding utf8
Start-Process $exe "/tray"
Start-Sleep 4
Alive "tray"
$udp = New-Object Net.Sockets.UdpClient
function Send($extra) {
  $now = [DateTime]::UtcNow.Ticks
  $t = "UOL1`nversion=13`nmenu=0`ndark=1`nbg=E6E6E6`nfont=E6E6E6`nexclusive=0`nplay=1`nlevel=$level`nnight=0`nchart=1`ngps=1`npos=1`nx=0.5`ny=0.5`nyaw=45`ndespawn=600`n" +
    "place=0.45,0.42,Test Town`nplace=0.6,0.55,Airport`nmarker=0.55,0.45,40C0FF,1,Me`n$extra"
  $d = [Text.Encoding]::UTF8.GetBytes($t)
  for ($i = 0; $i -lt 15; $i++) { [void]$udp.Send($d, $d.Length, "127.0.0.1", 47123); Start-Sleep -Milliseconds 100 }
}
Send ""
$id = [DateTime]::UtcNow.Ticks
Send "death=$id,0.47,0.56`ndrop=$id,0.4,0.5`n"
Shot "2-overlay"
Alive "linked"

# 3. 設定画面 (もう一度開くと出る)
Start-Process $exe
Start-Sleep 3
Shot "3-settings"
foreach ($t in "表示", "タイマー", "マップ・連携", "シングルプレイ", "ショートカット") { Press $t; Shot ("3-settings-" + (++$script:n)) }
Press "マップ・連携"
Press "ゲーム連携を入れる"
Start-Sleep 8
Shot "3-link-installed"
Press "OK"
Say ("module files: " + ((Get-ChildItem "$game\Modules\UnturnedOverlayLink" -ErrorAction SilentlyContinue | ForEach-Object Name) -join ", "))
$fake = Start-Process "$pwd\work\fake\FakeGame.exe" -ArgumentList "`"$game`" `"$level`"" -WorkingDirectory "$pwd\work\fake" -RedirectStandardOutput "$pwd\work\fake\out.txt" -PassThru -WindowStyle Hidden
Start-Sleep 9
Shot "3-link-connected"
Start-Sleep 13
Shot "3-areas-waiting"
Start-Sleep 18
Shot "3-areas-ready"
$cfg = [xml](Get-Content "$app\config.xml" -Raw)
$item = $cfg.Config.Timers.TimerItem | Where-Object Source -eq "Items.Respawn_Time"
$zombie = $cfg.Config.Timers.TimerItem | Where-Object Source -eq "Zombies.Respawn_Day_Time"
if ($item.EndUtcTicks -ne "0" -and $zombie.EndUtcTicks -eq "0") { Say "ok: leaving the area started the item timer only (singleplayer)" } else { Say "NG: leave trigger item=$($item.EndUtcTicks) zombie=$($zombie.EndUtcTicks)"; $bad = $true }
Start-Sleep 14
Shot "3-areas-back"
$item = ([xml](Get-Content "$app\config.xml" -Raw)).Config.Timers.TimerItem | Where-Object Source -eq "Items.Respawn_Time"
if ($item.EndUtcTicks -eq "0") { Say "ok: coming back reset the item timer" } else { Say "NG: timer not reset"; $bad = $true }
Alive "settings"

# 4. 新しい版を開くと、動いている前の版から引き継ぐか
Copy-Item "$app\config.xml" work\before.xml
$s = [IO.File]::ReadAllText("$pwd\Overlay.cs") -replace 'const string Name = "[\d.]+";', 'const string Name = "9.9.9";' -replace 'const int LinkVersion = \d+;', 'const int LinkVersion = 98;'
$l = [IO.File]::ReadAllText("$pwd\GameLink.cs") -replace 'const int Version = \d+;', 'const int Version = 98;'
[IO.File]::WriteAllText("$pwd\work\NextLink.cs", $l, (New-Object Text.UTF8Encoding $true))
[IO.File]::WriteAllText("$pwd\work\Next.cs", $s, (New-Object Text.UTF8Encoding $true))
./test/build.ps1 -Out work\UnturnedOverlayNext.exe -Source work\Next.cs -Link work\NextLink.cs
Start-Process "$pwd\work\UnturnedOverlayNext.exe" "/tray"
Start-Sleep 25
Shot "4-takeover"
if ((Get-Process UnturnedOverlayNext -ErrorAction SilentlyContinue) -and -not (Get-Process UnturnedOverlay -ErrorAction SilentlyContinue)) { Say "ok: new version took over" } else { Say "NG: takeover"; $bad = $true }
$log = Get-Content work\fake\game.log -ErrorAction SilentlyContinue
Say ($log -join "`n")
Say (Get-Content work\fake\out.txt -Raw)
if (($log | Select-Object -Last 1) -match "_98_" -and @($log).Count -ge 2 -and -not $fake.HasExited) { Say "ok: module was swapped while the game kept running" } else { Say "NG: module swap"; $bad = $true }
"x" | Set-Content work\fake\stop-game
if ((Get-FileHash "$app\UnturnedOverlay.exe").Hash -eq (Get-FileHash work\UnturnedOverlayNext.exe).Hash) { Say "ok: placed in Documents" } else { Say "NG: not placed in Documents"; $bad = $true }
$v = [regex]::Match([IO.File]::ReadAllText("$pwd\Overlay.cs"), 'const int LinkVersion = (\d+);').Groups[1].Value
$w = [regex]::Match([IO.File]::ReadAllText("$pwd\GameLink.cs"), 'const int Version = (\d+);').Groups[1].Value
if ($v -eq $w) { Say "ok: link versions match" } else { Say "NG: link versions differ"; $bad = $true }
if ((Get-Content "$app\config.xml" -Raw) -match "死亡地点") { Say "ok: pins kept" } else { Say "NG: pins lost"; $bad = $true }
Stop-Process -Name UnturnedOverlayNext -Force -ErrorAction SilentlyContinue

# 5. タイトル画面では隠れ、遊び始めると出るか
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Win {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  public static bool Visible(string t) { IntPtr h = FindWindow(null, t); return h != IntPtr.Zero && IsWindowVisible(h); }
}
"@
Get-Process UnturnedOverlay*, FakeGame -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 2
Remove-Item work\fake\stop-game -ErrorAction SilentlyContinue
$c = (Get-Content "$app\config.xml" -Raw) -replace '<ShowMode>\d</ShowMode>', '<ShowMode>1</ShowMode>' -replace '<AutoUpdate>true', '<AutoUpdate>false' -replace '<LastVersion>\d+', '<LastVersion>1'
[IO.File]::WriteAllText("$app\config.xml", $c)
Start-Process $exe "/tray"
Start-Sleep 5
Copy-Item work\fake\FakeGame.exe work\fake\Unturned.exe
$fake = Start-Process "$pwd\work\fake\Unturned.exe" -ArgumentList "`"$game`" `"$level`"" -WorkingDirectory "$pwd\work\fake" -PassThru -WindowStyle Hidden
Start-Sleep 4
$title = [Win]::Visible("Unturned Overlay - Timer")
Start-Sleep 6
$play = [Win]::Visible("Unturned Overlay - Timer")
Shot "5-playing"
if (-not $title -and $play) { Say "ok: hidden on the title screen, shown while playing" } else { Say "NG: title=$title play=$play"; $bad = $true }
$fake | Stop-Process -Force
Get-Process UnturnedOverlay* | Stop-Process -Force

# 6. 動いているタイマーがなければ、プレイ中でもタイマーは出ないか
Start-Sleep 2
$c = (Get-Content "$app\config.xml" -Raw) -replace '<EndUtcTicks>\d+', '<EndUtcTicks>0'
[IO.File]::WriteAllText("$app\config.xml", $c)
Start-Process $exe "/tray"
Start-Sleep 5
$fake = Start-Process "$pwd\work\fake\Unturned.exe" -ArgumentList "`"$game`" `"$level`"" -WorkingDirectory "$pwd\work\fake" -PassThru -WindowStyle Hidden
Start-Sleep 10
$idle = [Win]::Visible("Unturned Overlay - Timer")
$map = [Win]::Visible("Unturned Overlay - Map")
Start-Sleep 10
$running = [Win]::Visible("Unturned Overlay - Timer")
if (-not $idle -and $map -and $running) { Say "ok: idle timers are hidden and appear once started" } else { Say "NG: idle=$idle map=$map running=$running"; $bad = $true }
$fake | Stop-Process -Force
Get-Process UnturnedOverlay* | Stop-Process -Force

Get-WinEvent -FilterHashtable @{LogName='Application'; ProviderName='.NET Runtime'} -MaxEvents 3 -ErrorAction SilentlyContinue | ForEach-Object { Say $_.Message }
if ($bad) { "NG" | Set-Content failed.txt }
