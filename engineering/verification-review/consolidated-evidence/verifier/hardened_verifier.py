"""Independent R04 verifier derived from the submitted Python harness; no source writes."""
import hashlib
import io
import json
import re
import subprocess
import sys
import tarfile
import uuid
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'verification-review' / 'runtime-output'
REPO = Path(r'C:\Users\shiva\Desktop\shiva-computers\sc-web-release-001\worktree')
CANDIDATE = '55dbdcb1a9cebf05ae709a38547fb32fce178f62'
TREE = '803de4832f810ed3de952721bb9212b7e344598e'
SUBMITTED = REPO.parent / 'SC-WEB-RELEASE-001-R04-Integration-Prep.zip'
LABEL = 'nl.shivacomputers.integration-verification'
RUN = 'sc-int-r02-' + uuid.uuid4().hex
IMAGES = {
    '8.2': 'php@sha256:82eed64c00d19d2903de7f2ee86d37a9e960d4870947dc16c2f555594f472cbd',
    '8.3': 'php@sha256:a59cecda6bd7ba9b117d3f1047963fdd6e04f8a87012401831ef3caf44324f9a',
    '8.5': 'php@sha256:e33c9c494e41d56e18c4e9609b98dbdeac68682916cd7d2917582492a6e15618',
}
COMPOSER = 'composer@sha256:5190d9b445add2fa26090108273cb1ef1e1af98175201c737b85b3c4f90fbf7c'
REQUIRED_PROBES = ('fifoAppKeyRejected', 'fifoRateLimitRejected', 'liveSymlinkKeyRejected',
    'outsideTargetUntouched', 'danglingMailerDirRejected', 'stableLockInodePreserved',
    'nativeDirMode0700', 'nativeKeyMode0600', 'nativeLockMode0600', 'runningAsUnprivileged')
EXPECTED_JUNIT = dict(tests=246, assertions=1743, failures=0, errors=0, skipped=0)

def require(condition, reason):
    if not condition:
        raise RuntimeError(reason)

def sanitized(raw):
    text = raw.decode('utf-8', 'replace') if isinstance(raw, bytes) else str(raw)
    text = re.sub(r'(?i)(authorization:\s*(?:bearer|token)\s+)\S+', r'\1[REDACTED]', text)
    text = re.sub(r'gh[pousr]_[A-Za-z0-9_]+|github_pat_[A-Za-z0-9_]+', '[REDACTED]', text)
    text = re.sub(r'(?i)((?:password|secret|api[_-]?key|access[_-]?token)\s*[=:]\s*)[^\s,;]+', r'\1[REDACTED]', text)
    text = re.sub(r'(?i)(https?://)[^\s/@]+:[^\s/@]+@', r'\1[REDACTED]@', text)
    return re.sub(r'[A-Za-z0-9_.+-]+@(?!example\.(?:com|test)\b|[^\s]*\.invalid\b)[A-Za-z0-9.-]+\.[A-Za-z]{2,}', '[REDACTED-EMAIL]', text)

def write_json(path, value):
    path.write_text(json.dumps(value, indent=2) + '\n', encoding='utf-8')

def git(*args):
    result = subprocess.run(['git', '--no-replace-objects', '--no-optional-locks', '-C', str(REPO), *args], capture_output=True)
    require(result.returncode == 0, 'Read-only Git command failed: ' + sanitized(result.stderr))
    return result.stdout

def verify_submission():
    require(hashlib.sha256(SUBMITTED.read_bytes()).hexdigest() == '4466530d0e2b2cf1e9cef6b95674a43a8dff5c8f935b26a56b8c7cf92c5b4470', 'Submitted archive identity differs')
    with zipfile.ZipFile(SUBMITTED) as archive:
        rows = archive.read('SHA256SUMS.txt').decode().splitlines()
        for row in rows:
            digest, name = row.split(maxsplit=1)
            require(hashlib.sha256(archive.read(name.lstrip('*'))).hexdigest() == digest.lower(), 'Submitted checksum mismatch')
        probe = archive.read('tools/linux-matrix-verifier/posix_security_probe.php')
        original = archive.read('tools/linux-matrix-verifier/verify_linux_matrix.py')
    write_json(OUT / 'submitted-harness.json', dict(checksumsPassed=len(rows), archiveSha256=hashlib.sha256(SUBMITTED.read_bytes()).hexdigest(), originalPythonSha256=hashlib.sha256(original).hexdigest(), probeSha256=hashlib.sha256(probe).hexdigest()))
    return probe

