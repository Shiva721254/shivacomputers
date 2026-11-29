"""Read-only historical scope and content screening; no raw matches in evidence."""
import hashlib
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
REPO = Path(r'C:\Users\shiva\Desktop\shiva-computers\sc-web-release-001\worktree')
BASE = 'ff90aafe4af6da1db46dcf95e00f4b4504f2df34'
CAND = '55dbdcb1a9cebf05ae709a38547fb32fce178f62'
SCOPE = json.loads((REPO.parent/'assignment-package/SCOPE.json').read_text())

def git(*args):
    return subprocess.check_output(['git','--no-replace-objects','--no-optional-locks','-C',str(REPO),*args])

def inspect_commits():
    records = []
    for commit in git('rev-list','--reverse',BASE+'..'+CAND).decode().splitlines():
        changes = git('diff-tree','--no-commit-id','--raw','-r',commit).decode().splitlines()
        for change in changes:
            metadata,path = change.split('\t')
            parts = metadata.split()
            assert parts[4] in ('A','M') and parts[1] == '100644'
            assert parts[0] in (':000000',':100644')
            assert path in SCOPE['modify_only'] + SCOPE['create_only']
        records.append(dict(commit=commit,changes=changes,scopePass=True))
    return records

def baseline_content():
    contents = [git('log',BASE,'--format=%an%n%ae%n%cn%n%ce')]
    for row in git('ls-tree','-r',BASE).decode().splitlines():
        meta,path = row.split('\t')
        raw = git('cat-file','blob',meta.split()[2])
        if b'\0' not in raw:
            contents.append(raw)
    return b'\n'.join(contents).decode('utf-8','replace')

def scan_objects(baseline):
    objects = json.loads((ROOT/'evidence/newly-reachable-objects.json').read_text())
    records, identifiers = [], {}
    for item in objects:
        if item['type'] not in ('blob','commit'):
            continue
        raw = git('cat-file',item['type'],item['object'])
        assert hashlib.sha256(raw).hexdigest() == item['sha256']
        text = raw.decode('utf-8')
        records.append(scan_content(item,text))
        extract_identifiers(text,baseline,identifiers,item)
    return records,identifiers

def scan_content(item,text):
    patterns = dict(privateKey=r'-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY',accessToken=r'\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{30,}|AKIA[A-Z0-9]{16})',credentialUrl=r'https?://[^\s/:]+:[^\s/@]+@',databaseConnection=r'(?:mysql|postgres|mongodb)://[^\s]+',privateNetwork=r'\b(?:10\.\d+\.\d+\.\d+|192\.168\.\d+\.\d+|172\.(?:1[6-9]|2\d|3[01])\.\d+\.\d+)\b')
    counts = {name:len(re.findall(pattern,text)) for name,pattern in patterns.items()}
    return dict(object=item['object'],path=item['path'],type=item['type'],bytes=item['bytes'],screening=counts)

def extract_identifiers(text,baseline,records,item):
    patterns = dict(email=r'[A-Za-z0-9_.+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}',url=r'https?://[^\s<>"`\)]+',longHex=r'\b[a-fA-F0-9]{32,}\b')
    for category,pattern in patterns.items():
        for value in set(re.findall(pattern,text)):
            key = category+':'+hashlib.sha256(value.encode()).hexdigest()
            record = records.setdefault(key,dict(category=category,valueSha256=key.split(':')[1],alreadyInBaseline=value in baseline,objects=[]))
            record['objects'].append(item['object'])
            if category == 'email':
                record['domain'] = value.split('@')[1]

commits = inspect_commits()
records, identifiers = scan_objects(baseline_content())
report = dict(status='SCREENING COMPLETE; disposition requires reviewer',commits=commits,objects=records,identifiers=list(identifiers.values()))
(ROOT/'evidence/historical-screening.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps(dict(commits=len(commits),contentObjects=len(records),findings=[r for r in records if any(r['screening'].values())],emails=[r for r in identifiers.values() if r['category']=='email']),indent=2))
