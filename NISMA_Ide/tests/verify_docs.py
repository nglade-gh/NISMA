#!/usr/bin/env python3
"""Contrôles de la documentation consultable par l'assistant (NISMA et NetBioDyn)."""
import json
import os
import pathlib
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[2]
DLL = ROOT / "NISMA_Ide" / "bin" / "Debug" / "net8.0" / "nisma-ide.dll"
DOTNET = os.environ.get("DOTNET", "/workspace/dotnet/dotnet")
checks = []
failures = []


def check(condition, label):
    checks.append(label)
    if condition:
        print("  ok  " + label)
    else:
        failures.append(label)
        print("  FAIL " + label)


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def get(base, path):
    try:
        with urllib.request.urlopen(base + path, timeout=20) as response:
            return response.status, response.read().decode("utf-8")
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode("utf-8")


def post(base, path, payload):
    request = urllib.request.Request(base + path, method="POST",
        headers={"Content-Type": "application/json"},
        data=json.dumps(payload).encode("utf-8"))
    try:
        with urllib.request.urlopen(request, timeout=20) as response:
            return response.status, response.read().decode("utf-8")
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode("utf-8")


def main():
    if not DLL.is_file():
        sys.exit(f"ECHEC : binaire introuvable : {DLL}")
    port = free_port()
    base = f"http://127.0.0.1:{port}"
    temp = pathlib.Path(tempfile.mkdtemp(prefix="paul-docs-"))
    env = os.environ.copy()
    env.update({
        "ASPNETCORE_URLS": base,
        "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT": "1",
        "PAUL_SETTINGS_FILE": str(temp / "settings.json"),
    })
    for key in ("NISMA_ASSISTANT_URL", "NISMA_ASSISTANT_MODEL", "NISMA_ASSISTANT_API_KEY",
                "NISMA_ASSISTANT_ENABLED", "PAUL_NF_ROOT"):
        env.pop(key, None)
    log_path = temp / "server.log"
    log = open(log_path, "wb")
    proc = subprocess.Popen([DOTNET, str(DLL)], cwd=str(ROOT / "NISMA_Ide"), env=env,
        stdout=log, stderr=subprocess.STDOUT)
    try:
        for _ in range(160):
            if proc.poll() is not None:
                break
            try:
                status, _ = get(base, "/api/health")
                if status == 200:
                    break
            except Exception:
                time.sleep(0.25)
        if proc.poll() is not None:
            sys.exit("ECHEC : serveur arrêté : " + log_path.read_text(errors="replace")[-1500:])

        status, body = get(base, "/api/docs")
        catalog = json.loads(body) if status == 200 else {}
        docs = catalog.get("docs") or []
        ids = {doc.get("id") for doc in docs}
        expected = {
            "nisma/guide", "nisma/langage", "nisma/glossaire",
            "nisma/tutoriels/01-premier-modele", "nisma/docs/projets-recherche",
            "nf/readme", "nf/project-documentation", "nf/geometry", "nf/mesures", "nf/aide",
        }
        check(status == 200 and catalog.get("ok") is True and expected <= ids,
              f"catalogue NISMA et NetBioDyn complet ({len(ids)} documents)")
        sources = {doc.get("source") for doc in docs}
        check(sources == {"NISMA", "NetBioDyn"}, f"sources NISMA et NetBioDyn ({sources})")
        check(all(doc.get("title") and doc.get("chars", 0) > 0 for doc in docs),
              "chaque document a un titre et une taille")

        status, body = post(base, "/api/docs/read", {"id": "nisma/langage", "limit": 1500})
        data = json.loads(body) if status == 200 else {}
        content = data.get("content") or ""
        check(status == 200 and data.get("ok") is True and 0 < len(content) <= 1500 and
              data.get("totalChars", 0) > 1500 and data.get("nextOffset") == len(content) and
              data.get("source") == "NISMA",
              f"lecture paginée de la référence NISMA ({len(content)}/{data.get('totalChars')})")
        status, body = post(base, "/api/docs/read", {
            "id": "nisma/langage", "offset": data.get("nextOffset"), "limit": 500})
        data2 = json.loads(body) if status == 200 else {}
        check(status == 200 and data2.get("offset") == data.get("nextOffset") and
              len(data2.get("content") or "") == 500 and data2.get("content") != content[:500],
              "suite de la lecture avec nextOffset")

        status, body = post(base, "/api/docs/read", {"id": "nf/geometry", "limit": 1000})
        data = json.loads(body) if status == 200 else {}
        check(status == 200 and data.get("source") == "NetBioDyn" and
              len(data.get("content") or "") > 100,
              "lecture d'un document NetBioDyn")

        status, body = post(base, "/api/docs/read", {"id": "nf/aide", "limit": 4000})
        data = json.loads(body) if status == 200 else {}
        content = data.get("content") or ""
        check(status == 200 and "NetBioDyn" in content and "<html" not in content.lower() and
              "font-family" not in content,
              "aide HTML NetBioDyn convertie en texte lisible")

        status, body = post(base, "/api/docs/search", {"query": "seuil", "source": "nisma", "limit": 8})
        data = json.loads(body) if status == 200 else {}
        matches = data.get("matches") or []
        check(status == 200 and data.get("ok") is True and len(matches) > 0 and
              all(m.get("source") == "NISMA" and m.get("id") and m.get("line", 0) > 0 and
                  "seuil" in (m.get("snippet") or "").lower() for m in matches),
              f"recherche filtrée NISMA ({len(matches)} résultat(s))")
        status, body = post(base, "/api/docs/search", {"query": "NetBioDyn", "source": "netbiodyn", "limit": 5})
        data = json.loads(body) if status == 200 else {}
        matches = data.get("matches") or []
        check(status == 200 and 0 < len(matches) <= 5 and
              all(m.get("source") == "NetBioDyn" for m in matches),
              f"recherche filtrée NetBioDyn ({len(matches)} résultat(s))")

        status, body = post(base, "/api/docs/read", {"id": "inconnu/doc"})
        check(status == 400 and "inconnue" in body, "document inconnu refusé")
        status, body = post(base, "/api/docs/read", {"id": "../README.md"})
        check(status == 400, "tentative de chemin hors catalogue refusée")
        status, body = post(base, "/api/docs/search", {"query": "x"})
        check(status == 400, "requête de recherche trop courte refusée")
        status, body = post(base, "/api/docs/search", {"query": "NISMA", "source": "ailleurs"})
        check(status == 400, "source de recherche inconnue refusée")
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=8)
        except Exception:
            proc.kill()
        log.close()

    print(f"OK DOCS : {len(checks)} contrôles")
    if failures:
        print("ÉCHECS : " + " ; ".join(failures))
        sys.exit(1)


if __name__ == "__main__":
    main()
