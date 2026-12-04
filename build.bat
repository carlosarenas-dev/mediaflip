@echo off
rem Compila mediaflip.exe (necesita el SDK de .NET: https://dotnet.microsoft.com/download)
dotnet build "%~dp0mediaflip.csproj" -c Release -o "%~dp0bin" || exit /b 1
copy /y "%~dp0bin\mediaflip.exe" "%~dp0mediaflip.exe" >nul
echo Listo: mediaflip.exe
