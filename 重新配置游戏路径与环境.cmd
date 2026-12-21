@echo off
setlocal EnableExtensions DisableDelayedExpansion
chcp 65001 >nul
if not exist "%~dp0双击启动_尖塔工坊.cmd" (
    echo 找不到启动脚本，请把发行包内的所有文件解压到同一文件夹。
    pause
    exit /b 1
)
"%~dp0双击启动_尖塔工坊.cmd" --setup %*
