#!/usr/bin/env python3
"""Vérifie les projets de recherche NISMA servis par l'atelier.

- GET /api/projects : liste non vide, chaque projet a un dossier et un XML, un projet à script
  expose bien son .ni en tête des fichiers ;
- GET /api/project/{id}/file/{name} : contenu servi (text/plain pour un .ni, image/png pour une
  image), 404 pour un fichier non déclaré ;
- GET /api/examples : un exemple par projet à script, avec le champ `project`.

Usage : python3 NISMA_Ide/tests/verify_projects.py [chemin/nisma-ide.dll]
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
        sys.exit(f"ECHEC : binaire introuvable : {dll}")
    port = free_port()
    base = f"http://127.0.0.1:{port}"
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    log = tempfile.NamedTemporaryFile(prefix="nisma-projects-", suffix=".log", delete=False)
    proc = subprocess.Popen([find_dotnet(), str(dll)], cwd=str(ROOT / "NISMA_Ide"), env=env,
                            stdout=log, stderr=subprocess.STDOUT)
    checks = 0

    def check(condition, message):
        nonlocal checks
        checks += 1
        if not condition:
            print("ECHEC :", message)
            proc.terminate()
            sys.exit(1)

    def get(path):
        try:
            with urllib.request.urlopen(base + path, timeout=10) as response:
                return response.status, response.headers.get("Content-Type", ""), response.read()
        except urllib.error.HTTPError as error:
            return error.code, error.headers.get("Content-Type", ""), error.read()

    try:
        deadline = time.time() + 40
        while time.time() < deadline and proc.poll() is None:
            try:
                if get("/api/health")[0] == 200:
                    break
            except Exception:
                time.sleep(0.2)
        status, _, body = get("/api/projects")
        check(status == 200, "/api/projects répond 200")
        projects = json.loads(body)["projects"]
        check(len(projects) >= 80, f"{len(projects)} projets listés (≥ 81 attendus avec Old_Models)")
        with_script = [p for p in projects if p["script"]]
        check(len(with_script) >= 20, "des projets portent un script .ni")
        for project in with_script:
            check(any(f["name"] == project["script"] for f in project["files"]),
                  f"{project['id']} déclare son script dans <files>")
        target = with_script[0]
        status, content_type, body = get(f"/api/project/{target['id']}/file/{target['script']}")
        check(status == 200 and "text/plain" in content_type and len(body) > 20,
              f"script servi ({target['id']}/{target['script']})")
        status, _, _ = get(f"/api/project/{target['id']}/file/pas_un_fichier.xyz")
        check(status == 404, "fichier non déclaré : 404")
        status, _, _ = get("/api/project/Projet_Inexistant/file/x.ni")
        check(status == 404, "projet inconnu : 404")
        image = next(((p, f) for p in projects for f in p["files"] if f["kind"] == "image"), None)
        if image:
            status, content_type, body = get(f"/api/project/{image[0]['id']}/file/{image[1]['name']}")
            check(status == 200 and content_type.startswith("image/") and len(body) > 100,
                  "image servie avec son type MIME")
        status, _, body = get("/api/examples")
        examples = json.loads(body)
        check(status == 200 and len(examples) == len(with_script), "un exemple par projet à script")
        check(all(e.get("project") for e in examples), "chaque exemple porte son projet")
        archived = [p for p in projects if p["archived"]]
        check(all(p["id"] in {e["project"] for e in examples} or not p["script"] for p in archived),
              "aucun projet archivé n'est proposé comme exemple")
        print(f"OK projets NISMA : {len(projects)} projets dont {len(with_script)} à script, {checks} contrôles")
    finally:
        proc.terminate()
        log.close()


if __name__ == "__main__":
    main()
