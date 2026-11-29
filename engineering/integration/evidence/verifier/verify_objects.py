import hashlib, json, os, subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'evidence'
SOURCE = Path(r'C:\Users\shiva\Desktop\shiva-computers\sc-web-release-001')
REPO = SOURCE / 'worktree'
BASE = 'ff90aafe4af6da1db46dcf95e00f4b4504f2df34'
CAND = '55dbdcb1a9cebf05ae709a38547fb32fce178f62'
TREE = '803de4832f810ed3de952721bb9212b7e344598e'

def git(*args):
    return subprocess.run(['git', '--no-replace-objects', '--no-optional-locks', '-C', str(REPO), *args], capture_output=True, check=True).stdout

def save(name, data):
    (OUT / name).write_text(json.dumps(data, indent=2) + '\n', encoding='utf-8')

def inventory(ref):
    entries = {}
    for entry in git('ls-tree', '-rz', ref).split(b'\0'):
        if not entry:
            continue
        meta, path = entry.split(b'\t', 1)
        mode, kind, oid = meta.decode().split()
        blob = git('cat-file', kind, oid)
        entries[path.decode()] = dict(mode=mode, gitBlob=oid, sha256=hashlib.sha256(blob).hexdigest(), bytes=len(blob))
    return entries

base, candidate = inventory(BASE), inventory(CAND)
retained = json.loads((SOURCE / 'stage-candidate/FILE_INVENTORY.json').read_text())
scope = json.loads((SOURCE / 'assignment-package/SCOPE.json').read_text())
assert len(candidate) == len(retained) == 139
assert {x['path']: {k:v for k,v in x.items() if k != 'path'} for x in retained} == candidate
protected = set(base) - set(scope['modify_only'])
modified = sorted(p for p in base if candidate.get(p) != base[p])
added = sorted(set(candidate) - set(base))
assert len(protected) == 100 and all(candidate[p] == base[p] for p in protected)
assert len(modified) == 28 and set(modified) <= set(scope['modify_only'])
assert len(added) == 6 and set(added) == set(scope['create_only'])
assert set(base) <= set(candidate)
assert all(candidate[p]['mode'] == base[p]['mode'] for p in base)
assert git('rev-parse', CAND+'^{tree}').decode().strip() == TREE
git('merge-base', '--is-ancestor', BASE, CAND)
chain = git('rev-list', '--parents', CAND).decode().splitlines()
objects = []
for line in chain:
    oid = line.split()[0]
    raw = git('cat-file', 'commit', oid)
    assert hashlib.sha1(b'commit '+str(len(raw)).encode()+b'\0'+raw).hexdigest() == oid
    objects.append(dict(commit=oid, parents=line.split()[1:], rawCommitSha256=hashlib.sha256(raw).hexdigest()))
save('git-ancestry.json', dict(candidate=CAND, tree=TREE, baseline=BASE, mergeBaseExitCode=0, shallow=git('rev-parse','--is-shallow-repository').decode().strip(), replacements=git('replace','-l').decode(), status=git('status','--porcelain').decode(), origin=git('remote','get-url','origin').decode().strip(), completeAncestorChain=objects))
save('protected-file-verification.json', dict(status='PASS', tracked=139, protected=sorted(protected), modified=modified, added=added, deleted=[], modeChanges=[], retainedInventoryExactMatch=True, inventory=candidate))
new = git('rev-list','--objects', CAND, '^'+BASE).decode().splitlines()
review = []
review_dir = ROOT / 'verification/history'
review_dir.mkdir(exist_ok=True)
for line in new:
    oid, _, path = line.partition(' ')
    kind = git('cat-file','-t',oid).decode().strip()
    raw = git('cat-file',kind,oid)
    review.append(dict(object=oid,type=kind,path=path,bytes=len(raw),sha256=hashlib.sha256(raw).hexdigest(),binary=(b'\0' in raw) if kind=='blob' else None))
    if kind in ('blob','commit'):
        (review_dir / (oid+'.txt')).write_bytes(raw)
save('newly-reachable-objects.json', review)
print(json.dumps(dict(stage1='PASS', ancestorCommits=len(chain), newObjects=len(new), newBlobs=sum(x['type']=='blob' for x in review))))
