#!/usr/bin/env python3
"""Vérifie le service de session liée NISMA : configuration, jeton, CORS et plafonds.

Démarre NISMA_Ide sur un port libre (variables d'environnement de test), puis exerce :
- GET /api/session-config (mode, origines normalisées) ;
- POST /api/handoff (origine refusée, champs manquants, plafonds, origine acceptée) ;
- GET /api/handoff/{id} (Origine absente ou fausse → 403, bonne origine → 200 + en-têtes CORS,
  jeton consommé une seule fois, jeton inconnu → 404) ;
- plafond de 200 jetons vivants → 429.

Usage : python3 NISMA_Ide/tests/verify_session.py [chemin/nisma-ide.dll]
Le binaire par défaut est NISMA_Ide/bin/Debug/net8.0/nisma-ide.dll (lancer dotnet build avant).
"""

import json
import os
import pathlib
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
DEFAULT_DLL = ROOT / "NISMA_Ide" / "bin" / "Debug" / "net8.0" / "nisma-ide.dll"
NF_ORIGIN = "http://127.0.0.1:8081"
OTHER_ORIGIN = "http://localhost:9999"


class Checker:
    def __init__(self):
        self.count = 0

    def check(self, condition, message):
        self.count += 1
        if not condition:
            print("ECHEC :", message)
            sys.exit(1)


def find_dotnet():
    for candidate in (os.environ.get("DOTNET"), "/workspace/dotnet/dotnet", shutil.which("dotnet")):
        if candidate and pathlib.Path(candidate).is_file():
            return candidate
    sys.exit("ECHEC : dotnet introuvable (définir DOTNET ou installer le SDK 8)")


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def header(headers, name):
    values = {k.lower(): v for k, v in headers.items()}
    return values.get(name.lower())


