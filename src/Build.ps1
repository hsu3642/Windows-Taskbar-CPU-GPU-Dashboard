$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$cc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Add-Type -AssemblyName System.Drawing
$bmp=[Drawing.Bitmap]::new(64,64)
$g=[Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
$bg=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(15,55,69))
$blue=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(123,225,255))
$mint=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(117,249,191))
$ring=[Drawing.Pen]::new([Drawing.Color]::White,4)
$g.FillEllipse($bg,1,1,62,62)
$g.DrawEllipse($ring,16,16,32,32)
$g.FillRectangle($bg,12,31,40,21)
$g.FillRectangle($blue,19,33,6,11)
$g.FillRectangle($blue,29,27,6,17)
$g.FillRectangle($mint,39,24,6,20)
$g.Dispose();$bg.Dispose();$blue.Dispose();$mint.Dispose();$ring.Dispose()
$icon=[Drawing.Icon]::FromHandle($bmp.GetHicon())
$stream=[IO.File]::Create((Join-Path $PSScriptRoot 'meter.ico'))
try{$icon.Save($stream)}finally{$stream.Dispose();$icon.Dispose();$bmp.Dispose()}
$wpf=Join-Path (Split-Path $cc) 'WPF'
& $cc /nologo /target:winexe /optimize+ /platform:x64 /codepage:65001 /win32manifest:app.manifest /win32icon:meter.ico /out:TaskbarTemps.exe /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/lib:$wpf" /r:WindowsBase.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll App.cs Taskbar.cs Temperature.cs LoginShortcut.cs Buttons.cs Placement.cs SensorSetup.cs SmartPower.cs EffectiveClock.cs
if($LASTEXITCODE){throw 'compile error'}
Get-Item -LiteralPath '.\TaskbarTemps.exe'|Select-Object FullName,Length
