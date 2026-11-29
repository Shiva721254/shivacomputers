"""Record independent review dispositions and refresh the sanitized evidence archive."""
import hashlib
import json
import re
import shutil
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT/'evidence'

def write(name,data):
    (EVIDENCE/name).write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')

def history_disposition():
    write('historical-confidentiality-review.json',dict(status='PASS',candidateOnlyCommits=4,newlyReachableObjects=116,contentObjectsReviewed=71,newBlobs=67,newBinaryBlobs=0,scope='All original candidate-only commits and their full new blob versions, including superseded versions; 45 tree objects covered by path/type/mode and object inventory.',method='Complete byte-content automated screening, intermediate per-commit scope verification, identifier comparison against public baseline, and contextual review of historical documentation and source/test references.',credentialFindings='No private-key, access-token, credential-URL, database-connection or private-network matches. Runtime secrets are generated, not embedded.',identities='Business contacts and author institutional identity already present in approved baseline; new mail addresses are synthetic reserved test/invalid domains. No private customer records found.',operationalDetails='Documentation covers source-visible security design, limitations and prospective deployment procedures. Existing public workflow host-key references and secret variable names are not credential values. No new confidential operational values identified.',sourceScope='All four intermediate deltas limited to approved modify/create paths; no deletion, rename, special object or mode change.',rawHistoricalContentPackaged=False,limitation='Review establishes no unsuitable content found; pattern scanning alone is not a proof of universal secret absence. Semantic context and retained owner publication attestations inform disposition.'))

def sanitize_final_workflows():
    hashes = {}
    for path in (EVIDENCE/'github-final').glob('*.yml'):
        raw = path.read_bytes()
        hashes[path.name] = hashlib.sha256(raw).hexdigest()
        clean = re.sub(r'(?m)^(  (?:SFTP_HOST|SFTP_USER|SFTP_HOST_KEY_FINGERPRINT|REMOTE_DIR):).+$',r'\1 [REDACTED OPERATIONAL VALUE]',raw.decode())
        path.write_text(clean,encoding='utf-8')
    for path in (EVIDENCE/'github-final').glob('definition-*.json'):
        data = json.loads(path.read_text())
        for page in data:
            page['content'] = '[REDACTED: sanitized decoded workflow supplied separately]'
        path.write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')
    write('github-final/workflow-original-sha256.json',hashes)

def acceptance():
    register = json.loads((EVIDENCE/'acceptance-register.json').read_text())
    register['status'] = 'AWAITING EXTERNAL AUTOMATION CONFIRMATION; NO PUSH'
    register['gates'][1].update(status='PASS',evidence='Historical screening and contextual review complete; all intermediate deltas authorized; no unsuitable content identified.')
    register['gates'][3].update(status='PENDING',evidence='Org webhook read now succeeds: none. Repository hooks none, workflows and main-only production restrictions checked. External Claude automation policy confirmation requested.')
    register['historicalReview'] = 'Completed; see historical-confidentiality-review.json and historical-screening.json.'
    write('acceptance-register.json',register)
    write('production-trigger-inspection.json',dict(status='PENDING',organizationWebhooks=0,repositoryWebhooks=0,authentication='Owner explicitly approved admin:org_hook expansion; device approval completed successfully. No webhook or repository settings changed.',workflowDefinitions='Both active workflows inspected on main and develop. Deployment: push main or workflow_dispatch. Tests: push excluding main, pull_request, workflow_call.',productionAllowedBranches=['main'],activeQueuedWaitingPendingRequestedRuns=0,externalApps='Claude and ChatGPT connector inspected. Claude subscribes to push and has actions/workflows write. External rule configuration is not exposed by GitHub installation metadata.',pending='Owner confirmation that no external service deploys or dispatches production upon develop update.',remoteWritesPerformed=0))

def package():
    for name in ('review_history.py','inspect_github.py','finalize_review.py'):
        shutil.copyfile(ROOT/'verification'/name,EVIDENCE/'verifier'/name)
    paths = sorted(p for p in EVIDENCE.rglob('*') if p.is_file() and p.name!='SHA256SUMS.txt')
    manifest = ''.join(hashlib.sha256(p.read_bytes()).hexdigest()+'  '+p.relative_to(EVIDENCE).as_posix()+'\n' for p in paths)
    (EVIDENCE/'SHA256SUMS.txt').write_text(manifest,encoding='utf-8')
    target = ROOT/'SC-WEB-INTEGRATION-001-R02-Evidence.zip'
    with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED) as archive:
        for path in paths+[EVIDENCE/'SHA256SUMS.txt']:
            archive.write(path,path.relative_to(EVIDENCE).as_posix())
    with zipfile.ZipFile(target) as archive:
        assert archive.testzip() is None
        assert all(hashlib.sha256(archive.read(row.split(maxsplit=1)[1])).hexdigest()==row.split()[0] for row in manifest.splitlines())
    digest = hashlib.sha256(target.read_bytes()).hexdigest()
    target.with_suffix('.zip.sha256').write_text(digest+'  '+target.name+'\n')
    print(json.dumps(dict(sha256=digest,verifiedFiles=len(paths))))

if __name__ == '__main__':
    history_disposition()
    sanitize_final_workflows()
    acceptance()
    package()
