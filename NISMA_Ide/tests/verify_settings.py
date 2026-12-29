#!/usr/bin/env python3
"""Vérifie les réglages de PAUL (home des projets) et l'explorateur du home.

Démarre l'atelier (construction publique) sur un port libre avec PAUL_SETTINGS_FILE pointant
sur un fichier temporaire et un home temporaire contenant un projet de test : GET /api/settings
(home par défaut = NetBioDyn_Models du dépôt, version locale avec assistant compilé mais inactif sans configuration),
POST /api/settings (home valide, chemin relatif refusé, dossier inexistant refusé, retour au
défaut), /api/home/browse, /api/home/folder, /api/home/file et refus des chemins hors home.
L'interface servie contient l'onglet Réglages. Tout est supprimé à la fin.

Usage : python3 NISMA_Ide/tests/verify_settings.py [chemin/nisma-ide.dll]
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
import urllib.parse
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
    temp = pathlib.Path(tempfile.mkdtemp(prefix="paul-settings-"))
    settings_file = temp / "settings.json"
    home = temp / "home"
    project = home / "Projet_Test"
    project.mkdir(parents=True)
    (project / "Projet_Test.paul").write_text(
        '<?xml version="1.0" encoding="utf-8"?>\n'
        '<project id="Projet_Test" title="Projet test" script="test.ni">\n'
        '  <description>Description test</description>\n'
        '  <files><file name="test.ni" kind="script"/><file name="note.txt" kind="text"/></files>\n'
        '</project>\n', encoding="utf-8")
    (project / "test.ni").write_text('# declare\nmodel "test"\ngrid 10 10\n', encoding="utf-8")
    (project / "note.txt").write_text("bonjour home\n", encoding="utf-8")
    (project / "extra.png").write_bytes(b"\x89PNG\r\n\x1a\n")
    (project / "Sous").mkdir()
    second = home / "Second_Projet"
    second.mkdir()
    (second / "Second_Projet.paul").write_text(
        '<project id="Second_Projet" title="Second"><files/></project>', encoding="utf-8")

    port = free_port()
    base = f"http://127.0.0.1:{port}"
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    env["PAUL_SETTINGS_FILE"] = str(settings_file)
    log = tempfile.NamedTemporaryFile(prefix="nisma-settings-", suffix=".log", delete=False)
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
        check(status == 200, "/api/settings répond 200")
        settings = json.loads(body)
        check(pathlib.Path(settings["home"]).is_dir(), "home par défaut existant")
        check(settings["defaultHome"] == settings["home"], "home initial = home par défaut")
        check(settings["standalone"] is True, "version locale : standalone=true")
        check("assistant" in settings, "version locale : bloc assistant présent")
        check(settings["assistant"].get("apiKeySet") is False and
              settings["assistant"].get("enabled") is False,
              "assistant inactif sans URL ni modèle")
        status, body = request("/api/assistant/config")
        check(status == 200 and json.loads(body)["available"] is False,
              f"assistant compilé mais non configuré ({status})")

        status, body = post_json("/api/settings", {"home": str(home)})
        check(status == 200 and json.loads(body)["home"] == str(home), "home temporaire enregistré")
        check(settings_file.is_file(), "fichier de réglages créé hors du dépôt")
        if os.name != "nt":
            mode = stat.S_IMODE(settings_file.stat().st_mode)
            check(mode == 0o600, f"réglages en 600 (reçu {oct(mode)})")

        status, _ = post_json("/api/settings", {"home": "relatif/chemin"})
        check(status == 400, f"home relatif refusé 400 (reçu {status})")
        status, _ = post_json("/api/settings", {"home": str(temp / "absent")})
        check(status == 400, f"dossier inexistant refusé 400 (reçu {status})")
        status, _ = post_json("/api/settings", {"home": str(home)})
        check(status == 200, "home valide réenregistré")

        status, body = request("/api/home/browse")
        check(status == 200, "/api/home/browse répond 200")
        data = json.loads(body)
        check(data["path"] == "" and data.get("location") == str(home) and data.get("parent") is not None,
              "racine du home (remontée possible au-delà)")
        names = {entry["name"]: entry for entry in data["entries"]}
        check("Projet_Test" in names and names["Projet_Test"]["project"] is True,
              "Projet_Test listé comme projet PAUL")
        check(names.get("Second_Projet", {}).get("project") is True, "Second_Projet listé comme projet")

        status, body = request("/api/home/browse?path=Projet_Test")
        data = json.loads(body)
        check(status == 200 and data["path"] == "Projet_Test" and data["hasProject"] is True,
              "browse dans Projet_Test")
        check(data["parent"] == str(home), "parent de Projet_Test = home")
        check(any(e["name"] == "Sous" for e in data["entries"]), "sous-dossier visible")

        status, body = request("/api/home/folder?path=Projet_Test")
        payload = json.loads(body)
        check(status == 200 and payload["ok"], "/api/home/folder répond 200")
        meta = payload["project"]
        check(meta["title"] == "Projet test" and meta["script"] == "test.ni", "métadonnées du descripteur")
        check(meta["local"] is True and meta["homePath"] == "Projet_Test", "projet marqué home/local")
        files = {item["name"]: item for item in meta["files"]}
        check(files.get("test.ni", {}).get("kind") == "script", "test.ni déclaré script")
        check(files.get("note.txt", {}).get("kind") == "text", "note.txt déclaré text")
        check(files.get("extra.png", {}).get("kind") == "image", "extra.png non déclaré classé image")
        check("Projet_Test.paul" not in files, "le descripteur n'est pas listé comme fichier")

        status, body = request("/api/home/file?path=Projet_Test&name=note.txt")
        check(status == 200 and body.decode("utf-8") == "bonjour home\n", "fichier du home servi")
        status, body = request("/api/home/file?path=Projet_Test&name=note.txt", method="PUT",
                               data=json.dumps({"content": "bonjour home modifié\n"}).encode(),
                               headers={"Content-Type": "application/json"})
        check(status == 200, f"enregistrement home ({status}) : {body[:160]!r}")
        check((home / "Projet_Test" / "note.txt").read_text(encoding="utf-8") == "bonjour home modifié\n",
              "note.txt du home modifié sur disque")
        status, _ = request("/api/home/file?path=Projet_Test&name=absent.txt", method="PUT",
                            data=json.dumps({"content": "x"}).encode(),
                            headers={"Content-Type": "application/json"})
        check(status == 404, f"enregistrement home d'un fichier absent refusé 404 (reçu {status})")
        status, _ = request("/api/home/file?path=Projet_Test&name=../Projet_Test.paul")
        check(status in (400, 404), "nom de fichier avec chemin refusé")
        status, _ = request("/api/home/browse?path=../")
        check(status == 200, "remontée au-delà du home autorisée (browse)")
        status, _ = request("/api/home/folder?path=..")
        check(status == 400, "dossier sans descripteur refusé")
        status, body = request("/api/home/browse?path=" + urllib.parse.quote(str(temp)))
        check(status == 200 and json.loads(body).get("location") == str(temp),
              "chemin absolu hors home autorisé")

        status, body = post_json("/api/settings", {"home": ""})
        check(status == 200 and json.loads(body)["home"] == settings["defaultHome"],
              "home vide = retour au home par défaut")

        status, html = request("/")
        page = html.decode("utf-8")
        check('id="tab-settings"' in page and "Réglages" in page, "onglet Réglages présent")
        check('id="browse-dialog"' in page, "explorateur du home présent")

        print(f"OK réglages PAUL : {checks} contrôles")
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
