#!/bin/sh
# Compila mediaflip.exe desde Linux/macOS (necesita el SDK de .NET)
set -e
cd "$(dirname "$0")"
dotnet build mediaflip.csproj -c Release -o bin
cp bin/mediaflip.exe mediaflip.exe
echo "Listo: mediaflip.exe"
