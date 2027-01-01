@echo off
setlocal
pushd "%~dp0"
call "%AERO_VCVARS%" >nul
if errorlevel 1 exit /b 1
cl /nologo /LD /MT /O2 /EHsc /std:c++17 /Fo:"native\AeroGpu.obj" /Fe:"native\AeroGpu.dll" native\AeroGpu.cpp /link d3d11.lib d3dcompiler.lib dxgi.lib /IMPLIB:"native\AeroGpu.lib"
set "result=%errorlevel%"
popd
exit /b %result%