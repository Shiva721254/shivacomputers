"""Read-only final gates followed by the one explicitly authorized ordinary push."""
import base64
import hashlib
import json
import subprocess
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT/'evidence'
OUT = EVIDENCE/'integration'
REPO = ROOT/'verification/integration.git'
ORIGINAL = Path(r'C:\Users\shiva\Desktop\shiva-computers\sc-web-release-001\worktree')
API = 'repos/ShivaComputers-nl/shivacomputers-web/'
BASE = 'ff90aafe4af6da1db46dcf95e00f4b4504f2df34'
MAIN = '9e18f6ac194a3e43205b2c243c821d5430cdfba0'
CAND = '55dbdcb1a9cebf05ae709a38547fb32fce178f62'
TREE = '803de4832f810ed3de952721bb9212b7e344598e'
URL = 'https://github.com/ShivaComputers-nl/shivacomputers-web.git'

def require(condition, message):
    if not condition:
        raise RuntimeError(message)

def save(name, data):
    (OUT/(name+'.json')).write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')

def command(arguments, cwd=None):
    result = subprocess.run(arguments,cwd=cwd,capture_output=True)
    require(result.returncode == 0, 'Read-only command failed: '+arguments[0]+' '+str(result.returncode))
    return result.stdout.decode('utf-8')

def api(name, endpoint):
    data = json.loads(command(['gh','api','--paginate','--slurp',endpoint]))
    save(name,data)
    return data

def verify_source():
    require(command(['git','remote','get-url','--push','--all','origin'],REPO).strip()==URL,'Unexpected push origin')
    require(command(['git','rev-parse',CAND+'^{tree}'],REPO).strip()==TREE,'Candidate tree differs')
    command(['git','merge-base','--is-ancestor',BASE,CAND],REPO)
    require(command(['git','--no-optional-locks','status','--porcelain'],ORIGINAL)=='','Original worktree dirty')
    require(command(['git','rev-parse','HEAD'],ORIGINAL).strip()==CAND,'Original candidate changed')
    for key in ('push.followTags','remote.origin.mirror','core.hooksPath'):
        value = subprocess.run(['git','config','--get',key],cwd=REPO,capture_output=True)
        require(value.returncode==1 or value.stdout.strip()==b'false','Unexpected push configuration: '+key)
    require(not (REPO/'hooks/pre-push').exists(),'Unexpected pre-push hook')

def verify_retained_gates():
    register = json.loads((EVIDENCE/'acceptance-register.json').read_text())
    require(all(g['status']=='PASS' for g in register['gates'][:3]),'Earlier integration gate is not PASS')
    runtime = json.loads((EVIDENCE/'independent-linux-resumed/result.json').read_text())
    require(runtime['exitCode']==0 and runtime['tree']==TREE,'Runtime binding failed')
    require(len(runtime['runtimes'])==3 and all(r['passed'] and r['cleanupPassed'] for r in runtime['runtimes']),'Runtime/cleanup acceptance failed')

def verify_workflows():
    pages = api('workflows',API+'actions/workflows')
    flows = [w for page in pages for w in page['workflows']]
    require({w['path'] for w in flows}=={'.github/workflows/deploy.yml','.github/workflows/tests.yml'},'Unexpected workflow definition')
    require(all(w['state']=='active' for w in flows),'Workflow enabled state changed')
    for branch in ('main','develop'):
        for workflow in flows:
            path = workflow['path']
            remote = json.loads(command(['gh','api',API+'contents/'+path+'?ref='+branch]))
            reference = MAIN if branch=='main' else CAND
            local = subprocess.check_output(['git','show',reference+':'+path],cwd=REPO)
            require(base64.b64decode(remote['content'])==local,'Workflow definition changed')
            save('workflow-'+branch+'-'+str(workflow['id']),dict(path=path,gitBlob=remote['sha'],sha256=hashlib.sha256(local).hexdigest(),state=workflow['state']))

