"""Read-only evidence audit and local packaging; no Docker or GitHub execution."""
import ast
import hashlib
import io
import json
import shutil
import sys
import unittest
import zipfile
from pathlib import Path
import hardened_verifier as v

ROOT = v.ROOT
OUT = ROOT/'verification-review'/'consolidated-evidence'
RUNTIME = ROOT/'evidence/independent-linux-resumed'


def digest(data):
    return hashlib.sha256(data).hexdigest()


def save(name, value):
    (OUT/name).write_text(json.dumps(value, indent=2)+'\n', encoding='utf-8')


def test_local():
    suite = unittest.defaultTestLoader.discover(str(ROOT/'verification-review'), pattern='test_*.py')
    stream = io.StringIO()
    result = unittest.TextTestRunner(stream=stream, verbosity=2).run(suite)
    (OUT/'offline-tests.log').write_text(stream.getvalue(), encoding='utf-8')
    summary = dict(tests=result.testsRun, failures=len(result.failures), errors=len(result.errors), skipped=len(result.skipped))
    summary['exitCode'] = 0 if result.wasSuccessful() else 1
    save('offline-tests.json', summary)
    v.require(result.wasSuccessful(), 'Offline tests failed')
    return summary


def verify_sources():
    entries = v.source_entries()
    actual = [dict(path=p, mode='100644', gitBlob=o, sha256=digest(b), bytes=len(b)) for p,o,b in entries]
    binding = json.loads((RUNTIME/'source-binding.json').read_text())
    retained = json.loads((v.REPO.parent/'stage-candidate/FILE_INVENTORY.json').read_text())
    v.require(actual == binding['files'] and actual == retained, 'Source inventory mismatch')
    v.require(binding['commit'] == v.CANDIDATE and binding['tree'] == v.TREE, 'Binding identity mismatch')
    save('source-binding.json', binding)
    return entries


def verify_git_objects(entries):
    ancestry = json.loads((ROOT/'evidence/git-ancestry.json').read_text())
    v.git('merge-base', '--is-ancestor', ancestry['baseline'], v.CANDIDATE)
    for row in ancestry['completeAncestorChain']:
        raw = v.git('cat-file', 'commit', row['commit'])
        v.require(digest(raw) == row['rawCommitSha256'], 'Ancestor object mismatch')
        oid = hashlib.sha1(b'commit '+str(len(raw)).encode()+b'\0'+raw).hexdigest()
        v.require(oid == row['commit'], 'Commit hash mismatch')
    history = json.loads((ROOT/'evidence/newly-reachable-objects.json').read_text())
    for row in history:
        v.require(digest(v.git('cat-file', row['type'], row['object'])) == row['sha256'], 'History object mismatch')
    save('object-reaudit.json', dict(ancestors=len(ancestry['completeAncestorChain']), newlyReachable=len(history), exitCode=0))


def verify_protected(entries):
    report = json.loads((ROOT/'evidence/protected-file-verification.json').read_text())
    actual = {p:dict(mode='100644', gitBlob=o, sha256=digest(b), bytes=len(b)) for p,o,b in entries}
    v.require(actual == report['inventory'], 'Protected inventory differs')
    v.require(len(report['protected']) == 100 and len(report['modified']) == 28, 'Protected counts differ')
    v.require(len(report['added']) == 6 and not report['deleted'] and not report['modeChanges'], 'Delta differs')
    for path in report['protected']:
        v.require(digest(v.git('show', 'ff90aafe4af6da1db46dcf95e00f4b4504f2df34:'+path)) == actual[path]['sha256'], 'Protected bytes differ')
    save('protected-file-verification.json', report)


def verify_commands(version, execution):
    folder = RUNTIME/version
    commands = json.loads((folder/'commands.json').read_text())
    for row in commands:
        v.require(row['exitCode'] == 0, 'Recorded command failure')
        v.require(all((folder/row[k]).is_file() for k in ('stdout', 'stderr')), 'Missing command log')
    creates = [r['command'] for r in commands if r['command'][1:2] == ['create']]
    for command in creates:
        v.require(v.LABEL+'='+execution in command, 'Missing ownership label')
        if command[command.index('--network')+1] != 'none':
            v.require(command[command.index('--name')+1].endswith('-prepare'), 'Unexpected online stage')
    audit_offline_stages(creates)
    return len(commands)


def audit_offline_stages(creates):
    stages = ('provenance', 'platform', 'lint', 'phpunit', 'posix', 'source-after', 'collect')
    for stage in stages:
        found = [c for c in creates if c[c.index('--name')+1].endswith('-'+stage)]
        v.require(len(found) == 1, 'Missing or duplicated stage: '+stage)
        command = found[0]
        v.require(command[command.index('--network')+1] == 'none', 'Stage online')
        v.require(command[command.index('--user')+1] == '33:33', 'Stage privileged')
        v.require('MAIL_TRANSPORT=file' in command, 'Mail transport mismatch')
        v.require(command[command.index('--mount')+1].startswith('type=volume,'), 'Non-native storage')


