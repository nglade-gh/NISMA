#!/usr/bin/env python3
"""Vérifie l'ajout de ressources à un projet PAUL depuis l'atelier.

Démarre l'atelier sur un port libre, crée un projet de test (POST /api/projects/create), lui
ajoute une ressource (POST /api/project/{id}/file, multipart), contrôle la copie dans le dossier
et la déclaration dans le descripteur .paul, le fichier servi, puis les refus : doublon (409),
chemin traversant (400), descripteur réservé (400), projet archivé (400). Le projet de test est
supprimé à la fin.

Usage : python3 NISMA_Ide/tests/verify_project_resources.py [chemin/nisma-ide.dll]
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
import uuid

ROOT = pathlib.Path(__file__).resolve().parents[2]
DEFAULT_DLL = ROOT / "NISMA_Ide" / "bin" / "Debug" / "net8.0" / "nisma-ide.dll"
def _models_projects():
    for candidate in (
        ROOT.parent / "Centyllion" / "NetBioDyn_Forever" / "NetBioDyn_Models" / "Projects",
        ROOT.parent / "NetBioDyn_Models" / "Projects",
    ):
        if candidate.is_dir():
            return candidate
    return ROOT.parent / "Centyllion" / "NetBioDyn_Forever" / "NetBioDyn_Models" / "Projects"


MODELS = _models_projects()


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def find_dotnet():
    for candidate in (os.environ.get("DOTNET"), "/workspace/dotnet/dotnet", shutil.which("dotnet")):
        if candidate and pathlib.Path(candidate).is_file():
            return candidate
    sys.exit("ECHEC : dotnet introuvable")


def multipart(field, filename, data, content_type="text/plain"):
    boundary = "----paul" + uuid.uuid4().hex
    body = (
        ("--" + boundary + "\r\n").encode()
        + ('Content-Disposition: form-data; name="' + field + '"; filename="' + filename + '"\r\n').encode()
        + ("Content-Type: " + content_type + "\r\n\r\n").encode()
        + data
        + ("\r\n--" + boundary + "--\r\n").encode()
    )
    return body, "multipart/form-data; boundary=" + boundary


def main():
    dll = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_DLL
    if not dll.is_file():
        sys.exit(f"ECHEC : binaire introuvable : {dll}")
    port = free_port()
    base = f"http://127.0.0.1:{port}"
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    log = tempfile.NamedTemporaryFile(prefix="nisma-resources-", suffix=".log", delete=False)
    proc = subprocess.Popen([find_dotnet(), str(dll)], cwd=str(ROOT / "NISMA_Ide"), env=env,
                            stdout=log, stderr=subprocess.STDOUT)
    checks = 0
    project_id = "paul-test-" + str(os.getpid())
    project_dir = MODELS / project_id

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

    def upload(pid, filename, data):
        body, content_type = multipart("file", filename, data)
        return request(f"/api/project/{pid}/file", method="POST", data=body,
                       headers={"Content-Type": content_type})

    try:
        deadline = time.time() + 40
        while time.time() < deadline and proc.poll() is None:
            try:
                if request("/api/health")[0] == 200:
                    break
            except Exception:
                time.sleep(0.2)

        status, _ = request("/api/projects")
        check(status == 200, "/api/projects répond 200")
        projects = json.loads(request("/api/projects")[1])["projects"]
        archived = next((p["id"] for p in projects if p.get("archived")), None)

        payload = json.dumps({"id": project_id, "title": "Test ressources", "description": "",
                              "script": "test.ni", "source": "# declare\nmodel \"test\"\ngrid 10 10\n"}).encode()
        status, body = request("/api/projects/create", method="POST", data=payload,
                               headers={"Content-Type": "application/json"})
        check(status == 201, f"création du projet de test ({status}) : {body[:200]!r}")
        descriptor = project_dir / (project_id + ".paul")
        check(descriptor.is_file(), "descripteur .paul créé")
        check(not (project_dir / (project_id + ".xml")).exists(), "aucun descripteur .xml créé")

        status, body = upload(project_id, "note.txt", "bonjour PAUL\n".encode())
        check(status == 201, f"ajout d'une ressource ({status}) : {body[:200]!r}")
        project = json.loads(body)["project"]
        files = {f["name"]: f for f in project["files"]}
        check("note.txt" in files and files["note.txt"]["kind"] == "text", "note.txt déclaré kind text")
        check((project_dir / "note.txt").read_text(encoding="utf-8") == "bonjour PAUL\n",
              "fichier copié dans le dossier du projet")
        check("note.txt" in descriptor.read_text(encoding="utf-8"), "note.txt déclaré dans le .paul")
        status, body = request(f"/api/project/{project_id}/file/note.txt")
        check(status == 200 and body.decode("utf-8") == "bonjour PAUL\n", "fichier servi par l'API")

        status, _ = upload(project_id, "note.txt", b"x")
        check(status == 409, f"doublon refusé 409 (reçu {status})")
        status, _ = upload(project_id, "../evade.txt", b"x")
        check(status == 400, f"chemin traversant refusé 400 (reçu {status})")
        check(not (MODELS / "evade.txt").exists() and not (project_dir.parent / "evade.txt").exists(),
              "aucun fichier écrit hors du projet")
        status, _ = upload(project_id, project_id + ".paul", b"x")
        check(status == 400, f"descripteur réservé refusé 400 (reçu {status})")
        if archived:
            status, _ = upload(archived, "x.txt", b"x")
            check(status == 400, f"projet archivé refusé 400 (reçu {status})")

        model_name = project_id + ".nbd2"
        status, body = request(f"/api/project/{project_id}/model", method="POST",
                               data=json.dumps({"name": model_name, "nbd2": '{"model":{},"simulation":{}}'}).encode(),
                               headers={"Content-Type": "application/json"})
        check(status == 201, f"écriture du modèle ({status}) : {body[:200]!r}")
        check((project_dir / model_name).is_file(), "modèle .nbd2 écrit dans le dossier du projet")
        project = json.loads(body)["project"]
        files = {f["name"]: f for f in project["files"]}
        check(model_name in files and files[model_name]["kind"] == "model", "modèle déclaré kind model")
        check(model_name in descriptor.read_text(encoding="utf-8"), "modèle déclaré dans le .paul")
        status, body = request(f"/api/project/{project_id}/file/{model_name}")
        check(status == 200 and "simulation" in body.decode("utf-8"), "modèle servi par l'API")
        status, _ = request(f"/api/project/{project_id}/model", method="POST",
                            data=json.dumps({"name": "x.txt", "nbd2": "{}"}).encode(),
                            headers={"Content-Type": "application/json"})
        check(status == 400, f"nom de modèle non .nbd2 refusé 400 (reçu {status})")
        status, _ = request(f"/api/project/{project_id}/model", method="POST",
                            data=json.dumps({"name": "../evade.nbd2", "nbd2": "{}"}).encode(),
                            headers={"Content-Type": "application/json"})
        check(status == 400, f"chemin de modèle refusé 400 (reçu {status})")
        check(not (MODELS / "evade.nbd2").exists(), "aucun modèle écrit hors du projet")

        # enregistrement du texte d'un fichier existant du projet
        put_body = json.dumps({"content": "bonjour PAUL modifié\n"}).encode()
        status, body = request(f"/api/project/{project_id}/file/note.txt", method="PUT", data=put_body,
                               headers={"Content-Type": "application/json"})
        check(status == 200, f"enregistrement de note.txt ({status}) : {body[:200]!r}")
        check((project_dir / "note.txt").read_text(encoding="utf-8") == "bonjour PAUL modifié\n",
              "note.txt modifié sur disque")
        status, body = request(f"/api/project/{project_id}/file/note.txt")
        check(status == 200 and body.decode("utf-8") == "bonjour PAUL modifié\n", "note.txt relu par l'API")
        status, _ = request(f"/api/project/{project_id}/file/absent.txt", method="PUT",
                            data=put_body, headers={"Content-Type": "application/json"})
        check(status == 404, f"enregistrement d'un fichier absent refusé 404 (reçu {status})")
        status, _ = request(f"/api/project/{project_id}/file/{project_id}.paul", method="PUT",
                            data=put_body, headers={"Content-Type": "application/json"})
        check(status == 400, f"enregistrement du descripteur refusé 400 (reçu {status})")
        status, _ = request(f"/api/project/{project_id}/file/note.txt", method="PUT",
                            data=json.dumps({}).encode(), headers={"Content-Type": "application/json"})
        check(status == 400, f"contenu manquant refusé 400 (reçu {status})")

        print(f"OK ressources PAUL : {checks} contrôles (projet de test {project_id})")
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=10)
        except Exception:
            proc.kill()
        log.close()
        if project_dir.is_dir():
            shutil.rmtree(project_dir, ignore_errors=True)


if __name__ == "__main__":
    main()
