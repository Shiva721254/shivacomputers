"""Authenticated read-only GitHub inspection; retain only relevant sanitized evidence."""
import base64
import json
import subprocess
from datetime import datetime, timezone
from pathlib import Path

OUT = Path(__file__).resolve().parents[1]/'evidence'/'github-final'
OUT.mkdir(exist_ok=True)
REPO = 'repos/ShivaComputers-nl/shivacomputers-web/'

def read_api(name, endpoint):
    result = subprocess.run(['gh','api','--paginate','--slurp',endpoint],capture_output=True)
    if result.returncode:
        (OUT/(name+'-error.txt')).write_bytes(result.stderr)
        raise RuntimeError(name+': read-only API failed with exit '+str(result.returncode))
    data = json.loads(result.stdout)
    (OUT/(name+'.json')).write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')
    return data

read_api('develop',REPO+'git/ref/heads/develop')
read_api('main',REPO+'git/ref/heads/main')
workflows = read_api('workflows',REPO+'actions/workflows')
for workflow in workflows[0]['workflows']:
    for branch in ('main','develop'):
        pages = read_api('definition-'+str(workflow['id'])+'-'+branch,REPO+'contents/'+workflow['path']+'?ref='+branch)
        (OUT/(str(workflow['id'])+'-'+branch+'.yml')).write_bytes(base64.b64decode(pages[0]['content']))
for status in ('queued','in_progress','waiting','pending','requested'):
    read_api('runs-'+status,REPO+'actions/runs?status='+status+'&per_page=100')
read_api('environments',REPO+'environments')
read_api('production-branches',REPO+'environments/production/deployment-branch-policies')
read_api('repo-hooks',REPO+'hooks')
read_api('org-hooks','orgs/ShivaComputers-nl/hooks')
read_api('installations','orgs/ShivaComputers-nl/installations')
read_api('deployments',REPO+'deployments?per_page=100')
(OUT/'timestamp.txt').write_text(datetime.now(timezone.utc).isoformat()+'\n')
print('Read-only GitHub inspection captured successfully.')
