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
# dotnet run prend pour répertoire courant celui du projet (NISMA_Ide) : résoudre un chemin
# relatif ici, par rapport au répertoire de l'appelant, avant de le passer à l'export.
case "$target" in
  /*) ;;
  *) target="$(pwd)/$target" ;;
esac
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

# La TFM suit le SDK installé : sur SDK 9/10, le workload wasm-tools installé est celui de
# cette version (wasm-tools-net8 est un workload séparé). NISMA_WASM_TFM force une TFM.
if [ -n "${NISMA_WASM_TFM:-}" ]; then
  tfm=$NISMA_WASM_TFM
else
  sdk_version=$("$DOTNET" --version 2>/dev/null || echo "")
  sdk_major=${sdk_version%%.*}
  case "$sdk_major" in
    8) tfm=net8.0 ;;
    9) tfm=net9.0 ;;
    ''|*[!0-9]*) tfm=net8.0 ;;
    *) if [ "$sdk_major" -ge 10 ]; then tfm=net10.0; else tfm=net8.0; fi ;;
  esac
fi

echo "== compilateur NISMA_Wasm (Release, browser-wasm, $tfm)"
if ! ( cd "$here" && "$DOTNET" publish NISMA_Wasm/NISMA_Wasm.csproj -c Release --nologo -v q \
        -p:WasmTargetFramework="$tfm" ); then
  echo "ECHEC du publish WASM. Si le SDK installé n'a pas le workload wasm-tools de sa version :" >&2
  echo "  SDK 8 : dotnet workload install wasm-tools" >&2
  echo "  SDK 9/10 : dotnet workload install wasm-tools          (TFM net9/net10, choisie par défaut)" >&2
  echo "             ou dotnet workload install wasm-tools-net8 puis NISMA_WASM_TFM=net8.0 $0 ..." >&2
  exit 1
fi

wasm_dir="$here/NISMA_Wasm/bin/Release/$tfm/browser-wasm/AppBundle/_framework"
echo "== export statique vers $target (WASM $tfm)"
NISMA_ALLOWED_RETURN_ORIGINS="$origins" \
  "$DOTNET" run --project "$here/NISMA_Ide" -c Debug -- \
  --export-static "$target" --wasm "$wasm_dir"

# dotnet publish recopie certains fichiers .wasm avec un mode 600 (créés par le conteneur
# ou un autre uid) : rsync vers le poste de travail (sync_from_chouette.sh) ne peut pas les
# lire. Rendre tout l'export lisible (fichiers a+r, dossiers a+x).
chmod -R a+rX "$target"

echo "OK export statique : $target"
echo "   servir ce dossier par n'importe quel serveur statique (ex. python3 -m http.server 8080 -d $target)"