def source_entries():
    require(git('rev-parse', CANDIDATE+'^{tree}').decode().strip() == TREE, 'Candidate tree differs')
    entries = []
    for row in git('ls-tree', '-rz', CANDIDATE).split(b'\0'):
        if row:
            meta, path = row.split(b'\t', 1)
            mode, kind, oid = meta.decode().split()
            require(kind == 'blob' and mode == '100644', 'Unexpected tracked object or mode')
            entries.append((path.decode(), oid, git('cat-file', 'blob', oid)))
    require(len(entries) == 139, 'Tracked file count differs')
    return entries

def bind_inventory(entries):
    retained = json.loads((REPO.parent / 'stage-candidate/FILE_INVENTORY.json').read_text())
    actual = [dict(path=p, mode='100644', gitBlob=o, sha256=hashlib.sha256(b).hexdigest(), bytes=len(b)) for p,o,b in entries]
    require(sorted(actual,key=lambda x:x['path']) == sorted(retained,key=lambda x:x['path']), 'Retained inventory differs')
    write_json(OUT / 'source-binding.json', dict(commit=CANDIDATE, tree=TREE, files=actual, lineEndingNormalization=False, untrackedFilesIncluded=False))
    return ''.join(f'{x["sha256"]}  {x["path"]}\n' for x in actual).encode()

def seed_tar(entries, probe):
    stream = io.BytesIO()
    manifest = bind_inventory(entries)
    files = [('app/'+p,b) for p,_,b in entries] + [('source.sha256',manifest), ('posix_probe.php',probe)]
    with tarfile.open(fileobj=stream, mode='w') as archive:
        for name, data in files:
            entry = tarfile.TarInfo(name)
            entry.size, entry.mode, entry.uid, entry.gid = len(data), 0o644, 33, 33
            archive.addfile(entry, io.BytesIO(data))
    return stream.getvalue()

