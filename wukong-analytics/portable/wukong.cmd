@echo off
setlocal
pushd "%~dp0" || exit /b 1
".\runtime\dotnet.exe" ".\app\Wukong.Analytics.dll" %*
set "wukong_exit=%errorlevel%"
popd
exit /b %wukong_exit%
