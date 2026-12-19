$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$cc=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf=Join-Path (Split-Path -Parent $cc) 'WPF'
$folder=Join-Path $repo 'results'
[void][IO.Directory]::CreateDirectory($folder)
Push-Location $folder
try {
    foreach($test in 'LayoutTests','GlassCheck','PowerTests'){
        & $cc /nologo /platform:x64 /codepage:65001 /optimize+ /target:exe "/out:$test.exe" "/lib:$wpf" /r:WindowsBase.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "..\tests\$test.cs" ..\src\Taskbar.cs ..\src\Placement.cs ..\src\Buttons.cs ..\src\Temperature.cs ..\src\SmartPower.cs ..\src\EffectiveClock.cs
        if($LASTEXITCODE){throw "Compile failed $test"}
        & ".\$test.exe" | Tee-Object -FilePath ".\$test.log"
        if($LASTEXITCODE){throw "Failed $test"}
    }
}finally{Pop-Location}
