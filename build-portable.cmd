@echo off
setlocal
pushd "%~dp0"
if not exist "build-temp" mkdir "build-temp"
set "TEMP=%CD%\build-temp"
set "TMP=%CD%\build-temp"
call "%AERO_VCVARS%" >nul
if errorlevel 1 exit /b 1
rc /nologo /fo launcher.res launcher.rc
if errorlevel 1 exit /b 2
cl /nologo /O2 /MT /EHsc /std:c++17 launcher.cpp launcher.res /link /SUBSYSTEM:WINDOWS /OUT:"%~dp0AERO-Beta-0.2-portable.exe" user32.lib
set "result=%errorlevel%"
popd
exit /b %result%