@echo off
rem Starts Lane Wars normally: a focused window with sound, for a person to play.
rem   play.bat                 start screen
rem   play.bat --fullscreen    start in fullscreen (F11 switches in the game)
rem   play.bat --autoplay      watch AI against AI
rem   play.bat --help          every switch
rem Set GODOT to the Godot 4.7 .NET executable if it is not in the default place.
setlocal
set "ROOT=%~dp0"
if "%GODOT%"=="" set "GODOT=D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
if not exist "%GODOT%" (
  echo Godot was not found at "%GODOT%".
  echo Set the GODOT variable to the Godot 4.7 .NET executable and start again.
  pause
  exit /b 1
)
rem A capture that was interrupted may have left its window settings behind.
if exist "%ROOT%game\override.cfg" del "%ROOT%game\override.cfg"
dotnet build "%ROOT%game\LaneWars.csproj" -v q -nologo
if errorlevel 1 (
  echo The build failed; see the messages above.
  pause
  exit /b 1
)
rem First start on a fresh copy: let Godot import the models and sounds once.
if not exist "%ROOT%game\.godot\imported" (
  echo Importing the assets, this takes a minute and happens only once...
  "%GODOT%" --headless --path "%ROOT%game" --import
)
start "" "%GODOT%" --path "%ROOT%game" -- %*
endlocal
