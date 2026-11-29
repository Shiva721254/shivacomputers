"""Read-only post-integration acceptance. Never retries or modifies remote state."""
import json
import subprocess
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT/'evidence'
OUT = EVIDENCE/'post-integration'
API = 'repos/ShivaComputers-nl/shivacomputers-web/'
CAND = '55dbdcb1a9cebf05ae709a38547fb32fce178f62'
TREE = '803de4832f810ed3de952721bb9212b7e344598e'
MAIN = '9e18f6ac194a3e43205b2c243c821d5430cdfba0'

def write(name,value):
    (OUT/(name+'.json')).write_text(json.dumps(value,indent=2)+'\n',encoding='utf-8')

def api(name,path):
    result = subprocess.run(['gh','api','--paginate','--slurp',path],capture_output=True)
    if result.returncode:
        (OUT/(name+'-error.log')).write_bytes(result.stderr)
        raise RuntimeError('Read-only API failed: '+name)
    data = json.loads(result.stdout)
    write(name,data)
    return data

def require(condition,message):
    if not condition:
        raise RuntimeError(message)

def check_refs():
    develop = api('develop',API+'git/ref/heads/develop')[0]['object']['sha']
    main = api('main',API+'git/ref/heads/main')[0]['object']['sha']
    tree = api('candidate-commit',API+'git/commits/'+CAND)[0]['tree']['sha']
    require(develop==CAND and tree==TREE and main==MAIN,'Post-integration reference mismatch')
    return dict(develop=develop,developTree=tree,main=main)

def check_workflows():
    pages = api('candidate-runs',API+'actions/runs?head_sha='+CAND+'&per_page=100')
    runs = [run for page in pages for run in page['workflow_runs']]
    require(all(r['name']=='Tests' and r['head_branch']=='develop' and r['event']=='push' and r['head_sha']==CAND for r in runs),'Unexpected candidate workflow')
    require(len(runs)<=1,'Unexpected multiple candidate workflow runs')
    for run in runs:
        api('jobs-'+str(run['id']),API+'actions/runs/'+str(run['id'])+'/jobs')
        require(run['status']!='completed' or run['conclusion']=='success','Candidate Tests failed')
    return runs

def check_deployments():
    before = json.loads((EVIDENCE/'integration/deployments-before.json').read_text())
    after = api('deployments',API+'deployments?per_page=100')
    previous = {d['id'] for page in before for d in page}
    current = {d['id'] for page in after for d in page}
    require(current==previous,'Deployment inventory changed')
    active = []
    for status in ('queued','in_progress','waiting','pending','requested'):
        pages = api('runs-'+status,API+'actions/runs?status='+status+'&per_page=100')
        active.extend(run for page in pages for run in page['workflow_runs'])
    require(not any(run['name']=='Deploy to STRATO' for run in active),'Production workflow active')
    return dict(newDeployments=0,activeProductionRuns=0)

def main():
    OUT.mkdir(exist_ok=True)
    result = dict(status='PENDING',observedAtUtc=datetime.now(timezone.utc).isoformat())
    try:
        result['references'] = check_refs()
        runs = check_workflows()
        result['workflowRuns'] = [{k:r[k] for k in ('id','name','head_sha','head_branch','event','status','conclusion','html_url')} for r in runs]
        result['production'] = check_deployments()
        result['status'] = 'PASS' if len(runs)==1 and runs[0]['status']=='completed' else 'PENDING'
    except Exception as error:
        result.update(status='FAIL',error=str(error))
    write('acceptance',result)
    print(json.dumps(result,indent=2))
    return 1 if result['status']=='FAIL' else 0

if __name__ == '__main__':
    raise SystemExit(main())
