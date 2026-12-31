#!/usr/bin/env python3
"""Serveurs MCP stdio de PAUL. Aucun secret requis, aucune écriture."""
import json
import os
import stat
import sys
import urllib.parse
import urllib.request
from pathlib import Path

sys.path.insert(0,str(Path(__file__).resolve().parent))
from science import RUNNERS, compute, search_remote
PROVIDERS = ('google-drive', 'icloud', 'crossref', 'hal', 'github', 'gitlab', 'europe-pmc', 'openalex', 'zotero', 'uniprot', 'swissprot', 'chebi', 'biomodels', 'reactome', 'python', 'r', 'julia', 'cpp', 'dotnet')
TEXT = {".ni", ".nbd2", ".netbiodyn", ".paul", ".csv", ".tsv", ".txt", ".md",
        ".bib", ".ris", ".json", ".xml", ".py", ".r", ".jl", ".tex"}


def cloud_root(provider):
    configured = os.environ.get("PAUL_ICLOUD_DIR" if provider=="icloud" else "PAUL_GOOGLE_DRIVE_DIR")
    home = Path.home()
    if configured:
        roots = [Path(configured)]
    elif provider=="icloud":
        roots = [home / "iCloudDrive/PAUL",home / "Library/Mobile Documents/com~apple~CloudDocs/PAUL"]
    else:
        roots = [home / "Google Drive/PAUL",home / "GoogleDrive/PAUL"]
        roots += [account / name / "PAUL" for account in (home/"Library/CloudStorage").glob("GoogleDrive-*")
                  for name in ("My Drive","Mon Drive")]
    matches = [r for r in roots if r.is_absolute() and r.is_dir() and r.name=="PAUL"]
    if len(matches)!=1:
        raise ValueError("Choisissez un seul dossier synchronisé PAUL via PAUL_GOOGLE_DRIVE_DIR ou PAUL_ICLOUD_DIR.")
    root=matches[0]
    if any(p.is_symlink() or getattr(p,"is_junction",lambda:False)() for p in (root,*root.parents)):
        raise ValueError("Liens interdits.")
    return root


def safe_name(name):
    return name and not name.startswith(".") and "/" not in name and "\\" not in name and ":" not in name


def cloud(provider, name, args):
    root = cloud_root(provider)
    raw = args.get("path", "")
    parts = raw.split("/") if raw else []
    if not all(safe_name(p) for p in parts):
        raise ValueError("Chemin relatif attendu dans PAUL.")
    # Chaque composant est ouvert sans suivre les liens, même en cas de renommage concurrent.
    if os.name=="nt":
        item = root
        for part in parts:
            item = item / part
            if (item.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT) or not item.resolve().is_relative_to(root.resolve()):
                raise ValueError("Lien interdit.")
        if name=="list_folder":
            return {"entries":[p.name + ("/" if p.is_dir() else "") for p in item.iterdir()
              if safe_name(p.name) and not (p.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT)
              and (p.is_dir() or p.suffix.lower() in TEXT)][:200]}
        if not item.is_file() or item.stat().st_nlink!=1 or item.suffix.lower() not in TEXT:
            raise ValueError("Fichier texte requis.")
        with item.open("rb") as f: data=f.read(16001)
        return {"text":data[:16000].decode("utf-8","replace"), "truncated":len(data)>16000}
    flags = os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK
    fd = os.open(root, flags | os.O_DIRECTORY)
    try:
        for i, part in enumerate(parts):
            directory = i < len(parts) - 1 or name == "list_folder"
            nxt = os.open(part, flags | (os.O_DIRECTORY if directory else 0), dir_fd=fd)
            os.close(fd)
            fd = nxt
        if name == "list_folder":
            entries = []
            with os.scandir(fd) as items:
                for item in items:
                    if not safe_name(item.name) or item.is_symlink():
                        continue
                    if item.is_dir(follow_symlinks=False):
                        entries.append(item.name + "/")
                    elif item.is_file(follow_symlinks=False) and Path(item.name).suffix.lower() in TEXT:
                        entries.append(item.name)
                    if len(entries) >= 200:
                        break
            return {"entries": sorted(entries), "limit": 200}
        info = os.fstat(fd)
        if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or Path(raw).suffix.lower() not in TEXT:
            raise ValueError("Fichier texte ordinaire requis.")
        data = os.read(fd, 16001)
        return {"text": data[:16000].decode("utf-8", "replace"), "truncated": len(data) > 16000}
    finally:
        os.close(fd)


