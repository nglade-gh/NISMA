#!/usr/bin/env bash
# launch.sh — construit et lance PAUL (atelier NISMA) en local.
#
# Actions (une seule ; par défaut : build + déploiement du service local) :
#   --build           construit seulement (NISMA.sln ; ou l'export statique avec --static)
#   --deploy          relance le serveur sans reconstruire
#   --launch          construit, déploie et ouvre la page dans Chromium
#   --stop            arrête le serveur lancé par ce script
#   --status          état du serveur (PID, URL, santé)
#   --logs            affiche la fin du journal du serveur
#   --open            ouvre la page dans Chromium sans redémarrer
#   --help            cette aide
#
# Modes et options de test de déploiement :
#   --service         version locale avec backend et assistant IA (défaut)
#   --static          version statique (export WASM sans backend, pas d'assistant IA)
#                     servie sur le même port (5080 par défaut)
#   --no-assistant    service compilé sans IA (-p:NismaAssistant=false), pour tester
#                     la construction publique ; n'a d'effet qu'avec --build/--launch
#   --port N          port du serveur (défaut : 5080)
#   --nf-origin URL   origine(s) de NetBioDyn Forever autorisée(s) au retour, séparées
#                     par des virgules (défaut : http://localhost:8081,http://127.0.0.1:8081).
#                     Sert à tester le refus d'une origine ou un déploiement La Forge.
#   --no-build        avec --launch : ne pas reconstruire avant de déployer
#
# Exemples :
#   ./launch.sh                         # build + service local sur 5080
#   ./launch.sh --static --launch       # export statique (WASM) + Chromium
#   ./launch.sh --static --port 8080 --launch
#   ./launch.sh --no-assistant --launch # service public sans IA
#   ./launch.sh --nf-origin "http://localhost:8081,https://paul.example" --build --static
#   ./launch.sh --deploy                # relancer sans reconstruire
#   ./launch.sh --status | --logs | --stop
#
# Variables : DOTNET, CHROMIUM, NF_ORIGIN ; port via NISMA_PORT.
if [ -z "${BASH_VERSION:-}" ]; then
  exec bash "$0" "$@"
fi
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
MODE="service"
ACTION="default"
PORT="${NISMA_PORT:-5080}"
NF_ORIGIN="${NF_ORIGIN:-http://localhost:8081,http://127.0.0.1:8081}"
NO_ASSISTANT=0
DO_BUILD=1
DO_DEPLOY=1
DO_OPEN=0

die() { printf 'launch: erreur : %s\n' "$*" >&2; exit 1; }
log() { printf 'launch: %s\n' "$*"; }

usage() {
  sed -n '2,36p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
}

normalize_origins() {
  local raw="$1" out="" item
  local oldIFS="$IFS"
  IFS=','
  for item in $raw; do
    item="${item%/}"
    [ -n "$item" ] || continue
    if [ -n "$out" ]; then out="$out,$item"; else out="$item"; fi
  done
  IFS="$oldIFS"
  printf '%s' "$out"
}

while [ $# -gt 0 ]; do
  case "$1" in
    --build)   ACTION="build";  DO_BUILD=1; DO_DEPLOY=0; DO_OPEN=0 ;;
    --deploy)  ACTION="deploy"; DO_BUILD=0; DO_DEPLOY=1; DO_OPEN=0 ;;
    --launch)  ACTION="launch"; DO_BUILD=1; DO_DEPLOY=1; DO_OPEN=1 ;;
    --stop)    ACTION="stop" ;;
    --status)  ACTION="status" ;;
    --logs)    ACTION="logs" ;;
    --open)    ACTION="open" ;;
    --static)  MODE="static" ;;
    --service) MODE="service" ;;
    --no-assistant) NO_ASSISTANT=1 ;;
    --no-build) DO_BUILD=0 ;;
    --port)
      [ $# -ge 2 ] || die "--port attend un numéro"
      PORT="$2"; shift ;;
    --nf-origin)
      [ $# -ge 2 ] || die "--nf-origin attend une URL ou une liste d'URLs"
      NF_ORIGIN="$(normalize_origins "$2")"; shift ;;
    --help|-h) usage; exit 0 ;;
    *) die "option inconnue : $1 (voir --help)" ;;
  esac
  shift