class DockerRun:
    def __init__(self, version):
        self.version = version
        self.path = OUT / version
        self.path.mkdir()
        self.volume = RUN + '-vol-' + version.replace('.','')
        self.containers, self.audit, self.counter = [], [], 0
        self.volume_created = False

    def command(self, args, payload=None, checked=True):
        self.counter += 1
        result = execute_docker(args,payload)
        stem = f'{self.counter:03d}'
        stdout = ('Binary report archive SHA256: '+hashlib.sha256(result.stdout).hexdigest()) if args[:1] == ['start'] and b'\0' in result.stdout else sanitized(result.stdout)
        (self.path / (stem+'-stdout.log')).write_text(stdout, encoding='utf-8')
        (self.path / (stem+'-stderr.log')).write_text(sanitized(result.stderr), encoding='utf-8')
        self.audit.append(dict(command=['docker',*args], exitCode=result.returncode, stdout=stem+'-stdout.log', stderr=stem+'-stderr.log'))
        write_json(self.path/'commands.json',self.audit)
        require(not checked or result.returncode == 0, 'Docker command failed at '+stem)
        return result

    def create_volume(self):
        existing = self.command(['volume','ls','--format','{{.Name}}']).stdout.decode().splitlines()
        require(self.volume not in existing, 'Resource name collision; no deletion permitted')
        self.command(['volume','create','--label',LABEL+'='+RUN,self.volume])
        self.volume_created = True
        self.verify_owned('volume', self.volume)

    def verify_owned(self, kind, identity):
        data = json.loads(self.command([kind,'inspect',identity]).stdout)[0]
        labels = data['Labels'] if kind == 'volume' else data['Config']['Labels']
        require(isinstance(labels, dict) and labels.get(LABEL) == RUN, 'Refusing action on unowned resource')
        return data

    def create_container(self, stage, image, command, online, user):
        name = RUN+'-'+self.version.replace('.','')+'-'+stage
        args = ['create','-i','--name',name,'--label',LABEL+'='+RUN,'--network','bridge' if online else 'none']
        args += ['--user',user,'-e','MAIL_TRANSPORT=file','-e','STORAGE_PATH=/work/storage-phpunit']
        args += ['--mount','type=volume,src='+self.volume+',dst=/work',image,'sh','-c',command]
        identity = self.command(args).stdout.decode().strip()
        self.containers.append(identity)
        data = self.verify_owned('container',identity)
        require(data['HostConfig']['NetworkMode'] == ('bridge' if online else 'none'), 'Network isolation mismatch')
        require(data['Config']['User'] == user, 'UID mismatch')
        require(all(m['Type']=='volume' and m['Name']==self.volume for m in data['Mounts']), 'Unexpected mount')
        return identity

    def stage(self, stage, image, command, payload=None, online=False, user='33:33'):
        identity = self.create_container(stage,image,command,online,user)
        result = self.command(['start','-a','-i',identity],payload,checked=False)
        data = self.verify_owned('container',identity)
        require(not data['State']['Running'], 'Container is unexpectedly running')
        require(data['State']['ExitCode'] == result.returncode, 'Exit code disagreement')
        return result

    def cleanup(self):
        errors = []
        discovered = []
        try:
            discovered = self.command(['ps','-aq','--no-trunc','--filter','label='+LABEL+'='+RUN]).stdout.decode().splitlines()
        except BaseException as error:
            errors.append(sanitized(error))
        self.containers = sorted(set(self.containers) | set(discovered))
        self.cleanup_containers(errors)
        self.cleanup_volume(errors)
        write_json(self.path/'cleanup.json',dict(errors=errors, passed=not errors, execution=RUN))
        require(not errors, 'Cleanup verification failed')

    def cleanup_containers(self, errors):
        for identity in self.containers:
            try:
                self.verify_owned('container',identity)
                self.command(['container','rm','-f',identity])
            except BaseException as error:
                errors.append(sanitized(error))

    def cleanup_volume(self, errors):
        try:
            owned = self.command(['volume','ls','-q','--filter','label='+LABEL+'='+RUN]).stdout.decode().splitlines()
            if self.volume_created or self.volume in owned:
                self.verify_owned('volume',self.volume)
                self.command(['volume','rm',self.volume])
            containers = self.command(['ps','-aq','--filter','label='+LABEL+'='+RUN]).stdout.strip()
            volumes = self.command(['volume','ls','-q','--filter','label='+LABEL+'='+RUN]).stdout.strip()
            require(not containers and not volumes, 'Assignment-owned resources remain')
        except BaseException as error:
            errors.append(sanitized(error))

def execute_docker(args, payload):
    try:
        return subprocess.run(['docker',*args],input=payload,capture_output=True,timeout=1200)
    except subprocess.TimeoutExpired as error:
        return subprocess.CompletedProcess(['docker',*args],124,error.stdout or b'',(error.stderr or b'')+b'\nVerifier command timeout')
    except OSError as error:
        return subprocess.CompletedProcess(['docker',*args],127,b'',sanitized(error).encode())

def validate_junit(raw):
    root = ET.fromstring(raw)
    require(root.tag == 'testsuites' and len(root.findall('testsuite')) == 1, 'Unexpected JUnit root structure')
    suite = root.find('testsuite')
    require(suite is not None, 'JUnit root suite missing')
    counts = {key:int(suite.attrib[key]) for key in EXPECTED_JUNIT}
    require(counts == EXPECTED_JUNIT, 'JUnit counts differ from exact acceptance contract')
    require(len(root.findall('.//testcase')) == 246, 'JUnit testcase count differs')
    require(sum(int(t.attrib['assertions']) for t in root.findall('.//testcase')) == 1743, 'JUnit leaf assertion count differs')
    require(not any(root.findall('.//'+tag) for tag in ('failure','error','skipped')), 'JUnit failure elements present')
    return counts

def validate_probe(raw):
    probe = json.loads(raw)
    require(set(probe) == set(REQUIRED_PROBES) | {'runningUid'}, 'POSIX probe fields differ')
    require(all(probe[key] is True for key in REQUIRED_PROBES), 'POSIX probe failed')
    require(type(probe['runningUid']) is int and probe['runningUid'] == 33, 'POSIX UID differs')
    return probe

