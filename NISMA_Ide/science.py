"""Small stdio MCP adapters for PAUL. No query can choose a local path or a service URL."""
import json
import os
import shutil
import subprocess
import tempfile
import urllib.parse
import urllib.request

RUNNERS = {
    'python': ['python3','-I','-'],
    'r': ['Rscript','--vanilla','-'],
    'julia': ['julia','--startup-file=no','-'],
    'cpp': ['sh','-c','g++ -std=c++20 -x c++ - -o /tmp/a && /tmp/a'],
    'dotnet': ['sh','-c','cat >/tmp/program.cs && dotnet run --file /tmp/program.cs']
}


def compute(provider, args):
    src = args.get('code','')
    if not isinstance(src,str) or not 1 <= len(src) <= 20000:
        raise ValueError('Code vide ou trop long.')
    engine = shutil.which('podman') or shutil.which('docker')
    if not engine:
        raise ValueError('Docker ou Podman requis. Aucune exécution sur le système hôte.')
    image = os.environ.get('PAUL_SCIENCE_IMAGE','paul-science:local')
    cmd = [engine,'run','--rm','--pull=never','--network=none','--cap-drop=ALL','--security-opt=no-new-privileges',
           '--read-only','--tmpfs','/tmp:rw,exec,size=256m','--pids-limit=64','--user','65534:65534',
           '--cpus=1','--memory=768m','--env','HOME=/tmp','--env','DOTNET_CLI_TELEMETRY_OPTOUT=1',
           '-w','/tmp','-i',image,'timeout','25',*RUNNERS[provider]]
    with tempfile.TemporaryFile() as output:
        result = subprocess.run(cmd,input=src.encode(),stdout=output,stderr=subprocess.STDOUT,timeout=35)
        output.seek(0)
        return {'exitCode':result.returncode,'output':output.read(15000).decode('utf-8','replace')}


def search_remote(p,q):
    # Chaque service a une destination fixe, sans téléchargement arbitraire.
    uid = os.environ.get("PAUL_ZOTERO_USER","")
    endpoints = {
        'github': ('https://api.github.com/search/repositories',dict(q=q,per_page=6),'items'),
        'gitlab': ('https://gitlab.com/api/v4/projects',dict(search=q,per_page=6,simple='true'),''),
        'europe-pmc': ('https://www.ebi.ac.uk/europepmc/webservices/rest/search',dict(query=q,format='json',pageSize=6),'resultList.result'),
        'openalex': ('https://api.openalex.org/works',{'search':q,'per_page':6,'select':'id,title,doi,publication_year'},'results'),
        'zotero': ('https://api.zotero.org/users/'+uid+'/items/top',dict(q=q,limit=6),''),
        'chebi': ('https://www.ebi.ac.uk/ols4/api/search',dict(q=q,ontology='chebi',rows=6),'response.docs'),
        'biomodels': ('https://www.ebi.ac.uk/biomodels/search',dict(query=q,format='json',numResults=6),'models'),
        'reactome': ('https://reactome.org/ContentService/search/query',dict(query=q,rows=6),'results'),
        'uniprot': ('https://rest.uniprot.org/uniprotkb/search',dict(query=q,format='json',fields='accession,id,protein_name',size=6),'results'),
        'swissprot': ('https://rest.uniprot.org/uniprotkb/search',dict(query='('+q+') AND reviewed:true',format='json',fields='accession,id,protein_name',size=6),'results')
    }
    base, params, keys = endpoints[p]
    headers={'Accept':'application/json','User-Agent':'PAUL-NISMA/1.0'}
    if p=='zotero':
        if not uid.isdecimal():
            raise ValueError('Renseignez PAUL_ZOTERO_USER et, pour une bibliothèque privée, PAUL_ZOTERO_KEY.')
        if os.getenv('PAUL_ZOTERO_KEY'):
            headers['Zotero-API-Key']=os.environ['PAUL_ZOTERO_KEY']
    if p=='openalex' and os.getenv('PAUL_OPENALEX_KEY'):
        params['api_key']=os.environ['PAUL_OPENALEX_KEY']
    req=urllib.request.Request(base+'?'+urllib.parse.urlencode(params),headers=headers)
    with urllib.request.urlopen(req,timeout=15) as result:
        obj=json.loads(result.read(2000000))
    for k in keys.split('.') if keys else []:
        obj=obj[k]
    if p in ('github','gitlab'):
        return [{'name':r.get('full_name') or r.get('path_with_namespace'),
                 'url':r.get('html_url') or r.get('web_url'),'description':r.get('description')} for r in obj]
    if p=='zotero':
        return [{k:r['data'].get(k) for k in ('title','DOI','date','url')} for r in obj]
    return obj[:6] if isinstance(obj,list) else obj
