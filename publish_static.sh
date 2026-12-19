#!/bin/sh
# publish_static.sh — fabrique l'export statique de NISMA (interface + données + WASM).
#
#   ./publish_static.sh [dossier] [origines NF séparées par des virgules]
#
# dossier par défaut : dist/static (ignoré par git).
# origines : l'argument, sinon NISMA_ALLOWED_RETURN_ORIGINS, sinon aucune (seul l'usage
# autonome fonctionne alors ; la session liée postMessage n'accepte aucune origine).
# Prérequis : workload wasm-tools (dotnet workload install wasm-tools) et SDK .NET 8.
set -eu

here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
target=${1:-"$here/dist/static"}
origins=${2:-${NISMA_ALLOWED_RETURN_ORIGINS:-}}

if [ -z "${DOTNET:-}" ]; then
  if command -v dotnet >/dev/null 2>&1; then DOTNET=$(command -v dotnet)
  elif [ -x /workspace/dotnet/dotnet ]; then DOTNET=/workspace/dotnet/dotnet
  else
    echo "dotnet introuvable : définir DOTNET ou installer le SDK .NET 8" >&2
    exit 2
  fi
fi

export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

echo "== compilateur NISMA_Wasm (Release, browser-wasm)"
( cd "$here" && "$DOTNET" publish NISMA_Wasm/NISMA_Wasm.csproj -c Release --nologo -v q )

echo "== export statique vers $target"
NISMA_ALLOWED_RETURN_ORIGINS="$origins" \
  "$DOTNET" run --project "$here/NISMA_Ide" -c Debug -- \
  --export-static "$target"

echo "OK export statique : $target"
echo "   servir ce dossier par n'importe quel serveur statique (ex. python3 -m http.server 8080 -d $target)"
