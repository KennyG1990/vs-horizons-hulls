@echo off
rem Opens the normal game in its own test world, with only these mods added. Your other worlds are not touched. Run build.py first.
start "" /d "%APPDATA%\Vintagestory" "%APPDATA%\Vintagestory\Vintagestory.exe" --addModPath "%~dp0..\run\test\mods-play" --openWorld atlas-ship-test-air2 --playStyle creativebuilding
