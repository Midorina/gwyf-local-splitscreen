@echo off
rem Local Split Screen for Gamble With Your Friends.
rem Double-click for 2 players (P1 keyboard+mouse, P2 first controller), or pass options, e.g.
rem   Start-SplitScreen.bat -Players 3 -Pads dualsense,xbox,xbox:1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0SplitScreen.ps1" %*
if errorlevel 1 pause