def main():
    dll = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_DLL
    if not dll.is_file():
        sys.exit(f"ECHEC : binaire introuvable : {dll} (lancer dotnet build NISMA.sln)")
    dotnet = find_dotnet()
    port = free_port()
    base = f"http://127.0.0.1:{port}"
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    # liste volontairement avec une barre finale : le service doit normaliser
    env["NISMA_ALLOWED_RETURN_ORIGINS"] = f"{NF_ORIGIN},{OTHER_ORIGIN}/"
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    log = tempfile.NamedTemporaryFile(prefix="nisma-session-", suffix=".log", delete=False)
    proc = subprocess.Popen(
        [dotnet, str(dll)], cwd=str(ROOT / "NISMA_Ide"), env=env,
        stdout=log, stderr=subprocess.STDOUT,
    )
    checker = Checker()

    def request(method, path, body=None, origin=None):
        data = None
        headers = {}
        if body is not None:
            data = json.dumps(body).encode("utf-8")
            headers["Content-Type"] = "application/json"
        if origin is not None:
            headers["Origin"] = origin
        req = urllib.request.Request(base + path, data=data, headers=headers, method=method)
        try:
            with urllib.request.urlopen(req, timeout=10) as resp:
                raw = resp.read().decode("utf-8")
                return resp.status, dict(resp.headers), json.loads(raw) if raw else None
        except urllib.error.HTTPError as error:
            raw = error.read().decode("utf-8")
            try:
                payload = json.loads(raw) if raw else None
            except ValueError:
                payload = raw
            return error.code, dict(error.headers), payload

    def post_handoff(payload):
        return request("POST", "/api/handoff", payload)

    try:
        deadline = time.time() + 40
        ready = False
        while time.time() < deadline:
            if proc.poll() is not None:
                break
            try:
                with urllib.request.urlopen(base + "/api/health", timeout=1) as resp:
                    if resp.status == 200:
                        ready = True
                        break
            except Exception:
                time.sleep(0.2)
        if not ready:
            proc.terminate()
            log.flush()
            print("ECHEC : le service n'a pas démarré :\n" + pathlib.Path(log.name).read_text(errors="replace")[-2000:])
            sys.exit(1)

        # --- configuration ---
        status, _, config = request("GET", "/api/session-config")
        checker.check(status == 200 and config.get("mode") == "service", "session-config : mode service")
        allowed = set(config.get("allowedReturnOrigins", []))
        checker.check(allowed == {NF_ORIGIN, OTHER_ORIGIN}, f"origines normalisées : {allowed}")
        checker.check("about" in config, "session-config : bloc about présent")

        # --- création de jeton : refus et plafonds ---
        valid_body = {
            "nbd2": "{\"model\":{}}",
            "source": "# declare\n",
            "session": "session-test",
            "target_origin": NF_ORIGIN,
            "summary": {"agents": 1},
            "notes": ["note-a"],
        }
        status, _, payload = post_handoff({**valid_body, "target_origin": "http://evil.example"})
        checker.check(status == 400 and payload.get("ok") is False, "POST origine non autorisée refusée")
        status, _, payload = post_handoff({**valid_body, "nbd2": ""})
        checker.check(status == 400, "POST nbd2 vide refusé")
        status, _, payload = post_handoff({**valid_body, "target_origin": ""})
        checker.check(status == 400, "POST target_origin vide refusé")
        status, _, payload = post_handoff({**valid_body, "source": "x" * 1_000_001})
        checker.check(status == 400, "POST source > 1 Mo refusée")
        status, _, payload = post_handoff({**valid_body, "nbd2": "x" * 5_000_001})
        checker.check(status == 400, "POST nbd2 > 5 Mo refusé")

        # --- jeton : aller-retour, CORS, usage unique ---
        status, _, payload = post_handoff(valid_body)
        checker.check(status == 200 and payload.get("ok") is True, "POST jeton accepté")
        token = payload.get("id", "")
        checker.check(len(token) == 48 and all(c in "0123456789abcdef" for c in token), "id de jeton : 48 héxadécimaux")

        status, _, _ = request("GET", f"/api/handoff/{token}")
        checker.check(status == 403, "GET sans Origin refusé")
        status, _, _ = request("GET", f"/api/handoff/{token}", origin="http://evil.example")
        checker.check(status == 403, "GET mauvaise origine refusé")
        status, headers, data = request("GET", f"/api/handoff/{token}", origin=NF_ORIGIN)
        checker.check(status == 200 and data.get("ok") is True, "GET bonne origine accepté")
        checker.check(header(headers, "Access-Control-Allow-Origin") == NF_ORIGIN, "en-tête Access-Control-Allow-Origin exact")
        checker.check("no-store" in (header(headers, "Cache-Control") or ""), "Cache-Control no-store")
        checker.check("origin" in (header(headers, "Vary") or "").lower(), "Vary: Origin")
        checker.check(data.get("nbd2") == valid_body["nbd2"], "nbd2 restitué")
        checker.check(data.get("source") == valid_body["source"], "source restituée")
        checker.check(data.get("session") == valid_body["session"], "session restituée")
        checker.check(data.get("summary") == valid_body["summary"], "summary restitué")
        checker.check(data.get("notes") == valid_body["notes"], "notes restituées")
        status, _, _ = request("GET", f"/api/handoff/{token}", origin=NF_ORIGIN)
        checker.check(status == 404, "jeton consommé une seule fois")
        status, _, _ = request("GET", "/api/handoff/" + "0" * 48, origin=NF_ORIGIN)
        checker.check(status == 404, "jeton inconnu → 404")

        # une origine cible avec barre finale est normalisée et fonctionne avec l'autre origine
        status, _, payload = post_handoff({**valid_body, "target_origin": OTHER_ORIGIN + "/"})
        checker.check(status == 200 and payload.get("ok") is True, "target_origin normalisée (barre finale)")
        status, _, data = request("GET", f"/api/handoff/{payload['id']}", origin=OTHER_ORIGIN)
        checker.check(status == 200 and data.get("session") == valid_body["session"], "jeton OTHER_ORIGIN consommé par OTHER_ORIGIN")

        # --- plafond de 200 jetons vivants ---
        created = []
        for i in range(200):
            status, _, payload = post_handoff({**valid_body, "session": f"cap-{i}"})
            checker.check(status == 200, f"plafond : création {i + 1}/200")
            created.append(payload["id"])
        status, _, payload = post_handoff({**valid_body, "session": "cap-200"})
        checker.check(status == 429, "201e jeton vivant refusé (429)")
        status, _, _ = request("GET", f"/api/handoff/{created[0]}", origin=NF_ORIGIN)
        checker.check(status == 200, "plafond : un jeton libéré se consomme")
        status, _, payload = post_handoff({**valid_body, "session": "cap-201"})
        checker.check(status == 200 and payload.get("ok") is True, "place libérée → nouveau jeton accepté")

        print(f"OK session NISMA : {checker.count} contrôles")
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=5)
        except subprocess.TimeoutExpired:
            proc.kill()
        log.close()
        try:
            os.unlink(log.name)
        except OSError:
            pass


if __name__ == "__main__":
    main()
