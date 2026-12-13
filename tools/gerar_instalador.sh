#!/usr/bin/env bash
# Gera o instalador do Clarion em artifacts/Clarion-Setup-<versão>.exe
#
# 1. Publica o app (self-contained, win-x64).
# 2. Compacta a publicação em um zip.
# 3. Compila o desinstalador (o projeto Clarion.Setup sem o zip dentro).
# 4. Compila o instalador com o zip e o desinstalador embutidos.
#
# O AssemblyName não muda entre as duas compilações: os recursos (fontes, logo,
# ícone) são lidos pelo nome do assembly, e trocar o nome quebra a abertura.
#
# Uso: bash tools/gerar_instalador.sh
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
WORK="$ROOT/artifacts/instalador"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/Directory.Build.props")"
rm -rf "$WORK" && mkdir -p "$WORK"

echo "> Publicando o Clarion $VERSION"
dotnet publish "$ROOT/src/Clarion.App/Clarion.App.csproj" -c Release -r win-x64 --self-contained \
  -p:SatelliteResourceLanguages=pt-BR -p:DebugType=none -o "$WORK/app" --nologo -v quiet

echo "> Compactando"
PYTHON="$(command -v python3 || command -v python)"
"$PYTHON" "$ROOT/tools/zipar.py" "$WORK/app" "$WORK/payload.zip"

echo "> Compilando o desinstalador"
dotnet build "$ROOT/src/Clarion.Setup/Clarion.Setup.csproj" -c Release --no-incremental --nologo -v quiet \
  -p:OutDir="$WORK/uninstall/"

echo "> Compilando o instalador"
dotnet build "$ROOT/src/Clarion.Setup/Clarion.Setup.csproj" -c Release --no-incremental --nologo -v quiet \
  -p:OutDir="$WORK/setup/" \
  -p:Payload="$WORK/payload.zip" -p:Uninstaller="$WORK/uninstall/Clarion.Setup.exe"

cp "$WORK/setup/Clarion.Setup.exe" "$ROOT/artifacts/Clarion-Setup-$VERSION.exe"
echo "> Pronto: artifacts/Clarion-Setup-$VERSION.exe ($(du -h "$ROOT/artifacts/Clarion-Setup-$VERSION.exe" | cut -f1))"
