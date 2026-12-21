@echo off
setlocal EnableExtensions DisableDelayedExpansion
chcp 65001 >nul

rem Check directory names only; never enumerate files.
for %%D in ("%~dp0.") do set "folder=%%~fD"
:check
for %%D in ("%folder%") do set "name=%%~nxD"
for %%D in ("%folder%\..") do set "parent=%%~fD"
if /i "%parent%"=="%folder%" goto launch
set "folder=%parent%"
if /i "%folder:~-5%"=="\Temp" goto prefix
if defined TEMP for %%T in ("%TEMP%\.") do if /i "%folder%"=="%%~fT" goto prefix
if defined TMP for %%T in ("%TMP%\.") do if /i "%folder%"=="%%~fT" goto prefix
goto check

:prefix
if /i "%name:~0,6%"=="Temp1_" goto extract
if /i "%name:~0,4%"=="Rar$" goto extract
if /i "%name:~0,2%"=="7z" goto extract
if /i "%name:~0,8%"=="Bandizip" goto extract
goto check

:extract
echo 请先右键【全部解压缩】到普通文件夹后再双击启动。
pause
exit /b 1

:launch
if not exist "%~dp0STS2ModMaker.exe" (
    echo 找不到 STS2ModMaker.exe，请把发行包内的所有文件解压到同一文件夹。
    pause
    exit /b 1
)
start "" "%~dp0STS2ModMaker.exe" %*
if not errorlevel 1 exit /b 0
echo 启动失败，请确认已完整解压，并尝试直接双击 STS2ModMaker.exe。
pause
exit /b 1
