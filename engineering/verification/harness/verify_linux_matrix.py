#!/usr/bin/env python3
"""Standalone isolated Linux Docker matrix verifier for SC-WEB-RELEASE-001 R04 (PHP 8.2 / 8.3 / 8.5).

Zero hardcoded host paths. Runs against either a Candidate ZIP archive (`--archive`)
or an extracted source directory (`--source`), using pinned immutable image digests,
native Linux Docker volumes, unprivileged uid=33 (www-data), offline verification
(`--network=none`), locked `composer install`, `composer check-platform-reqs`,
syntax lint, full PHPUnit with XML-validated JUnit output, native POSIX object probes,
and verified container/volume cleanup.
"""
import argparse
import io
import json
import subprocess
import sys
import tarfile
import tempfile
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

COMPOSER_IMAGE = "composer@sha256:5190d9b445add2fa26090108273cb1ef1e1af98175201c737b85b3c4f90fbf7c"
PINNED_RUNTIMES = {
    "8.2": "php@sha256:82eed64c00d19d2903de7f2ee86d37a9e960d4870947dc16c2f555594f472cbd",
    "8.3": "php@sha256:a59cecda6bd7ba9b117d3f1047963fdd6e04f8a87012401831ef3caf44324f9a",
    "8.5": "php@sha256:e33c9c494e41d56e18c4e9609b98dbdeac68682916cd7d2917582492a6e15618",
}
BINARY_SUFFIXES = {".jpg", ".jpeg", ".png", ".ico", ".woff2"}
EXCLUDED_PREFIXES = ("vendor/", ".git/", "storage/")


def run_cmd(cmd: list[str], check: bool = True, input_bytes: bytes | None = None) -> subprocess.CompletedProcess:
    return subprocess.run(cmd, input=input_bytes, capture_output=True, check=check)


def build_tar_from_archive(archive_path: Path, tar_path: Path) -> int:
    count = 0
    with zipfile.ZipFile(archive_path, "r") as zf, tarfile.open(tar_path, "w") as tf:
        for name in sorted(zf.namelist()):
            if not name.startswith("source/") or name.endswith("/"):
                continue
            rel = name[len("source/"):]
            if rel.startswith(EXCLUDED_PREFIXES):
                continue
            raw = zf.read(name)
            ti = tarfile.TarInfo(name=rel)
            ti.size = len(raw)
            ti.mode = 0o644
            tf.addfile(ti, io.BytesIO(raw))
            count += 1
    return count


def build_tar_from_source(source_dir: Path, tar_path: Path) -> int:
    count = 0
    with tarfile.open(tar_path, "w") as tf:
        for path in sorted(source_dir.rglob("*")):
            if not path.is_file():
                continue
            rel = path.relative_to(source_dir).as_posix()
            if rel.startswith(EXCLUDED_PREFIXES):
                continue
            raw = path.read_bytes()
            if path.suffix.lower() not in BINARY_SUFFIXES:
                raw = raw.replace(b"\r\n", b"\n")
            ti = tarfile.TarInfo(name=rel)
            ti.size = len(raw)
            ti.mode = 0o644
            tf.addfile(ti, io.BytesIO(raw))
            count += 1
    return count


def parse_junit(junit_text: str) -> dict:
    root = ET.fromstring(junit_text)
    suite = root.find("testsuite")
    if suite is None:
        raise ValueError("Missing root <testsuite> element in JUnit XML")
    return {
        "xmlValid": True,
        "tests": int(suite.attrib["tests"]),
        "assertions": int(suite.attrib["assertions"]),
        "failures": int(suite.attrib["failures"]),
        "errors": int(suite.attrib["errors"]),
        "skipped": int(suite.attrib.get("skipped", "0")),
    }


def extract_identity(test_log: str) -> dict:
    lines = test_log.splitlines()
    return {
        "phpVersion": next((l.strip() for l in lines if l.startswith("PHP ")), ""),
        "os": next((l.strip() for l in lines if l.startswith("PRETTY_NAME=")), ""),
        "user": next((l.strip() for l in lines if l.startswith("uid=")), ""),
        "composer": next((l.strip() for l in lines if l.startswith("Composer version")), ""),
        "networkDisabled": True,
        "storageType": "Dedicated Docker volume (native Linux filesystem)",
    }


