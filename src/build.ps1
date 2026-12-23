# Builds "Autovynel Insta Widget.exe" in this folder with the C# compiler that is part of Windows, and puts Node.js next to it.
$ErrorActionPreference = 'Stop'; $r = Split-Path $PSScriptRoot; $f = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$f\csc.exe" /nologo /utf8output /target:winexe /optimize /win32icon:"$r\assets\widget.ico" /resource:"$r\assets\card.png,card.png" /resource:"$r\assets\widget.ico,widget.ico" /out:"$r\Autovynel Insta Widget.exe" `
  /r:"$f\WPF\PresentationFramework.dll" /r:"$f\WPF\PresentationCore.dll" /r:"$f\WPF\WindowsBase.dll" /r:"$f\WPF\UIAutomationTypes.dll" /r:"$f\WPF\UIAutomationClient.dll" /r:"$f\System.Xaml.dll" /r:"$f\System.Web.Extensions.dll" /r:System.Security.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"$r\web\Microsoft.Web.WebView2.Core.dll" "$PSScriptRoot\Widget.cs"
if ($LASTEXITCODE) { throw "The build failed. Is the widget still open?" }
if (!(Test-Path "$r\node\node.exe")) {
  $n = Get-Command node.exe -ErrorAction SilentlyContinue
  if (!$n) { throw "Install Node.js from nodejs.org (or put node.exe in the folder 'node'), then run this again." }
  New-Item -ItemType Directory -Force "$r\node" | Out-Null; Copy-Item $n.Source "$r\node\"
}
"Done: $r\Autovynel Insta Widget.exe"
