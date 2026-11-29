"""Publish sanitized evidence for the authorized single resumed execution."""
import base64
import hashlib
import json
import re
import shutil
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT/'evidence'

def write(name, value):
    (EVIDENCE/name).write_text(json.dumps(value,indent=2)+'\n',encoding='utf-8')

def sanitize_workflows():
    hashes = {}
    for path in (EVIDENCE/'github-resumed').glob('*.yml'):
        raw = path.read_bytes()
        hashes[path.name] = hashlib.sha256(raw).hexdigest()
        clean = re.sub(r'(?m)^(  (?:SFTP_HOST|SFTP_USER|SFTP_HOST_KEY_FINGERPRINT|REMOTE_DIR):).+$',r'\1 [REDACTED OPERATIONAL VALUE]',raw.decode())
        path.write_text(clean,encoding='utf-8')
    for path in (EVIDENCE/'github-resumed').glob('definition-*.json'):
        data = json.loads(path.read_text())
        for page in data:
            page['content'] = '[REDACTED: sanitized decoded workflow supplied separately]'
        path.write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')
    write('github-resumed/workflow-original-sha256.json',hashes)

def update_acceptance():
    data = json.loads((EVIDENCE/'acceptance-register.json').read_text())
    data['gates'][2].update(status='PASS',evidence='One newly authorized execution completed PHP 8.2, 8.3 and 8.5; exact JUnit and POSIX contracts passed; cleanup passed; verifier exit 0.')
    data['gates'][3].update(status='BLOCKED',evidence='Organization webhook read failed, CLI exit 1. No automatic retry. External production-trigger isolation not established.')
    data['resumeAuthorization'] = 'Owner authorized one execution outside sandbox and stop on any new failure.'
    data['historicalReview'] = 'Remains incomplete: stop rule took effect during production-isolation inspection.'
    write('acceptance-register.json',data)

def production_record():
    write('production-trigger-inspection.json',dict(status='BLOCKED',workflowDefinitions='All two workflow definitions fetched for both main and develop; original hashes and sanitized definitions retained.',workflowStates='Both active',deployTriggers=['push to main','workflow_dispatch'],testsTriggers=['push excluding main','pull_request','workflow_call'],productionAllowedBranches=['main'],queued=0,inProgress=0,waiting=0,pending=0,requested=0,repositoryWebhooks=[],organizationWebhooks='READ FAILED: gh api exit 1. No retry. CLI stderr was not retained by inspection helper; exact server error is unavailable.',externalApps=[dict(slug='claude',repositorySelection='all',pushSubscription=True,permissionsRelevantToIsolation=['actions:write','contents:write','workflows:write','repository_hooks:write']),dict(slug='chatgpt-codex-connector',repositorySelection='all',pushSubscription=False,permissionsRelevantToIsolation=['actions:write','contents:write','workflows:write'])],externalAutomationConclusion='App permissions/subscriptions do not establish that a deployment would occur. Organization hook inspection and app automation configuration remain unverified; no isolation PASS claimed.',remoteWritesPerformed=0))

def record_runtime():
    data = json.loads((EVIDENCE/'independent-linux-resumed/result.json').read_text())
    assert data['exitCode'] == 0 and len(data['runtimes']) == 3
    review = json.loads((EVIDENCE/'verifier-review.json').read_text())
    review['status'] = 'RESUMED RUNTIME EXECUTION PASS; overall integration remains blocked'
    review['acceptedExecution'] = data['execution']
    review['runtimeProof'] = 'Three exact contracts passed; all containers used native Docker volumes; test stages offline uid 33; all assignment-owned resources removed.'
    write('verifier-review.json',review)
    for path in (EVIDENCE/'independent-linux-resumed').glob('*/001-stdout.log'):
        path.write_text('[Unrelated pre-existing Docker volume names redacted. Unique execution-name collision check passed.]\n')
    for name in ('inspect_github.py','package_resumed.py'):
        shutil.copyfile(ROOT/'verification'/name,EVIDENCE/'verifier'/name)

def record_remote():
    develop = json.loads((EVIDENCE/'github-resumed/develop.json').read_text())[0]['object']['sha']
    main = json.loads((EVIDENCE/'github-resumed/main.json').read_text())[0]['object']['sha']
    write('final-remote-and-ci.json',dict(repository='ShivaComputers-nl/shivacomputers-web',develop=develop,main=main,observation='Latest authenticated references captured in this resumed run before organization-webhook failure; raw reference responses retained.',pushAttempts=0,candidateCi='NOT TRIGGERED',productionActionsPerformed=0,activeQueuedWaitingRuns=0,postIntegration='NOT APPLICABLE: no integration'))

def package():
    paths = sorted(p for p in EVIDENCE.rglob('*') if p.is_file() and p.name!='SHA256SUMS.txt')
    manifest = ''.join(hashlib.sha256(p.read_bytes()).hexdigest()+'  '+p.relative_to(EVIDENCE).as_posix()+'\n' for p in paths)
    (EVIDENCE/'SHA256SUMS.txt').write_text(manifest,encoding='utf-8')
    target = ROOT/'SC-WEB-INTEGRATION-001-R02-Evidence.zip'
    with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED) as archive:
        for path in paths+[EVIDENCE/'SHA256SUMS.txt']:
            archive.write(path,path.relative_to(EVIDENCE).as_posix())
    with zipfile.ZipFile(target) as archive:
        assert archive.testzip() is None
        for row in manifest.splitlines():
            digest,name = row.split(maxsplit=1)
            assert hashlib.sha256(archive.read(name)).hexdigest() == digest
    digest = hashlib.sha256(target.read_bytes()).hexdigest()
    target.with_suffix('.zip.sha256').write_text(digest+'  '+target.name+'\n')
    print(json.dumps(dict(sha256=digest,verifiedFiles=len(paths))))

sanitize_workflows()
update_acceptance()
production_record()
record_runtime()
record_remote()
package()
