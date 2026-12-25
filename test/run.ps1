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
Alive "settings"

# 4. 新しい版を開くと、動いている前の版から引き継ぐか
Copy-Item "$app\config.xml" work\before.xml
$s = [IO.File]::ReadAllText("$pwd\Overlay.cs") -replace 'const int Version = \d+;', 'const int Version = 99;'
[IO.File]::WriteAllText("$pwd\work\Next.cs", $s, (New-Object Text.UTF8Encoding $true))
./test/build.ps1 -Out work\UnturnedOverlayNext.exe -Source work\Next.cs
Start-Process "$pwd\work\UnturnedOverlayNext.exe" "/tray"
Start-Sleep 8
Shot "4-takeover"
if ((Get-Process UnturnedOverlayNext -ErrorAction SilentlyContinue) -and -not (Get-Process UnturnedOverlay -ErrorAction SilentlyContinue)) { Say "ok: new version took over" } else { Say "NG: takeover"; $bad = $true }
if ((Get-Content "$app\config.xml" -Raw) -match "死亡地点") { Say "ok: pins kept" } else { Say "NG: pins lost"; $bad = $true }
Stop-Process -Name UnturnedOverlayNext -Force -ErrorAction SilentlyContinue
Get-WinEvent -FilterHashtable @{LogName='Application'; ProviderName='.NET Runtime'} -MaxEvents 3 -ErrorAction SilentlyContinue | ForEach-Object { Say $_.Message }
if ($bad) { "NG" | Set-Content failed.txt }
