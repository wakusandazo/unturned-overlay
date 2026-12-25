# 公開したリリースを、古い版 (v1 と名乗るもの) が見つけられるか
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$s = [IO.File]::ReadAllText("$pwd\Overlay.cs") -replace 'const int Version = \d+;', 'const int Version = 1;'
[IO.File]::WriteAllText("$pwd\work\Old.cs", $s, (New-Object Text.UTF8Encoding $true))
./test/build.ps1 -Out work\UnturnedOverlayOld.exe -Source work\Old.cs
Remove-Item "$([Environment]::GetFolderPath('MyDocuments'))\UnturnedOverlay\config.xml" -ErrorAction SilentlyContinue
Start-Process "$pwd\work\UnturnedOverlayOld.exe" "/tray"
Start-Sleep 25
$b = [Windows.Forms.SystemInformation]::VirtualScreen
$bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
[Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
$bmp.Save("$pwd\6-online-update.png")
Stop-Process -Name UnturnedOverlayOld -Force -ErrorAction SilentlyContinue
