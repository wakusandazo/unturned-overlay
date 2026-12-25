@echo off
setlocal
cd /d "%~dp0"
set "LOG=%~dp0build-log.txt"
if not exist Overlay.cs goto nofile
if not exist GameLink.cs goto nofile
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" goto nocsc

rem 置き場所: ドキュメント\UnturnedOverlay
set "DOCS="
for /f "tokens=2,*" %%a in ('reg query "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders" /v Personal ^| find "Personal"') do call set "DOCS=%%b"
if not defined DOCS set "DOCS=%USERPROFILE%\Documents"
set "APP=%DOCS%\UnturnedOverlay"
if not exist "%APP%" mkdir "%APP%"
if not exist "%APP%" goto nodir

echo 作成しています...
echo folder: %APP% > "%LOG%"
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 "/out:%APP%\UnturnedOverlay.new.exe" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /resource:GameLink.cs,GameLink.cs Overlay.cs >> "%LOG%" 2>&1
if errorlevel 1 goto failed
if not exist "%APP%\UnturnedOverlay.new.exe" goto removed
echo build: ok >> "%LOG%"

rem 前の版を閉じて入れ替える
taskkill /f /im UnturnedOverlay.exe >nul 2>&1
ping -n 2 127.0.0.1 >nul
set "MODE="
if exist "%APP%\UnturnedOverlay.exe" set "MODE=/updated"
move /y "%APP%\UnturnedOverlay.new.exe" "%APP%\UnturnedOverlay.exe" >> "%LOG%" 2>&1
if errorlevel 1 goto failed

rem 初回だけ、ダウンロードにある前の版からいちばん新しい設定を引き継ぐ
if exist "%APP%\config.xml" goto run
for /d %%d in ("%USERPROFILE%\Downloads\UnturnedOverlay*") do (
  if exist "%%d\config.xml" xcopy /d /y /q "%%d\config.xml" "%APP%" >nul 2>&1
  if exist "%%d\UnturnedOverlay\config.xml" xcopy /d /y /q "%%d\UnturnedOverlay\config.xml" "%APP%" >nul 2>&1
)

:run
start "" "%APP%\UnturnedOverlay.exe" %MODE%
if errorlevel 1 echo start: error >> "%LOG%"
ping -n 5 127.0.0.1 >nul
if not exist "%APP%\UnturnedOverlay.exe" goto removed
tasklist /fi "imagename eq UnturnedOverlay.exe" | find /i "UnturnedOverlay" >nul
if errorlevel 1 goto notrunning
echo run: ok >> "%LOG%"
echo 完了しました。置き場所: %APP%
ping -n 4 127.0.0.1 >nul
exit /b 0

:nofile
echo 必要なファイルがありません。ZIPを「すべて展開」してから実行してください。
goto stop
:nocsc
echo .NET Framework 4 のコンパイラが見つかりません。
goto stop
:nodir
echo 置き場所のフォルダーを作れませんでした。
echo folder: failed > "%LOG%"
goto stop
:failed
echo result: failed >> "%LOG%"
type "%LOG%"
echo.
echo 作成に失敗しました。前の版はそのまま残っています。
goto stop
:removed
echo exe: removed >> "%LOG%"
echo 作ったexeがすぐに消えました。ウイルス対策ソフトに隔離された可能性があります。
echo Windows セキュリティの「保護の履歴」を確認してください。
goto stop
:notrunning
echo run: not running >> "%LOG%"
echo 起動を確認できませんでした。
:stop
echo.
echo 記録: %LOG%
pause
exit /b 1
