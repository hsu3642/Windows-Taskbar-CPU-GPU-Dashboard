$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$release=Join-Path $root 'release'
[void][IO.Directory]::CreateDirectory($release)
$stage=Join-Path $root ('build\package-'+[Guid]::NewGuid().ToString("N"))
[void][IO.Directory]::CreateDirectory($stage)
Push-Location $root
try {
    & (Join-Path $root 'src\Build.ps1')
    Copy-Item -LiteralPath (Join-Path $root 'src\TaskbarTemps.exe') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $root '使用说明.txt') -Destination $stage
    $check=@'
@echo off
setlocal
pushd "%~dp0" || exit /b 2
start "" /wait ".\TaskbarTemps.exe" --check
set "rc=%errorlevel%"
popd
exit /b %rc%
'@
    [IO.File]::WriteAllText((Join-Path $stage '兼容性自检.cmd'),($check -replace "\r?\n",[Environment]::NewLine)+[Environment]::NewLine,[Text.Encoding]::ASCII)
    $zip=Join-Path $release 'TaskbarTemps-Portable-x64.zip'
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
    Get-FileHash -LiteralPath $zip -Algorithm SHA256
}finally{Pop-Location}
