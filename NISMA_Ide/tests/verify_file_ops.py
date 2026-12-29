#!/usr/bin/env python3
"""Vérifie les opérations fichiers de PAUL : création, duplication, déplacement, suppression,
sous-dossiers, et la configuration des types de fichiers.

Teste l'API home (dossier temporaire) puis l'API projet (projet temporaire dans Projects/),
contrôle les fichiers sur disque, les descripteurs .paul et les refus (descripteur protégé,
type .nbd2 éditable, JSON invalide).

Usage : python3 NISMA_Ide/tests/verify_file_ops.py [chemin/nisma-ide.dll]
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


class Api:
    def __init__(self, base):
        self.base = base
        self.checks = 0

    def call(self, method, path, payload=None, expect=200):
        data = None
        headers = {}
        if payload is not None:
            data = json.dumps(payload).encode()
            headers["Content-Type"] = "application/json"
        request = urllib.request.Request(self.base + path, data=data, headers=headers, method=method)
        try:
            with urllib.request.urlopen(request) as response:
                status = response.status
                body = response.read()
        except urllib.error.HTTPError as error:
            status = error.code
            body = error.read()
        text = body.decode("utf-8", "replace")
        if status != expect and not (expect == 200 and status == 201):
            raise AssertionError(f"{method} {path} : HTTP {status} attendu {expect} — {text[:300]}")
        try:
            parsed = json.loads(text) if text and text[0] in "{[" else None
        except Exception:
            parsed = None
        return parsed

    def check(self, label, condition, detail=""):
        if not condition:
            raise AssertionError("ECHEC : " + label + (" — " + detail if detail else ""))
        self.checks += 1


def connect(base, seconds=25):
    end = time.time() + seconds
    while time.time() < end:
        try:
            with urllib.request.urlopen(base + "/api/health", timeout=1):
                return
        except Exception:
            time.sleep(0.2)
    sys.exit("ECHEC : l'atelier n'a pas démarré")


def main():
    dll = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_DLL
    if not dll.is_file():
        sys.exit(f"ECHEC : binaire introuvable : {dll}")
    work = pathlib.Path(tempfile.mkdtemp(prefix="paul-fileops-"))
    home = work / "home"
    project = home / "TestProj"
    project.mkdir(parents=True)
    descriptor = project / "TestProj.paul"
    descriptor.write_text('<?xml version="1.0" encoding="utf-8"?>\n'
                          '<project id="TestProj" script="main.ni" title="Test">\n'
                          '  <description>Projet de test</description>\n'
                          '  <files>\n'
                          '    <file name="main.ni" kind="script"/>\n'
                          '  </files>\n'
                          '</project>\n', encoding="utf-8")
    (project / "main.ni").write_text("# test\n", encoding="utf-8")
    settings_file = work / "settings.json"
    settings_file.write_text(json.dumps({"home": str(home)}), encoding="utf-8")

    port = free_port()
    base = f"http://127.0.0.1:{port}"
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = base
    env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
    env["PAUL_SETTINGS_FILE"] = str(settings_file)
    log = tempfile.NamedTemporaryFile(prefix="paul-fileops-", suffix=".log", delete=False)
    proc = subprocess.Popen([find_dotnet(), str(dll)], cwd=str(ROOT / "NISMA_Ide"), env=env,
                            stdout=log, stderr=subprocess.STDOUT)
    api = Api(base)
    project_id = "paul-fileops-" + str(os.getpid())
    project_api_dir = MODELS / project_id
    try:
        connect(base)

        # --- types de fichiers
        types = api.call("GET", "/api/filetypes")
        content = types.get("content", "")
        api.check("types par défaut servis", types.get("isDefault") is True and '"markdown"' in content)
        api.check("extensions md/puml déclarées", '".md"' in content and '".puml"' in content)
        custom = {"types": [
            {"id": "markdown", "label": "Markdown", "extensions": [".md"], "language": "markdown",
             "kind": "documentation", "editable": True, "wysiwyg": True, "template": "# Nouveau\n"},
            {"id": "memo", "label": "Mémo", "extensions": [".memo"], "language": "markdown",
             "kind": "documentation", "editable": True, "template": "Memo\n"},
        ]}
        saved_types = api.call("PUT", "/api/filetypes", {"content": json.dumps(custom)})
        api.check("types utilisateur enregistrés", saved_types.get("isDefault") is False)
        api.check("fichier filetypes créé", pathlib.Path(saved_types["path"]).is_file())
        bad = api.call("PUT", "/api/filetypes", {"content": '{"types": [{"id":"model","extensions":[".nbd2"],"editable":true}]}'}, expect=400)
        api.check("refus .nbd2 éditable", "nbd2" in (bad or {}).get("error", ""))
        bad_format = api.call("PUT", "/api/filetypes", {"content": "pas du json"}, expect=400)
        api.check("refus JSON invalide", bool(bad_format.get("error")))
        reset = api.call("DELETE", "/api/filetypes")
        api.check("retour aux types par défaut", reset.get("isDefault") is True and reset.get("ok") is True)

        # --- opérations home
        folder = api.call("GET", "/api/home/folder?path=TestProj")
        api.check("projet home listé", folder["project"]["id"] == "TestProj" and
                  [f["name"] for f in folder["project"]["files"]] == ["main.ni"])
        api.check("dossiers vides au départ", folder["project"]["directories"] == [])

        made = api.call("POST", "/api/home/folder", {"path": "TestProj", "name": "docs"})
        api.check("sous-dossier créé (API)", "docs" in made["project"]["directories"])
        api.check("sous-dossier créé (disque)", (project / "docs").is_dir())
        api.call("POST", "/api/home/folder", {"path": "TestProj", "name": "docs/sub"})

        created = api.call("POST", "/api/home/create", {"path": "TestProj", "name": "docs/notes.md",
                                                         "content": "# Notes\n\nBonjour.\n"})
        names = sorted(f["name"] for f in created["project"]["files"])
        api.check("fichier imbriqué créé", "docs/notes.md" in names and "docs/sub" in created["project"]["directories"])
        api.check("contenu écrit sur disque", (project / "docs" / "notes.md").read_text(encoding="utf-8").startswith("# Notes"))
        api.call("POST", "/api/home/create", {"path": "TestProj", "name": "report.xml",
                                              "content": "<report/>\n"})
        api.call("POST", "/api/home/create", {"path": "TestProj", "name": "TestProj.paul",
                                              "content": "<project/>"}, expect=400)

        before_dup = api.call("GET", "/api/home/folder?path=TestProj")["project"]["files"]
        dup = api.call("POST", "/api/home/duplicate", {"path": "TestProj", "name": "docs/notes.md"})
        dup_names = sorted(f["name"] for f in dup["project"]["files"])
        api.check("duplication créée", len(dup_names) == len(before_dup) + 1 and
                  "docs/notes-copie.md" in dup_names, str(dup_names))
        api.check("contenu dupliqué identique",
                  (project / "docs" / "notes-copie.md").read_text(encoding="utf-8") == "# Notes\n\nBonjour.\n")

        moved = api.call("POST", "/api/home/move", {"path": "TestProj", "source": "docs/notes.md", "target": ""})
        moved_names = sorted(f["name"] for f in moved["project"]["files"])
        api.check("déplacement vers racine", "notes.md" in moved_names and "docs/notes.md" not in moved_names)
        api.check("fichier déplacé sur disque", (project / "notes.md").is_file() and not (project / "docs" / "notes.md").exists())

        moved2 = api.call("POST", "/api/home/move", {"path": "TestProj", "source": "report.xml", "target": "docs"})
        api.check("déplacement vers sous-dossier", "docs/report.xml" in [f["name"] for f in moved2["project"]["files"]])
        api.call("POST", "/api/home/move", {"path": "TestProj", "source": "docs", "target": "docs/sub"}, expect=400)

        saved = api.call("PUT", "/api/home/file?path=TestProj&name=docs/report.xml", {"content": "<report version=\"2\"/>\n"})
        api.check("enregistrement fichier", (project / "docs" / "report.xml").read_text(encoding="utf-8").strip() == '<report version="2"/>')
        api.call("PUT", "/api/home/file?path=TestProj&name=TestProj.paul", {"content": "<x/>"}, expect=400)
        api.call("PUT", "/api/home/file?path=TestProj&name=missing.txt", {"content": "x"}, expect=404)

        renamed = api.call("POST", "/api/home/rename", {"path": "TestProj", "name": "notes.md", "newName": "notes-renomme.md"})
        api.check("renommage fichier", (project / "notes-renomme.md").is_file() and not (project / "notes.md").exists() and
                  "notes-renomme.md" in [f["name"] for f in renamed["project"]["files"]])
        api.call("POST", "/api/home/rename", {"path": "TestProj", "name": "main.ni", "newName": "x.ni"}, expect=400)
        api.call("POST", "/api/home/rename", {"path": "TestProj", "name": "notes-renomme.md", "newName": "TestProj.paul"}, expect=400)

        deleted = api.call("DELETE", "/api/home/file?path=TestProj&name=docs/report.xml")
        api.check("retrait fichier (conservé sur disque, hors projet)",
                  (project / "docs" / "report.xml").is_file() and
                  "docs/report.xml" not in [f["name"] for f in deleted["project"]["files"]])
        (project / "docs" / "sub" / "deep.txt").write_text("x", encoding="utf-8")
        deleted_folder = api.call("DELETE", "/api/home/folder?path=TestProj&name=docs")
        api.check("retrait dossier (hors projet, contenu conservé)", not (project / "docs").exists() and
                  any((project / ".removed").rglob("report.xml")))
        api.check("retrait dossier (descripteur)", "docs" not in deleted_folder["project"]["directories"] and
                  not any(f["name"].startswith("docs/") for f in deleted_folder["project"]["files"]))
        api.call("DELETE", "/api/home/folder?path=TestProj&name=TestProj.paul", expect=404)
        api.check("script toujours présent", (project / "main.ni").is_file())

        # --- liens URL et liens symboliques (home)
        linked = api.call("POST", "/api/home/link", {"path": "TestProj", "name": "Article", "url": "https://example.org/doc"})
        api.check("lien URL ajouté", [l["name"] for l in linked["project"].get("links", [])] == ["Article"])
        api.check("lien URL dans le descripteur", "https://example.org/doc" in descriptor.read_text(encoding="utf-8"))
        api.call("POST", "/api/home/link", {"path": "TestProj", "name": "Mauvais", "url": "javascript:alert(1)"}, expect=400)
        api.call("POST", "/api/home/link", {"path": "TestProj", "name": "Article", "url": "https://example.org/autre"}, expect=409)
        deleted_link = api.call("DELETE", "/api/home/link?path=TestProj&name=Article")
        api.check("lien URL supprimé", deleted_link["project"].get("links", []) == [])
        api.call("DELETE", "/api/home/link?path=TestProj&name=Article", expect=404)

        browse = api.call("GET", "/api/home/browse?path=TestProj")
        api.check("browse liste les fichiers", any(f["name"] == "main.ni" for f in browse.get("files", [])))
        api.check("browse signale le descripteur", any(f.get("descriptor") for f in browse.get("files", [])))
        entries_root = api.call("GET", "/api/home/browse")
        api.check("browse signale dossier projet + descripteur",
                  any(e["name"] == "TestProj" and e.get("project") and e.get("descriptor") == "TestProj.paul"
                      for e in entries_root.get("entries", [])))
        absolute = api.call("GET", "/api/home/browse?path=" + str(work))
        api.check("browse accepte un chemin absolu hors home", absolute.get("location") == str(work))
        outside_dir = work / "OutsideProj"
        outside_dir.mkdir()
        (outside_dir / "OutsideProj.paul").write_text(
            '<project id="OutsideProj" title="Hors home"><description></description><files></files></project>\n',
            encoding="utf-8")
        outside_project = api.call("GET", "/api/home/folder?path=" + str(outside_dir))
        api.check("dossier projet hors home ouvrable", outside_project["project"]["homePath"] == str(outside_dir))

        external = work / "source_lien.md"
        external.write_text("# Cible externe\n", encoding="utf-8")
        copied = api.call("POST", "/api/home/attach", {"path": "TestProj", "source": str(external),
                                                         "name": "copie.md", "symlink": False})
        api.check("attach copie fichier", (project / "copie.md").is_file() and not (project / "copie.md").is_symlink() and
                  (project / "copie.md").read_text(encoding="utf-8") == "# Cible externe\n" and
                  any(f["name"] == "copie.md" and not f.get("linked") for f in copied["project"]["files"]))
        attached = api.call("POST", "/api/home/attach", {"path": "TestProj", "source": str(external),
                                                           "name": "lien-attach.md", "symlink": True})
        api.check("attach lien symbolique", (project / "lien-attach.md").is_symlink() and
                  any(f["name"] == "lien-attach.md" and f.get("linked") for f in attached["project"]["files"]))
        sym = api.call("POST", "/api/home/symlink", {"path": "TestProj", "name": "lien.md", "target": str(external)})
        linked_files = [f for f in sym["project"]["files"] if f["name"] == "lien.md"]
        api.check("lien symbolique déclaré", len(linked_files) == 1 and linked_files[0].get("linked") is True and
                  linked_files[0].get("linkTarget") == str(external))
        api.check("lien symbolique sur disque", (project / "lien.md").is_symlink())
        api.call("PUT", "/api/home/file?path=TestProj&name=lien.md", {"content": "modif"}, expect=400)
        dup_link = api.call("POST", "/api/home/duplicate", {"path": "TestProj", "name": "lien.md"})
        api.check("duplication du lien symbolique", any(f["name"] == "lien-copie.md" and f.get("linked") for f in dup_link["project"]["files"]))
        api.call("DELETE", "/api/home/file?path=TestProj&name=lien.md")
        api.check("cible préservée après suppression du lien", external.read_text(encoding="utf-8") == "# Cible externe\n")
        api.call("DELETE", "/api/home/file?path=TestProj&name=lien-copie.md")

        # --- opérations projet (Projects/)
        created_project = api.call("POST", "/api/projects/create", {
            "id": project_id, "title": "Test opérations", "description": "temporaire",
            "script": "", "source": None})
        api.check("projet temporaire créé", created_project.get("ok") is True)
        api.check("sous-dossiers captures/ et exports/ créés",
                  (project_api_dir / "captures").is_dir() and (project_api_dir / "exports").is_dir())
        p_folder = api.call("POST", f"/api/project/{project_id}/folder", {"name": "figures"})
        api.check("dossier projet créé", "figures" in p_folder["project"]["directories"])
        p_file = api.call("POST", f"/api/project/{project_id}/create", {"name": "figures/plan.puml",
                                                                         "content": "@startuml\n@enduml\n"})
        api.check("fichier projet créé", "figures/plan.puml" in [f["name"] for f in p_file["project"]["files"]])
        api.check("fichier projet sur disque", (project_api_dir / "figures" / "plan.puml").is_file())
        p_dup = api.call("POST", f"/api/project/{project_id}/duplicate", {"name": "figures/plan.puml"})
        api.check("duplication projet", len(p_dup["project"]["files"]) >= 2)
        p_move = api.call("POST", f"/api/project/{project_id}/move", {"source": "figures/plan.puml", "target": ""})
        api.check("déplacement projet", "plan.puml" in [f["name"] for f in p_move["project"]["files"]])
        api.call("PUT", f"/api/project/{project_id}/file/plan.puml", {"content": "@startuml\nA -> B\n@enduml\n"})
        api.check("enregistrement fichier projet", "A -> B" in (project_api_dir / "plan.puml").read_text(encoding="utf-8"))
        api.call("DELETE", f"/api/project/{project_id}/file/plan.puml")
        api.check("retrait fichier projet conservé sur disque", (project_api_dir / "plan.puml").is_file())
        (project_api_dir / "figures" / "note.txt").write_text("note", encoding="utf-8")
        p_del = api.call("DELETE", f"/api/project/{project_id}/folder/figures")
        api.check("retrait dossier projet conservé dans .removed",
                  not (project_api_dir / "figures").exists() and
                  any((project_api_dir / ".removed").rglob("note.txt")) and
                  "figures" not in p_del["project"]["directories"])

        p_link = api.call("POST", f"/api/project/{project_id}/link", {"name": "Doc", "url": "https://example.org"})
        api.check("lien URL projet", [l["name"] for l in p_link["project"].get("links", [])] == ["Doc"])
        api.call("DELETE", f"/api/project/{project_id}/link?name=Doc")
        p_attach = api.call("POST", f"/api/project/{project_id}/attach", {"source": str(external),
                                                                          "name": "attache.md", "symlink": True})
        api.check("attach projet", any(f["name"] == "attache.md" and f.get("linked") for f in p_attach["project"]["files"]))
        api.call("DELETE", f"/api/project/{project_id}/file/attache.md")
        p_sym = api.call("POST", f"/api/project/{project_id}/symlink", {"name": "externe.txt", "target": str(external)})
        api.check("lien symbolique projet", any(f["name"] == "externe.txt" and f.get("linked") for f in p_sym["project"]["files"]))
        api.call("DELETE", f"/api/project/{project_id}/file/externe.txt")

        print(f"OK verify_file_ops : {api.checks} contrôles")
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=5)
        except subprocess.TimeoutExpired:
            proc.kill()
        shutil.rmtree(project_api_dir, ignore_errors=True)
        shutil.rmtree(work, ignore_errors=True)
        log.close()


if __name__ == "__main__":
    main()
