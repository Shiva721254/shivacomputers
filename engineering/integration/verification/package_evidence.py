"""Package sanitized stopped-run evidence without historical source contents."""
import hashlib
import json
import shutil
import subprocess
import zipfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT/'evidence'
REPO = Path(r'C:\Users\shiva\Desktop\shiva-computers\sc-web-release-001\worktree')

def write_json(name, value):
    (EVIDENCE/name).write_text(json.dumps(value,indent=2)+'\n',encoding='utf-8')

def record_register():
    gates = [
        ('INT-G04','PASS','Original Git identity, complete ancestry and protected-file inventory verified.'),
        ('INT-G05','NOT COMPLETED','All 116 candidate-only objects inventoried; historical confidentiality review remains partial.'),
        ('INT-G06','BLOCKED','Hardened verifier exit 1: Docker named-pipe permission denied before resource creation; cleanup inspection also denied.'),
        ('INT-G07','NOT COMPLETED','Partial authenticated read-only production-trigger inspection only; no isolation acceptance issued.'),
        ('Stage 5','NOT EXECUTED','Conditional integration predicates not satisfied. No push attempted.'),
        ('Stage 6','NOT APPLICABLE','No integration or candidate CI triggered; final main/develop references unchanged.'),
    ]
    write_json('acceptance-register.json',dict(assignment='SC-WEB-INTEGRATION-001-R02',status='STOPPED / BLOCKED',date='2026-11-29',gateMapping='INT-G04 through INT-G07 mapped in task stage order: objects, history, Linux, isolation.',gates=[dict(id=i,status=s,evidence=e) for i,s,e in gates]))

def record_history():
    write_json('historical-confidentiality-review.json',dict(status='NOT COMPLETED',candidateOnlyCommits=4,newlyReachableObjects=116,newBlobs=67,newBinaryBlobs=0,strongCredentialPatternMatches=0,scanLimitation='Pattern screening is not a complete confidentiality review. No PASS claimed.',personalMetadata='One institutional email in candidate commit metadata also appears in approved baseline ancestry. Value withheld.',contentReview='Selected content-approval and deployment-safety documents inspected; public business data carries retained owner attestations. Full intermediate historical content review not completed before runtime blocker.',rawHistoricalContentPackaged=False))

def record_remote():
    write_json('final-remote-and-ci.json',dict(observedAtUtc=datetime.now(timezone.utc).isoformat(),repository='ShivaComputers-nl/shivacomputers-web',develop='ff90aafe4af6da1db46dcf95e00f4b4504f2df34',main='9e18f6ac194a3e43205b2c243c821d5430cdfba0',method='Authenticated gh api read-only queries',latestObservedRun=dict(id=45700508188,name='Tests',event='push',branch='develop',head='ff90aafe4af6da1db46dcf95e00f4b4504f2df34',status='completed',conclusion='success',createdAt='2026-11-25T21:01:46Z'),candidateCi='NOT TRIGGERED',pushAttempts=0,productionActionsPerformed=0))
    write_json('production-trigger-inspection.json',dict(status='PARTIAL / NOT ACCEPTED',workflowStates=[dict(name='Deploy to STRATO',id=423078753,state='active'),dict(name='Tests',id=423071887,state='active')],productionBranchPolicy=dict(protected_branches=False,custom_branch_policies=True,allowed=[dict(name='main',type='branch')]),repositoryWebhooks=[],limitations=['Full active, queued and waiting run enumeration not completed.','Relevant external automation review not completed.','No claim that production-trigger isolation is established.','Tests excludes main pushes; no automatic main CI assumed.']))

def retain_verifier():
    target = EVIDENCE/'verifier'
    target.mkdir(exist_ok=True)
    for name in ('hardened_verifier.py','test_verifier.py','verify_objects.py'):
        shutil.copyfile(ROOT/'verification'/name,target/name)
    result = subprocess.run(['python',str(ROOT/'verification/test_verifier.py')],capture_output=True)
    (target/'self-tests.log').write_bytes(result.stdout+result.stderr)
    write_json('verifier-review.json',dict(status='IMPLEMENTED; END-TO-END ACCEPTANCE BLOCKED',selfTestsExitCode=result.returncode,INT_V01='UUID execution names; labels inspected before removal; no pre-delete of names; cleanup discovers only execution-owned labels.',INT_V02='Reads 139 original Git blobs, verifies exact tree, retained inventory/blob/SHA256/mode/length and checks SHA256 in container before/after.',INT_V03='Exact 246 tests / 1743 assertions / zero failures-errors-skips; actual testcase count; explicit required POSIX field set and uid 33.',INT_V04='Cleanup errors override pass; overall exit nonzero; actual failure demonstrated exit 1.',INT_V05='No line-ending conversion or filesystem source enumeration; tracked blobs only.',INT_V06='Command stdout/stderr/exit codes persisted with redaction; finally invokes cleanup; timeout output retained. Docker denial prevented runtime proof of all failure paths.',submittedHarnessUnchangedRun='Earlier PHP 8.2 run completed before supplementary instructions arrived; excluded from acceptance and retained as superseded evidence.'))

def package():
    paths = sorted(p for p in EVIDENCE.rglob('*') if p.is_file() and p.name != 'SHA256SUMS.txt')
    manifest = ''.join(hashlib.sha256(p.read_bytes()).hexdigest()+'  '+p.relative_to(EVIDENCE).as_posix()+'\n' for p in paths)
    (EVIDENCE/'SHA256SUMS.txt').write_text(manifest,encoding='utf-8')
    destination = ROOT/'SC-WEB-INTEGRATION-001-R02-Evidence.zip'
    with zipfile.ZipFile(destination,'w',zipfile.ZIP_DEFLATED) as archive:
        for path in sorted(EVIDENCE.rglob('*')):
            if path.is_file():
                archive.write(path,path.relative_to(EVIDENCE).as_posix())
    digest = hashlib.sha256(destination.read_bytes()).hexdigest()
    destination.with_suffix('.zip.sha256').write_text(digest+'  '+destination.name+'\n')
    print(json.dumps(dict(archive=str(destination),sha256=digest,manifestFiles=len(paths))))

record_register()
record_history()
record_remote()
retain_verifier()
package()