def verify_single_runtime(
    ver: str,
    digest: str,
    tar_bytes: bytes,
    probe_bytes: bytes,
    out_dir: Path,
    prefix: str,
) -> dict:
    tag = ver.replace(".", "")
    vol_name = f"{prefix}-vol-{tag}"
    prep_name = f"{prefix}-prep-{tag}"
    test_name = f"{prefix}-test-{tag}"

    for cname in (prep_name, test_name):
        run_cmd(["docker", "rm", "-f", cname], check=False)
    run_cmd(["docker", "volume", "rm", "-f", vol_name], check=False)
    run_cmd(["docker", "volume", "create", vol_name])

    record = {"phpMinor": ver, "imageDigest": digest, "composerImageDigest": COMPOSER_IMAGE, "volumeName": vol_name, "steps": {}}
    try:
        seed_cmd = "set -e; mkdir -p /work/app /work/out /work/composer-cache; tar -xf - -C /work/app; chown -R 33:33 /work"
        run_cmd(["docker", "run", "--rm", "-i", "--name", f"{prefix}-seed-{tag}", "-v", f"{vol_name}:/work", digest, "bash", "-lc", seed_cmd], input_bytes=tar_bytes)
        run_cmd(["docker", "run", "--rm", "-i", "--name", f"{prefix}-probe-{tag}", "-v", f"{vol_name}:/work", digest, "bash", "-lc", "cat > /work/posix_probe.php && chown 33:33 /work/posix_probe.php"], input_bytes=probe_bytes)
        run_cmd(["docker", "run", "--rm", "--name", f"{prefix}-cbin-{tag}", "-v", f"{vol_name}:/work", COMPOSER_IMAGE, "sh", "-lc", "cp /usr/bin/composer /work/composer && chmod 755 /work/composer"])

        prep_cmd = (
            "set -e; apt-get update -qq >/dev/null && apt-get install -y -qq --no-install-recommends unzip >/dev/null; "
            "cd /work/app; "
            "su -s /bin/bash www-data -c 'COMPOSER_HOME=/work/composer-cache /work/composer --version'; "
            "su -s /bin/bash www-data -c 'COMPOSER_HOME=/work/composer-cache /work/composer install --no-interaction --no-progress --prefer-dist'; "
            "su -s /bin/bash www-data -c 'COMPOSER_HOME=/work/composer-cache /work/composer check-platform-reqs --no-interaction'; "
            "mkdir -p /work/storage-phpunit && chown -R 33:33 /work && chmod 700 /work/storage-phpunit"
        )
        prep = run_cmd(["docker", "run", "--rm", "--name", prep_name, "-v", f"{vol_name}:/work", digest, "bash", "-lc", prep_cmd], check=False)
        (out_dir / f"php-{ver}-prep.log").write_text(prep.stdout.decode("utf-8", "replace") + "\n" + prep.stderr.decode("utf-8", "replace"), encoding="utf-8", newline="\n")
        record["steps"]["composerInstallAndPlatformReqs"] = {"exitCode": prep.returncode, "passed": prep.returncode == 0, "logFile": f"php-{ver}-prep.log"}
        if prep.returncode != 0:
            return record

        test_cmd = (
            "set -e; echo '=== IDENTITY ==='; id; echo '=== OS ==='; grep -E '^(PRETTY_NAME|VERSION_ID)=' /etc/os-release; "
            "echo '=== FILESYSTEM ==='; df -T /work /tmp; echo '=== PHP VERSION ==='; php -v; "
            "echo '=== PHP EXTENSIONS ==='; php -m | tr '\\n' ' '; echo ''; "
            "echo '=== COMPOSER VERSION ==='; COMPOSER_HOME=/work/composer-cache /work/composer --version; "
            "echo '=== LINT ==='; cd /work/app; "
            "find config data public shiva-nav src tests translations -name '*.php' -print0 | xargs -0 -n1 php -l >/work/out/lint.log; wc -l /work/out/lint.log; "
            "echo '=== PHPUNIT ==='; APP_ENV=development MAIL_TRANSPORT=file STORAGE_PATH=/work/storage-phpunit vendor/bin/phpunit --log-junit /work/out/junit.xml; "
            "echo '=== POSIX EXTRA PROBE ==='; php /work/posix_probe.php > /work/out/posix-probe.json; cat /work/out/posix-probe.json"
        )
        test_res = run_cmd(["docker", "run", "--rm", "--name", test_name, "--network=none", "--user", "33:33", "-v", f"{vol_name}:/work", digest, "bash", "-lc", test_cmd], check=False)
        test_log = test_res.stdout.decode("utf-8", "replace") + "\n" + test_res.stderr.decode("utf-8", "replace")
        (out_dir / f"php-{ver}-test.log").write_text(test_log, encoding="utf-8", newline="\n")

        junit_text = run_cmd(["docker", "run", "--rm", "--network=none", "-v", f"{vol_name}:/work:ro", digest, "cat", "/work/out/junit.xml"], check=False).stdout.decode("utf-8", "replace")
        probe_text = run_cmd(["docker", "run", "--rm", "--network=none", "-v", f"{vol_name}:/work:ro", digest, "cat", "/work/out/posix-probe.json"], check=False).stdout.decode("utf-8", "replace")
        (out_dir / f"junit-php-{ver}.xml").write_text(junit_text.replace("\r\n", "\n"), encoding="utf-8", newline="\n")
        (out_dir / f"posix-probe-php-{ver}.json").write_text(probe_text.replace("\r\n", "\n"), encoding="utf-8", newline="\n")

        junit = parse_junit(junit_text)
        probe = json.loads(probe_text) if probe_text.strip() else {}
        passed = test_res.returncode == 0 and junit["failures"] == 0 and junit["errors"] == 0 and junit["skipped"] == 0 and all(v is not False for v in probe.values()) and probe.get("runningAsUnprivileged") is True
        record["runtimeIdentity"] = extract_identity(test_log)
        record["junit"] = junit
        record["posixExtraProbe"] = probe
        record["steps"]["offlineUnprivilegedVerification"] = {"exitCode": test_res.returncode, "passed": passed, "logFile": f"php-{ver}-test.log", "junitFile": f"junit-php-{ver}.xml", "probeFile": f"posix-probe-php-{ver}.json"}
        return record
    finally:
        for cname in (prep_name, test_name):
            run_cmd(["docker", "rm", "-f", cname], check=False)
        run_cmd(["docker", "volume", "rm", "-f", vol_name], check=False)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Isolated Linux Docker verifier for SC-WEB-RELEASE-001 R04 (PHP 8.2 / 8.3 / 8.5).")
    src = parser.add_mutually_exclusive_group(required=True)
    src.add_argument("--archive", type=Path, help="Path to SC-WEB-RELEASE-001-R04-Candidate.zip")
    src.add_argument("--source", type=Path, help="Path to extracted candidate source directory (containing composer.lock)")
    parser.add_argument("--output", type=Path, required=True, help="Directory where logs, JUnit XMLs, probes, and matrix JSON will be written")
    parser.add_argument("--php", default="8.2,8.3,8.5", help="Comma-separated PHP minor versions to run (subset of 8.2,8.3,8.5)")
    parser.add_argument("--prefix", default="sc-r04-verify", help="Container/volume name prefix for isolated cleanup")
    parser.add_argument("--dry-run", action="store_true", help="Validate inputs and print planned pinned images without launching Docker")
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    selected = [v.strip() for v in args.php.split(",") if v.strip()]
    unknown = [v for v in selected if v not in PINNED_RUNTIMES]
    if unknown:
        print(f"Unsupported PHP versions requested: {unknown} (allowed: {sorted(PINNED_RUNTIMES)})", file=sys.stderr)
        return 2

    probe_path = Path(__file__).resolve().parent / "posix_security_probe.php"
    if not probe_path.is_file():
        print(f"Missing companion probe script: {probe_path}", file=sys.stderr)
        return 2

    with tempfile.TemporaryDirectory(prefix="sc-r04-tar-") as tmp:
        tar_path = Path(tmp) / "candidate.tar"
        file_count = build_tar_from_archive(args.archive, tar_path) if args.archive else build_tar_from_source(args.source, tar_path)
        if file_count == 0:
            print("No candidate source files found.", file=sys.stderr)
            return 2
        if args.dry_run:
            print(json.dumps({"dryRun": True, "sourceFilesPackaged": file_count, "composerImage": COMPOSER_IMAGE, "runtimes": {v: PINNED_RUNTIMES[v] for v in selected}}, indent=2))
            return 0

        args.output.mkdir(parents=True, exist_ok=True)
        tar_bytes = tar_path.read_bytes()
        probe_bytes = probe_path.read_bytes()

    matrix = {"runtimes": {}, "cleanupVerified": False}
    all_ok = True
    for ver in selected:
        print(f"--- Verifying PHP {ver} ({PINNED_RUNTIMES[ver]}) ---", flush=True)
        res = verify_single_runtime(ver, PINNED_RUNTIMES[ver], tar_bytes, probe_bytes, args.output, args.prefix)
        matrix["runtimes"][ver] = res
        ok = res["steps"].get("offlineUnprivilegedVerification", {}).get("passed", False)
        print(f"PHP {ver}: passed={ok} | junit={res.get('junit', {})}", flush=True)
        all_ok = all_ok and ok

    left_c = run_cmd(["docker", "ps", "-a", "--filter", f"name={args.prefix}", "--format", "{{.Names}}"]).stdout.decode().strip()
    left_v = run_cmd(["docker", "volume", "ls", "--filter", f"name={args.prefix}", "--format", "{{.Name}}"]).stdout.decode().strip()
    matrix["cleanupVerified"] = (left_c == "" and left_v == "")
    matrix["leftoverContainers"] = left_c.splitlines() if left_c else []
    matrix["leftoverVolumes"] = left_v.splitlines() if left_v else []
    (args.output / "linux-runtime-matrix.json").write_text(json.dumps(matrix, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"CLEANUP VERIFIED: {matrix['cleanupVerified']} | ALL RUNTIMES PASSED: {all_ok}")
    return 0 if (all_ok and matrix["cleanupVerified"]) else 1


if __name__ == "__main__":
    sys.exit(main())
