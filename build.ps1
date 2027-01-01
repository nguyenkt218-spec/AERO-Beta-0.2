$ErrorActionPreference='Stop'
$root=$PSScriptRoot
if(-not $env:AERO_VCVARS) {
 $candidate='E:\2026\VC\Auxiliary\Build\vcvars64.bat'
 if(Test-Path -LiteralPath $candidate) {$env:AERO_VCVARS=$candidate}
 else {
  $vswhere=Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Microsoft Visual Studio\Installer\vswhere.exe'
  if(Test-Path -LiteralPath $vswhere) {
   $vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
   if($vs) {$env:AERO_VCVARS=Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'}
  }
 }
}
if(-not $env:AERO_VCVARS -or -not (Test-Path -LiteralPath $env:AERO_VCVARS)) {throw 'Cần Visual Studio C++ Build Tools hoặc đặt AERO_VCVARS.'}
$cache=Join-Path $root 'build-temp'
New-Item -ItemType Directory -Path $cache -Force | Out-Null
$env:TEMP=$cache
$env:TMP=$cache
$env:DOTNET_CLI_HOME=Join-Path $root 'dotnet-home'
$env:NUGET_PACKAGES=Join-Path $root 'dotnet-home\.nuget\packages'
$env:NUGET_HTTP_CACHE_PATH=Join-Path $root 'nuget-http-cache'
$env:NUGET_SCRATCH=Join-Path $root 'nuget-scratch'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=Join-Path $root 'runtime-cache'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1'
Push-Location (Join-Path $root 'AeroBeta')
try {
 & cmd.exe /d /c .\build-native.cmd
 if($LASTEXITCODE -ne 0){throw 'Không biên dịch được bộ GPU.'}
 & dotnet publish .\AeroBeta.csproj -c Release -r win-x64 -o .\publish-final --nologo
 if($LASTEXITCODE -ne 0){throw 'Không đóng gói được ứng dụng.'}
} finally {Pop-Location}
Push-Location $root
try {
 & cmd.exe /d /c .\build-portable.cmd
 if($LASTEXITCODE -ne 0){throw 'Không tạo được tệp portable.'}
} finally {Pop-Location}
