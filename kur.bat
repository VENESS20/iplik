@echo off
cd /d "%~dp0"
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set DOTNET_NOLOGO=1
where dotnet >nul 2>nul || (
  echo .NET SDK bulunamadi. .NET 8 SDK kurun: https://dotnet.microsoft.com/download/dotnet/8.0
  pause
  exit /b 1
)
dotnet --list-sdks | findstr /b /l "8." >nul || (
  echo .NET 8 SDK bulunamadi. Kurulu SDK'lar:
  dotnet --list-sdks
  pause
  exit /b 1
)
dotnet build Iplik.sln -c Release || (pause & exit /b 1)
dotnet test Iplik.sln -c Release --no-build || (pause & exit /b 1)
echo.
echo Hazir. Antigravity'yi (veya Codex'i) bu klasorde ac ve ANTIGRAVITY-PROMPT.md icindeki mesaji yapistir.
pause