done

case "$PORT" in
  ''|*[!0-9]*) die "port invalide : $PORT" ;;
esac
[ -n "$NF_ORIGIN" ] || die "aucune origine NF fournie"

DOTNET="${DOTNET:-}"
if [ -z "$DOTNET" ]; then
  if command -v dotnet >/dev/null 2>&1; then DOTNET="$(command -v dotnet)"
  elif [ -x /workspace/dotnet/dotnet ]; then DOTNET=/workspace/dotnet/dotnet
  else die "dotnet introuvable : définir DOTNET=/chemin/dotnet"
  fi
fi

RUN_DIR="${XDG_RUNTIME_DIR:-/tmp}/paul-launch-$(id -u)"
mkdir -p "$RUN_DIR"
PIDFILE="$RUN_DIR/nisma.pid"
LOGFILE="$RUN_DIR/nisma.log"
URL="http://localhost:$PORT/"

http_ok() {
  if command -v curl >/dev/null 2>&1; then
    curl -fsS --max-time 2 "$1" >/dev/null 2>&1
  else
    python3 - "$1" <<'PY' >/dev/null 2>&1
import sys, urllib.request
urllib.request.urlopen(sys.argv[1], timeout=2).read(1)
PY
  fi
}

server_pid() {
  if [ -f "$PIDFILE" ]; then
    pid="$(cat "$PIDFILE" 2>/dev/null || true)"
    if [ -n "${pid:-}" ] && kill -0 "$pid" 2>/dev/null; then printf '%s' "$pid"; return 0; fi
  fi
  return 1
}

stop_server() {
  if pid="$(server_pid)"; then
    log "arrêt du serveur PAUL (PID $pid)"
    kill "$pid" 2>/dev/null || true
    for _ in $(seq 1 20); do kill -0 "$pid" 2>/dev/null || break; sleep 0.25; done
    if kill -0 "$pid" 2>/dev/null; then kill -9 "$pid" 2>/dev/null || true; fi
  fi
  rm -f "$PIDFILE"
}

open_browser() {
  local url="$1"
  local browser="${CHROMIUM:-}"
  if [ -z "$browser" ]; then
    for candidate in chromium chromium-browser google-chrome google-chrome-stable; do
      if command -v "$candidate" >/dev/null 2>&1; then browser="$(command -v "$candidate")"; break; fi
    done
  fi
  if [ -n "$browser" ]; then
    log "ouverture de $url dans $browser"
    nohup "$browser" --new-window "$url" >/dev/null 2>&1 &
    return 0
  fi
  if command -v xdg-open >/dev/null 2>&1; then
    log "Chromium introuvable : ouverture via xdg-open"
    nohup xdg-open "$url" >/dev/null 2>&1 &
    return 0
  fi
  log "avertissement : aucun navigateur trouvé, ouvrir $url manuellement"
}

build_paul() {
  if [ "$MODE" = "static" ]; then
    log "export statique PAUL (WASM, origine(s) NF autorisée(s) : $NF_ORIGIN)"
    [ -x "$ROOT/publish_static.sh" ] || chmod +x "$ROOT/publish_static.sh" 2>/dev/null || true
    ( cd "$ROOT" && DOTNET="$DOTNET" ./publish_static.sh "$ROOT/dist/static" "$NF_ORIGIN" )
    log "export statique prêt : $ROOT/dist/static (servir avec --static --deploy)"
  elif [ "$NO_ASSISTANT" -eq 1 ]; then
    log "build PAUL (NISMA.sln, service public SANS assistant : -p:NismaAssistant=false)"
    ( cd "$ROOT" && DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 "$DOTNET" build NISMA.sln --nologo -v q -p:NismaAssistant=false )
    log "build PAUL terminé (sans assistant)"
  else
    log "build PAUL (NISMA.sln, service local avec assistant)"
    ( cd "$ROOT" && DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 "$DOTNET" build NISMA.sln --nologo -v q )
    log "build PAUL terminé"
  fi
}

