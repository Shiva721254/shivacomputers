"""Capture final CI logs, reconcile acceptance, and package sanitized evidence."""
import hashlib
import json
import re
import shutil
import subprocess
from pathlib import Path
from urllib.parse import quote
import finalize_review

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT/'evidence'
OUT = EVIDENCE/'post-integration'
API = 'repos/ShivaComputers-nl/shivacomputers-web/'

def write(path,data):
    path.write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')

def api(endpoint):
    result = subprocess.run(['gh','api',endpoint],capture_output=True)
    if result.returncode:
        raise RuntimeError('Final read-only evidence request failed: '+str(result.returncode))
    return result.stdout

def finish_ci_evidence():
    push = json.loads((EVIDENCE/'integration/push-attempt.json').read_text())
    started = push['startedUtc'].split('.')[0]+'Z'
    runs = json.loads(api(API+'actions/runs?created='+quote('>='+started,safe='')+'&per_page=100'))
    write(OUT/'all-runs-since-push.json',runs)
    assert runs['total_count']==1 and runs['workflow_runs'][0]['id']==46229081435
    jobs = json.loads((OUT/'jobs-46229081435.json').read_text())[0]['jobs']
    for job in jobs:
        log = api(API+'actions/jobs/'+str(job['id'])+'/logs').decode('utf-8','replace')
        log = re.sub(r'[A-Za-z0-9_.+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}','[REDACTED-EMAIL]',log)
        (OUT/('ci-job-'+str(job['id'])+'.log')).write_text(log,encoding='utf-8')

def sanitize_commit_metadata():
    path = OUT/'candidate-commit.json'
    data = json.loads(path.read_text())
    for page in data:
        for role in ('author','committer'):
            page[role]['email']='[REDACTED-EMAIL]'
    write(path,data)

def update_acceptance():
    post = json.loads((OUT/'acceptance.json').read_text())
    assert post['status']=='PASS'
    register = json.loads((EVIDENCE/'acceptance-register.json').read_text())
    register['status']='PASS — EXACT CANDIDATE INTEGRATED INTO DEVELOP; NO PRODUCTION DEPLOYMENT'
    register['gates'][4].update(status='PASS',evidence='Exactly one ordinary fast-forward push, exit 0; immediate refs verified; original worktree read-only; isolated Git object copy used.')
    register['gates'][5].update(status='PASS',evidence='Exact develop commit/tree verified, main unchanged, only Tests triggered and succeeded for candidate; deployment inventory unchanged.')
    register['standards']='SC-STD-001 and SC-STD-002 preserved: no tracked application edits; deployment assignment and SDM kept separate.'
    write(EVIDENCE/'acceptance-register.json',register)
    write(EVIDENCE/'final-remote-and-ci.json',post)

def verify_original():
    source = r'C:\Users\shiva\Desktop\shiva-computers\sc-web-release-001\worktree'
    head = subprocess.check_output(['git','-C',source,'rev-parse','HEAD']).decode().strip()
    status = subprocess.check_output(['git','--no-optional-locks','-C',source,'status','--porcelain']).decode()
    assert head=='55dbdcb1a9cebf05ae709a38547fb32fce178f62' and status==''
    write(OUT/'original-worktree-preserved.json',dict(head=head,status=status,trackedApplicationEdits=0))

finish_ci_evidence()
sanitize_commit_metadata()
verify_original()
update_acceptance()
for name in ('integrate_once.py','post_acceptance.py','close_integration.py'):
    shutil.copyfile(ROOT/'verification'/name,EVIDENCE/'verifier'/name)
finalize_review.package()
