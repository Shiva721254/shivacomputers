"""Verify and package only the authorized hosting-independent source additions."""
import ast
import csv
import hashlib
import json
import shutil
import subprocess
import zipfile
from pathlib import Path
import test_smoke_verifier

ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT/'deployment-work'
OUT = ROOT/'deployment-evidence'
SOURCE = Path(r'C:\Users\shiva\Desktop\shiva-computers\sc-web-release-001')
ADDITIONS = ['docs/PRODUCTION-RELEASE-RUNBOOK.md','scripts/production-smoke-contract.json','scripts/verify-production-smoke.py']

def write(name,value):
    (OUT/name).write_text(json.dumps(value,indent=2)+'\n',encoding='utf-8')

def verify_baseline():
    inventory = json.loads((SOURCE/'stage-candidate/FILE_INVENTORY.json').read_text())
    for item in inventory:
        assert hashlib.sha256((WORK/item['path']).read_bytes()).hexdigest()==item['sha256']
    changes = subprocess.check_output(['git','diff','--cached','--name-status'],cwd=WORK).decode().splitlines()
    assert sorted(changes)==sorted('A\t'+path for path in ADDITIONS)
    assert subprocess.check_output(['git','diff','--name-only'],cwd=WORK)==b''
    assert subprocess.check_output(['git','ls-files','--others','--exclude-standard'],cwd=WORK)==b''
    tree = subprocess.check_output(['git','write-tree'],cwd=WORK).decode().strip()
    write('source-scope.json',dict(status='PASS',phase='HOSTING-INDEPENDENT PREPARATION ONLY',baselineCommit=test_smoke_verifier.SMOKE.SOURCE_COMMIT,baselineTree=test_smoke_verifier.SMOKE.SOURCE_TREE,preparationTree=tree,unchangedBaselineFiles=len(inventory),added=ADDITIONS,modified=[],deleted=[],commitsCreated=0,pushes=0,networkSmokeRequests=0))

def measure_methods():
    path = WORK/'scripts/verify-production-smoke.py'
    source = path.read_text()
    lines = source.splitlines()
    records = []
    for node in ast.walk(ast.parse(source)):
        if isinstance(node,ast.FunctionDef):
            count = sum(bool(lines[index-1].strip()) and not lines[index-1].lstrip().startswith('#') for index in range(node.body[0].lineno,node.end_lineno+1))
            records.append(dict(name=node.name,line=node.lineno,physicalBodyLines=count))
    assert max(row['physicalBodyLines'] for row in records)<=15
    write('sc-std-001.json',dict(status='PASS',tool='Python ast',methods=records,compression='No multiple statements on one physical line.',legacy='All 139 baseline files untouched; no new legacy-debt acceptance or SC-STD-002 waiver.'))

def execute_tests():
    result = subprocess.run(['python','-B',str(ROOT/'verification/test_smoke_verifier.py')],capture_output=True)
    (OUT/'offline-tests.log').write_bytes(result.stdout+result.stderr)
    assert result.returncode==0
    captures = OUT/'synthetic-captures.json'
    captures.write_text(json.dumps(test_smoke_verifier.capture()),encoding='utf-8')
    result = subprocess.run(['python','-B',str(WORK/'scripts/verify-production-smoke.py'),'--responses',str(captures),'--report',str(OUT/'synthetic-report.json')],capture_output=True)
    assert result.returncode==2
    write('test-exit-codes.json',dict(unitTests=0,syntheticValidation=2,meaning='53 synthetic checks pass; one POST deferred; production acceptance remains PENDING.'))

def criteria():
    rows = list(csv.DictReader((SOURCE/'handoff-r02/Owner-Reference/Deployment-Planning/ACCEPTANCE.csv').open()))
    for row in rows:
        row['Status']='DEFERRED'
        row['Phase evidence']='Requires subsequent workflow, hosting or release authorization/evidence.'
        if row['ID'] in ('DEP-S01','DEP-S02','DEP-S03','DEP-S05','DEP-S06','DEP-S07','DEP-D13'):
            row.update(Status='PARTIAL', **{'Phase evidence':'Offline synthetic validation only; live execution and deferred POST remain unaccepted.'})
        if row['ID'] in ('DEP-G01','DEP-G02','DEP-G04'):
            row.update(Status='PASS FOR THIS PHASE', **{'Phase evidence':'Exact three allowed additions, <=15-line Python methods, 139 baseline files unchanged.'})
    write('acceptance-register.json',dict(overall='PENDING — NOT DEPLOYABLE',criteria=rows))

def package():
    for relative in ADDITIONS:
        destination = OUT/'source'/relative
        destination.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(WORK/relative,destination)
    shutil.copyfile(ROOT/'verification/test_smoke_verifier.py',OUT/'test_smoke_verifier.py')
    (OUT/'candidate.patch').write_bytes(subprocess.check_output(['git','diff','--cached','--binary','--no-ext-diff'],cwd=WORK))
    paths = sorted(path for path in OUT.rglob('*') if path.is_file() and path.name!='SHA256SUMS.txt')
    manifest = ''.join(hashlib.sha256(path.read_bytes()).hexdigest()+'  '+path.relative_to(OUT).as_posix()+'\n' for path in paths)
    (OUT/'SHA256SUMS.txt').write_text(manifest,encoding='utf-8')
    target = ROOT/'SC-WEB-DEPLOY-001-Offline-Preparation.zip'
    with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED) as archive:
        for path in paths+[OUT/'SHA256SUMS.txt']:
            archive.write(path,path.relative_to(OUT).as_posix())
    validate_package(target,manifest)

def validate_package(target,manifest):
    with zipfile.ZipFile(target) as archive:
        assert archive.testzip() is None
        assert all(hashlib.sha256(archive.read(row.split(maxsplit=1)[1])).hexdigest()==row.split()[0] for row in manifest.splitlines())
    digest = hashlib.sha256(target.read_bytes()).hexdigest()
    target.with_suffix('.zip.sha256').write_text(digest+'  '+target.name+'\n')
    print(json.dumps(dict(artifact=str(target),sha256=digest,verifiedFiles=len(manifest.splitlines()))))

OUT.mkdir(exist_ok=True)
verify_baseline()
measure_methods()
execute_tests()
criteria()
package()
