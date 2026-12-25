param($Out, $Source = "Overlay.cs", $Link = "GameLink.cs")
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/out:$Out" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Web.Extensions.dll "/resource:$Link,GameLink.cs" "/resource:GameLinkLoader.cs,GameLinkLoader.cs" $Source
if ($LASTEXITCODE -ne 0) { throw "build failed" }