def verify_runtime(version, execution):
    folder = RUNTIME/version
    result = json.loads((folder/'result.json').read_text())
    v.require(result['commit'] == v.CANDIDATE and result['tree'] == v.TREE, 'Runtime identity mismatch')
    counts = v.validate_junit((folder/'junit.xml').read_bytes())
    probe = v.validate_probe((folder/'posix-probe.json').read_bytes())
    cleanup = json.loads((folder/'cleanup.json').read_text())
    v.require(result['passed'] and result['cleanupPassed'] and cleanup['passed'] and not cleanup['errors'], 'Cleanup not passed')
    count = verify_commands(version, execution)
    return dict(version=version, junit=counts, probe=probe, commands=count, cleanupPassed=True, evidence='retained execution; independently revalidated')


def verify_old_manifest():
    rows = (ROOT/'evidence/SHA256SUMS.txt').read_text().splitlines()
    for row in rows:
        expected, name = row.split(maxsplit=1)
        v.require(digest((ROOT/'evidence'/name.lstrip('*')).read_bytes()) == expected, 'Retained manifest mismatch: '+name)
    save('retained-manifest-check.json', dict(checked=len(rows), exitCode=0))


def copy_evidence():
    shutil.copytree(RUNTIME, OUT/'retained-linux')
    names = ('git-ancestry.json', 'newly-reachable-objects.json', 'historical-confidentiality-review.json', 'historical-screening.json')
    for name in names:
        shutil.copy2(ROOT/'evidence'/name, OUT/name)
    target = OUT/'verifier'
    target.mkdir()
    for path in (ROOT/'verification-review').glob('*.py'):
        shutil.copy2(path, target/path.name)
    shutil.copy2(ROOT/'verification/hardened_verifier.py', target/'previous_hardened_verifier.py')


def package():
    paths = sorted(p for p in OUT.rglob('*') if p.is_file())
    manifest = ''.join(digest(p.read_bytes())+'  '+p.relative_to(OUT).as_posix()+'\n' for p in paths)
    (OUT/'SHA256SUMS.txt').write_text(manifest, encoding='utf-8')
    archive = ROOT/'SC-WEB-INTEGRATION-001-R02-Consolidated-Review-Evidence.zip'
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as z:
        for path in sorted(OUT.rglob('*')):
            if path.is_file():
                z.write(path, path.relative_to(OUT).as_posix())
    check_archive(archive)
    archive.with_suffix('.zip.sha256').write_text(digest(archive.read_bytes())+'  '+archive.name+'\n')
    print(json.dumps(dict(archive=str(archive), sha256=digest(archive.read_bytes()), manifestFiles=len(paths))))


def check_archive(archive):
    with zipfile.ZipFile(archive) as z:
        v.require(z.testzip() is None, 'ZIP integrity failure')
        for row in z.read('SHA256SUMS.txt').decode().splitlines():
            expected, name = row.split(maxsplit=1)
            v.require(digest(z.read(name)) == expected, 'Packaged checksum differs')


def main():
    OUT.mkdir(exist_ok=False)
    tests = test_local()
    verify_old_manifest()
    entries = verify_sources()
    verify_git_objects(entries)
    verify_protected(entries)
    original = json.loads((RUNTIME/'result.json').read_text())
    runtimes = [verify_runtime(version, original['execution']) for version in v.IMAGES]
    save('runtime-reaudit.json', dict(execution=original['execution'], runtimes=runtimes, exitCode=0))
    copy_evidence()
    write_report(tests, original['execution'])
    package()


def write_report(tests, execution):
    gates = {f'INT-V0{i}':'PASS — offline implementation review and tests' for i in range(1,7)}
    report = dict(assignment='SC-WEB-INTEGRATION-001-R02 supplementary review', gates=gates, localTests=tests,
        commit=v.CANDIDATE, tree=v.TREE, retainedRuntimeExecution=execution,
        runtimeLimitation='The revised verifier was not executed against Docker; new cleanup failure paths were tested using mocks. Historical Linux matrix was revalidated, not rerun.',
        externalActions='None. No hosting, credential, GitHub, branch, workflow or production changes.',
        blockers=['Deployment readiness remains pending and is assigned separately to Antigravity.'],
        remediation=['Persist launch failures as exit 127 with sanitized stderr.', 'Continue known-resource cleanup after discovery failure.', 'Reject null ownership labels.', 'Validate leaf assertion totals and exactly one root suite.', 'Redact common secret assignments.'])
    save('acceptance-register.json', report)


if __name__ == '__main__':
    main()