def prepare(run, image, source):
    seed = 'set -eu; tar -xf - -C /work; mkdir -p /work/out /work/composer-cache /work/storage-phpunit; chown -R 33:33 /work; chmod 700 /work/storage-phpunit; cd /work/app; sha256sum -c /work/source.sha256'
    require(run.stage('seed',image,seed,source,user='0:0').returncode == 0,'Source seed failed')
    require(run.stage('composer',COMPOSER,'cp /usr/bin/composer /work/composer && chmod 755 /work/composer',user='0:0').returncode == 0,'Composer copy failed')
    command = "set -eu; apt-get update -qq; apt-get install -y -qq --no-install-recommends unzip; cd /work/app; su -s /bin/sh www-data -c 'COMPOSER_HOME=/work/composer-cache /work/composer install --no-interaction --no-progress --prefer-dist --no-scripts --no-plugins'; sha256sum -c /work/source.sha256"
    require(run.stage('prepare',image,command,online=True,user='0:0').returncode == 0,'Locked dependency preparation failed')

def run_checks(run, image, entries):
    commands = {
        'provenance':'id; cat /etc/os-release; df -T /work /tmp; php -v; php -m; /work/composer --version',
        'platform':'cd /work/app && COMPOSER_HOME=/work/composer-cache /work/composer check-platform-reqs --no-interaction',
        'lint':'set -eu; cd /work/app; '+ '; '.join("php -l '"+p+"'" for p,_,_ in entries if p.endswith('.php')),
        'phpunit':'cd /work/app && APP_ENV=development vendor/bin/phpunit --log-junit /work/out/junit.xml',
        'posix':'php /work/posix_probe.php > /work/out/posix-probe.json',
        'source-after':'cd /work/app && sha256sum -c /work/source.sha256',
    }
    for stage, command in commands.items():
        result = run.stage(stage,image,command)
        require(result.returncode == 0,stage+' failed')

def collect_reports(run, image):
    result = run.stage('collect',image,'tar -cf - -C /work/out .')
    require(result.returncode == 0, 'Report collection failed')
    with tarfile.open(fileobj=io.BytesIO(result.stdout)) as archive:
        for member in archive.getmembers():
            if member.isfile():
                require(member.name in ('./junit.xml','./posix-probe.json'),'Unexpected report path')
                (run.path/Path(member.name).name).write_text(sanitized(archive.extractfile(member).read()),encoding='utf-8')

def verify_runtime(version, source, entries):
    run = DockerRun(version)
    record = dict(version=version, commit=CANDIDATE, tree=TREE, passed=False)
    try:
        run.create_volume()
        prepare(run,IMAGES[version],source)
        run_checks(run,IMAGES[version],entries)
        collect_reports(run,IMAGES[version])
        record['junit'] = validate_junit((run.path/'junit.xml').read_bytes())
        record['probe'] = validate_probe((run.path/'posix-probe.json').read_bytes())
        record['passed'] = True
    except BaseException as error:
        record['error'] = sanitized(error)
    finally:
        finish_runtime(run,record)
    return record

def finish_runtime(run, record):
    if run.volume_created and not (run.path/'junit.xml').exists():
        try:
            collect_reports(run,IMAGES[run.version])
        except BaseException as error:
            record['collectionError'] = sanitized(error)
    try:
        run.cleanup()
        record['cleanupPassed'] = True
    except BaseException as error:
        record.update(passed=False,cleanupPassed=False,cleanupError=sanitized(error))
    write_json(run.path/'result.json',record)

def main():
    OUT.mkdir(parents=True,exist_ok=False)
    record = dict(execution=RUN, commit=CANDIDATE, tree=TREE, runtimes=[], exitCode=1)
    try:
        entries = source_entries()
        source = seed_tar(entries,verify_submission())
        for version in IMAGES:
            result = verify_runtime(version,source,entries)
            record['runtimes'].append(result)
            require(result['passed'], 'Runtime gate failed; no automatic retry')
        record['exitCode'] = 0
    except BaseException as error:
        record['error'] = sanitized(error)
    write_json(OUT/'result.json',record)
    print(json.dumps(record,indent=2))
    return record['exitCode']

if __name__ == '__main__':
    sys.exit(main())
