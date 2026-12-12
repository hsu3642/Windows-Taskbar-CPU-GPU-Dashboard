$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$cc=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dir=Join-Path $repo ('build\menu-'+[Guid]::NewGuid().ToString("N"))
[void][IO.Directory]::CreateDirectory($dir)
[void][IO.Directory]::CreateDirectory((Join-Path $repo 'results'))
Push-Location $repo
try{
    if(!(Test-Path -LiteralPath .\src\TaskbarTemps.exe)){& .\src\Build.ps1}
    Set-Location -LiteralPath $repo
    Copy-Item -LiteralPath .\src\TaskbarTemps.exe -Destination $dir
    & $cc /nologo /platform:x64 /codepage:65001 "/out:$dir\NativeMenu.exe" /r:System.Drawing.dll /r:System.Windows.Forms.dll .\tests\NativeMenu.cs
    if($LASTEXITCODE){throw 'Compile failed'}
    Set-Location -LiteralPath $dir
    & .\NativeMenu.exe | Tee-Object -FilePath "$repo\results\native.log"
    if($LASTEXITCODE){throw 'Native menu check failed'}
}finally{Pop-Location}