start_service() {
  local dll=""
  dll="$(ls "$ROOT"/NISMA_Ide/bin/Debug/*/nisma-ide.dll 2>/dev/null | head -n 1 || true)"
  [ -n "$dll" ] || die "binaire nisma-ide.dll introuvable : lancer ./launch.sh --build"
  : > "$LOGFILE"
  ( cd "$ROOT/NISMA_Ide" && exec nohup env \
      ASPNETCORE_URLS="http://localhost:$PORT" \
      NISMA_ALLOWED_RETURN_ORIGINS="$NF_ORIGIN" \
      DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
      DOTNET_USE_POLLING_FILE_WATCHER=1 \
      "$DOTNET" "$dll" ) >>"$LOGFILE" 2>&1 < /dev/null &
  echo $! > "$PIDFILE"
  local pid
  pid="$(cat "$PIDFILE")"
  for _ in $(seq 1 80); do
    if http_ok "http://localhost:$PORT/api/health"; then
      log "PAUL lancé (service local, PID $pid, origines NF : $NF_ORIGIN) : $URL"
      return 0
    fi
    kill -0 "$pid" 2>/dev/null || break
    sleep 0.5
  done
  tail -n 30 "$LOGFILE" >&2 || true
  die "le serveur PAUL n'a pas répondu sur http://localhost:$PORT/api/health"
}

start_static() {
  [ -f "$ROOT/dist/static/index.html" ] || die "export statique absent : lancer ./launch.sh --build --static"
  : > "$LOGFILE"
  ( cd "$ROOT" && exec nohup python3 -m http.server "$PORT" --bind 127.0.0.1 -d "$ROOT/dist/static" ) \
    >>"$LOGFILE" 2>&1 < /dev/null &
  echo $! > "$PIDFILE"
  local pid
  pid="$(cat "$PIDFILE")"
  for _ in $(seq 1 40); do
    if http_ok "http://localhost:$PORT/index.html"; then
      log "PAUL statique lancé (sans backend, PID $pid) : $URL"
      return 0
    fi
    kill -0 "$pid" 2>/dev/null || break
    sleep 0.25
  done
  tail -n 30 "$LOGFILE" >&2 || true
  die "le serveur statique PAUL n'a pas répondu sur $URL"
}

deploy_paul() {
  stop_server
  if http_ok "http://localhost:$PORT/api/health" || http_ok "http://localhost:$PORT/index.html"; then
    die "le port $PORT est déjà utilisé par un autre serveur (le libérer ou changer --port)"
  fi
  if [ "$MODE" = "static" ]; then start_static; else start_service; fi
}

status_server() {
  if pid="$(server_pid)"; then
    log "PAUL : en cours (PID $pid) sur $URL"
    if http_ok "http://localhost:$PORT/api/health"; then log "santé : OK (service local)";
    elif http_ok "http://localhost:$PORT/index.html"; then log "santé : OK (statique)";
    else log "santé : pas de réponse HTTP"; fi
  else
    log "PAUL : arrêté"
  fi
  if [ -f "$LOGFILE" ]; then log "journal : $LOGFILE"; fi
}

case "$ACTION" in
  build)
    build_paul ;;
  deploy)
    deploy_paul ;;
  launch)
    [ "$DO_BUILD" -eq 1 ] && build_paul
    deploy_paul
    open_browser "$URL" ;;
  stop)
    stop_server
    log "PAUL arrêté" ;;
  status)
    status_server ;;
  logs)
    if [ -f "$LOGFILE" ]; then tail -n 40 "$LOGFILE"; else log "aucun journal ($LOGFILE)"; fi ;;
  open)
    open_browser "$URL" ;;
  default)
    [ "$DO_BUILD" -eq 1 ] && build_paul
    [ "$DO_DEPLOY" -eq 1 ] && deploy_paul ;;
esac
