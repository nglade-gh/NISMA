#!/usr/bin/env python3
"""Vérifie les réglages de l'assistant IA dans la version locale (backend complet) de PAUL.

Démarre l'atelier local (binaire fourni en argument ou bin/Debug/net8.0/nisma-ide.dll,
construction par défaut avec NismaAssistant=true) avec PAUL_SETTINGS_FILE temporaire : GET /api/settings
expose standalone=true et un bloc assistant sans clé ; POST /api/settings enregistre point
d'API, modèle et clé (la clé n'est jamais renvoyée), active l'assistant (/api/assistant/config
et /api/session-config), la clé effacée ou un point d'API invalide sont contrôlés.

Usage : python3 NISMA_Ide/tests/verify_standalone_settings.py <chemin/nisma-ide.dll>
"""
import json
import os
import pathlib
import shutil
import socket
import stat
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
DEFAULT_DLL = ROOT / "NISMA_Ide" / "bin" / "Debug" / "net8.0" / "nisma-ide.dll"


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def find_dotnet():
    for candidate in (os.environ.get("DOTNET"), "/workspace/dotnet/dotnet", shutil.which("dotnet")):
        if candidate and pathlib.Path(candidate).is_file():
            return candidate
    sys.exit("ECHEC : dotnet introuvable")


def main():
    dll = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_DLL
    if not dll.is_file():
        sys.exit(f"ECHEC : binaire standalone introuvable : {dll}")
    temp = pathlib.Path(tempfile.mkdtemp(prefix="paul-standalone-settings-"))
    settings_file = temp / "settings.json"
    port = free_port()
    base = f"http://127.0.0.1:{port}"
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    env["PAUL_SETTINGS_FILE"] = str(settings_file)
    for key in ("NISMA_ASSISTANT_URL", "NISMA_ASSISTANT_MODEL", "NISMA_ASSISTANT_API_KEY",
                "NISMA_ASSISTANT_ENABLED"):
        env.pop(key, None)
    log = tempfile.NamedTemporaryFile(prefix="nisma-standalone-settings-", suffix=".log", delete=False)
    proc = subprocess.Popen([find_dotnet(), str(dll)], cwd=str(ROOT / "NISMA_Ide"), env=env,
                            stdout=log, stderr=subprocess.STDOUT)
    checks = 0

    def check(condition, message):
        nonlocal checks
        checks += 1
        if not condition:
            print("ECHEC :", message)
            raise SystemExit(1)

    def request(path, method="GET", data=None, headers=None):
        req = urllib.request.Request(base + path, data=data, method=method, headers=headers or {})
        try:
            with urllib.request.urlopen(req, timeout=15) as response:
                return response.status, response.read()
        except urllib.error.HTTPError as error:
            return error.code, error.read()

    def post_json(path, payload):
        return request(path, method="POST", data=json.dumps(payload).encode(),
                       headers={"Content-Type": "application/json"})

    try:
        deadline = time.time() + 40
        while time.time() < deadline and proc.poll() is None:
            try:
                if request("/api/health")[0] == 200:
                    break
            except Exception:
                time.sleep(0.2)

        status, body = request("/api/settings")
        settings = json.loads(body)
        check(status == 200 and settings["standalone"] is True, "standalone=true")
        assistant = settings.get("assistant") or {}
        check(assistant.get("apiKeySet") is False and assistant.get("enabled") is False,
              "assistant inactif sans URL ni modèle")
        check(assistant.get("maxTokens") == 4096,
              f"plafond de tokens par défaut 4096 (reçu {assistant.get('maxTokens')})")
        status, body = request("/api/assistant/config")
        check(status == 200 and json.loads(body)["available"] is False, "assistant non disponible")

        secret = "cle-secrete-de-test-123"
        status, body = post_json("/api/settings", {
            "assistantUrl": "http://127.0.0.1:9/v1",
            "assistantModel": "modele-test",
            "assistantApiKey": secret,
        })
        payload = json.loads(body)
        check(status == 200 and payload.get("ok") is True, f"assistant enregistré ({status})")
        check(secret.encode() not in body, "la clé n'est jamais renvoyée par l'API")
        check(payload["assistant"]["url"] == "http://127.0.0.1:9/v1" and
              payload["assistant"]["model"] == "modele-test", "URL et modèle enregistrés")
        check(payload["assistant"]["apiKeySet"] is True and payload["assistant"]["enabled"] is True,
              "clé présente et assistant actif")
        if os.name != "nt":
            mode = stat.S_IMODE(settings_file.stat().st_mode)
            check(mode == 0o600, f"fichier de réglages en 600 (reçu {oct(mode)})")

        status, body = request("/api/assistant/config")
        config = json.loads(body)
        check(status == 200 and config["available"] is True and config["model"] == "modele-test",
              "/api/assistant/config actif")
        status, body = request("/api/session-config")
        check(json.loads(body)["assistant"] is True, "session-config reflète l'assistant actif")

        status, body = post_json("/api/settings", {"assistantMaxTokens": 2048})
        payload = json.loads(body)
        check(status == 200 and payload["assistant"].get("maxTokens") == 2048,
              f"plafond de tokens enregistré ({status})")
        status, body = request("/api/assistant/config")
        check(json.loads(body).get("maxTokens") == 2048, "plafond exposé par /api/assistant/config")
        status, body = post_json("/api/settings", {"assistantMaxTokens": 10})
        check(status == 400 and "plafond" in json.loads(body).get("error", "").lower(),
              f"plafond trop bas refusé 400 ({status})")
        status, body = post_json("/api/settings", {"assistantMaxTokens": 0})
        payload = json.loads(body)
        check(status == 200 and payload["assistant"].get("maxTokens") == 4096,
              f"plafond remis au défaut ({status})")

        status, body = post_json("/api/settings", {"assistantUrl": "pas-une-url"})
        check(status == 400 and "URL" in json.loads(body).get("error", ""),
              f"URL invalide refusée 400 ({status})")

        status, body = post_json("/api/settings", {"clearAssistantApiKey": True})
        payload = json.loads(body)
        check(status == 200 and payload["assistant"]["apiKeySet"] is False, "clé effacée")
        check(payload["assistant"]["enabled"] is True, "assistant actif sans clé (modèle local)")
        check(secret.encode() not in settings_file.read_bytes(), "clé absente du fichier après effacement")

        status, body = post_json("/api/settings", {"assistantEnabled": False})
        check(status == 200 and json.loads(body)["assistant"]["enabled"] is False,
              "assistant désactivé explicitement")
        status, body = request("/api/session-config")
        check(json.loads(body)["assistant"] is False, "session-config reflète la désactivation")

        print(f"OK réglages assistant standalone : {checks} contrôles")
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=10)
        except Exception:
            proc.kill()
        log.close()
        shutil.rmtree(temp, ignore_errors=True)


if __name__ == "__main__":
    main()