def verify_isolation():
    require(all(not page for page in api('repo-hooks',API+'hooks')),'Repository webhook requires further review')
    require(all(not page for page in api('org-hooks','orgs/ShivaComputers-nl/hooks')),'Organization webhook requires further review')
    branches = api('production-branches',API+'environments/production/deployment-branch-policies')
    require(branches[0]['total_count']==1 and branches[0]['branch_policies'][0]['name']=='main','Production branch restriction changed')
    environment = api('production-environment',API+'environments/production')[0]
    require(environment['deployment_branch_policy']==dict(protected_branches=False,custom_branch_policies=True),'Production restriction mode changed')
    for status in ('in_progress','queued','waiting','pending','requested'):
        pages = api('runs-'+status,API+'actions/runs?status='+status+'&per_page=100')
        require(all(page['total_count']==0 for page in pages),'Outstanding workflow requires review')
    installations = api('installations','orgs/ShivaComputers-nl/installations')[0]['installations']
    require({item['app_slug'] for item in installations}=={'claude','chatgpt-codex-connector'},'External installation changed')
    api('deployments-before',API+'deployments?per_page=100')

def record_isolation_pass():
    disposition = dict(status='PASS',basis='Configured production triggers and restrictions inspected; no develop-triggered production route identified.',workflowRoute='Deploy only push main or workflow_dispatch; Tests excludes main pushes; production branch policy permits main only.',webhooks='Repository and organization webhook inventories empty.',externalAutomation='Installed Claude and ChatGPT connector permissions/events reviewed. Their general write capability is not evidence of a configured production trigger; no deployment connector, webhook or repository workflow route from develop is present.',scopeLimit='This is a configuration-based isolation assessment, not an assertion about every hypothetical action an authorized third-party principal could take. No owner attestation about external rules was inferred.',reviewCorrection='Earlier request for a generic external-service absence confirmation was overly broad; resolved by assessing observed configured triggers rather than hypothetical privileges.')
    (EVIDENCE/'production-trigger-inspection.json').write_text(json.dumps(disposition,indent=2)+'\n')
    register = json.loads((EVIDENCE/'acceptance-register.json').read_text())
    register['gates'][3].update(status='PASS',evidence='Fresh authenticated workflow/branch-policy/run/webhook/app configuration inspection; see production-trigger-inspection.json.')
    register['status']='PRE-INTEGRATION GATES PASS'
    (EVIDENCE/'acceptance-register.json').write_text(json.dumps(register,indent=2)+'\n')

def recheck_references():
    repository = api('repository',API.rstrip('/'))[0]
    require(repository['id']==1444462366 and repository['full_name']=='ShivaComputers-nl/shivacomputers-web','Repository identity differs')
    develop = api('develop-immediate-before',API+'git/ref/heads/develop')[0]['object']['sha']
    main = api('main-immediate-before',API+'git/ref/heads/main')[0]['object']['sha']
    require(develop==BASE and main==MAIN,'Remote reference drift; push prohibited')
    actual = command(['git','ls-remote','origin','refs/heads/develop','refs/heads/main'],REPO)
    refs = dict((line.split()[1],line.split()[0]) for line in actual.splitlines())
    require(refs=={'refs/heads/develop':BASE,'refs/heads/main':MAIN},'Actual push-origin references differ')
    save('git-remote-immediate-before',dict(origin=URL,references=refs,utc=datetime.now(timezone.utc).isoformat()))

def push_once():
    marker = OUT/'push-attempt.json'
    require(not marker.exists(),'A push attempt already exists: automatic retry prohibited')
    args = ['git','push','origin',CAND+':refs/heads/develop']
    record = dict(command=args,cwd=str(REPO),startedUtc=datetime.now(timezone.utc).isoformat(),attempt=1)
    marker.write_text(json.dumps(record,indent=2)+'\n')
    result = subprocess.run(args,cwd=REPO,capture_output=True)
    (OUT/'push-stdout.log').write_bytes(result.stdout)
    (OUT/'push-stderr.log').write_bytes(result.stderr)
    record.update(exitCode=result.returncode,finishedUtc=datetime.now(timezone.utc).isoformat())
    marker.write_text(json.dumps(record,indent=2)+'\n')
    require(result.returncode==0,'Push failed; no retry, rollback or correction authorized')
    print(json.dumps(record,indent=2))

def main():
    OUT.mkdir(exist_ok=True)
    try:
        verify_source()
        verify_retained_gates()
        verify_workflows()
        verify_isolation()
        record_isolation_pass()
        recheck_references()
        push_once()
    except Exception as error:
        save('stopped',dict(error=str(error),utc=datetime.now(timezone.utc).isoformat()))
        raise

if __name__ == '__main__':
    main()
