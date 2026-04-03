@echo off
setlocal
cd /d "%~dp0"

echo Starte Vault3Converter GUI... / Starting Vault3Converter GUI...
dotnet run --project "%~dp0Vault3Converter.csproj" -- --gui
