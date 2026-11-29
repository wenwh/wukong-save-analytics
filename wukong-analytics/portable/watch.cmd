@echo off
setlocal
chcp 65001 >nul
if not "%~1"=="" set "WUKONG_SAVE_PATH=%~1"
call "%~dp0wukong.cmd"
if errorlevel 1 pause