def search(provider, args):
    query = args["query"].strip()
    if not 1 <= len(query) <= 300:
        raise ValueError("Requête de 1 à 300 caractères attendue.")
    if provider not in ("hal","crossref"):
        return search_remote(provider,query)
    if provider == "crossref":
        base = "https://api.crossref.org/works?"
        params = {"query.bibliographic": query, "rows": 8, "select": "title,DOI,URL,published"}
    else:
        base = "https://api.archives-ouvertes.fr/search/?"
        params = {"q": query, "rows": 8, "wt": "json", "fl": "title_s,doiId_s,uri_s,producedDateY_i"}
    req = urllib.request.Request(base + urllib.parse.urlencode(params), headers={"User-Agent":"PAUL-NISMA/1.0"})
    with urllib.request.urlopen(req, timeout=12) as res:
        data = json.loads(res.read(512000))
    return data["message"]["items"] if provider == "crossref" else data["response"]["docs"]


def tools(provider):
    def tool(name, description, key, required=True):
        return {"name": name, "description": description,
                "annotations": {"readOnlyHint": provider not in RUNNERS},
                "inputSchema": {"type": "object", "properties": {key: {"type": "string"}},
                                "required": [key] if required else [], "additionalProperties": False}}
    if provider in RUNNERS:
        return [tool("run", "Calcul "+provider+" dans un conteneur temporaire sans réseau ni accès aux dossiers hôtes.", "code")]
    if provider in ("icloud", "google-drive"):
        return [tool("list_folder", "Lister le dossier synchronisé PAUL. Chemin relatif facultatif.", "path", False),
                tool("read_text", "Lire un texte du dossier PAUL synchronisé. Chemin relatif.", "path")]
    return [tool("search", "Recherche dans " + provider + " (8 résultats).", "query")]


def serve(provider):
    catalogue = tools(provider)
    for line in sys.stdin:
        ident = None
        try:
            msg = json.loads(line)
            if "id" not in msg:
                continue
            ident, method = msg["id"], msg["method"]
            params = msg.get("params", {})
            if method == "initialize":
                result = {"protocolVersion": params["protocolVersion"], "capabilities": {"tools": {}},
                          "serverInfo": {"name": "paul-" + provider, "version": "1.0"}}
            elif method == "ping":
                result = {}
            elif method == "tools/list":
                result = {"tools": catalogue}
            elif method == "tools/call" and params["name"] in {t["name"] for t in catalogue}:
                args = params.get("arguments", {})
                try:
                    value = compute(provider,args) if provider in RUNNERS else search(provider, args) if params["name"] == "search" else cloud(provider, params["name"], args)
                    result = {"content": [{"type": "text", "text": json.dumps(value, ensure_ascii=False)}]}
                except Exception as exc:
                    message = str(exc) if type(exc) is ValueError else "Ressource indisponible. Vérifiez le chemin, la synchronisation ou le réseau."
                    result = {"isError": True, "content": [{"type": "text", "text": message}]}
            else:
                raise ValueError()
            reply = {"result": result}
        except Exception:
            reply = {"error": {"code": -32602, "message": "Requête MCP invalide"}}
        print(json.dumps({"jsonrpc": "2.0", "id": ident, **reply}), flush=True)


if __name__ == "__main__" and sys.argv[1] in PROVIDERS:
    serve(sys.argv[1])
