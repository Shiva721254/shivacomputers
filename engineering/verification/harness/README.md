# Standalone Linux Matrix Verifier — `SC-WEB-RELEASE-001` R04

Reproducible, portable, zero-host-path verification utility for independently reproducing the isolated Linux Docker PHP `8.2`, `8.3`, and `8.5` verification of frozen candidate `55dbdcb1a9cebf05ae709a38547fb32fce178f62` (tree `803de4832f810ed3de952721bb9212b7e344598e`).

## 1. Prerequisites

- Docker Engine (Linux containers enabled; no Docker socket mount is passed to containers).
- Either **Python 3.10+** (cross-platform: Linux, macOS, Windows) for `verify_linux_matrix.py`, OR **Bash 4+** (Linux/macOS) for `verify_linux_matrix.sh`.
- Network access during the dependency preparation container only (to pull pinned images and install the 28 locked Composer packages from `composer.lock`); **all test execution runs offline (`--network=none`)**.

## 2. Pinned Immutable Image Digests

| Component | Pinned Digest | Verified Patch Version |
|---|---|---|
| PHP 8.2 CLI | `php@sha256:82eed64c00d19d2903de7f2ee86d37a9e960d4870947dc16c2f555594f472cbd` | `PHP 8.2.36 (cli)` — Debian GNU/Linux 13 (`trixie`) |
| PHP 8.3 CLI | `php@sha256:a59cecda6bd7ba9b117d3f1047963fdd6e04f8a87012401831ef3caf44324f9a` | `PHP 8.3.37 (cli)` — Debian GNU/Linux 13 (`trixie`) |
| PHP 8.5 CLI | `php@sha256:e33c9c494e41d56e18c4e9609b98dbdeac68682916cd7d2917582492a6e15618` | `PHP 8.5.13 (cli)` — Debian GNU/Linux 13 (`trixie`) |
| Composer 2 | `composer@sha256:5190d9b445add2fa26090108273cb1ef1e1af98175201c737b85b3c4f90fbf7c` | `Composer version 2.11.1` |

## 3. Exact Execution Instructions

### Option A — Verify directly from `SC-WEB-RELEASE-001-R04-Candidate.zip` (Recommended, Python 3)

```bash
# Optional dry-run (validates ZIP source files & prints pinned digests without invoking Docker)
python3 verify_linux_matrix.py \
  --archive /path/to/SC-WEB-RELEASE-001-R04-Candidate.zip \
  --output ./r04-verify-out \
  --dry-run

# Full isolated Linux Docker verification across PHP 8.2, 8.3, and 8.5
python3 verify_linux_matrix.py \
  --archive /path/to/SC-WEB-RELEASE-001-R04-Candidate.zip \
  --output ./r04-verify-out
```

### Option B — Verify from an extracted source directory or Git checkout (Python 3)

```bash
python3 verify_linux_matrix.py \
  --source /path/to/shivacomputers-web \
  --output ./r04-verify-out
```

### Option C — Bash equivalent (Linux / macOS)

```bash
chmod +x verify_linux_matrix.sh
./verify_linux_matrix.sh /path/to/extracted/source ./r04-verify-out
```

## 4. Security & Isolation Guarantees Enforced by the Verifier

1. **No host bind mounts for POSIX tests:** Source files are streamed via `tar` into a dedicated Docker-managed Linux volume (`ext4`), guaranteeing genuine kernel-enforced `0700`/`0600` modes, inodes, hard links (`@link`), symlinks, and FIFOs (`mkfifo`).
2. **Unprivileged execution:** Every lint, PHPUnit, concurrency, and POSIX object-validation test runs as `--user 33:33` (`www-data`), never as `root` (`runningAsUnprivileged: true`).
3. **Offline verification:** Verification containers run with `--network=none`, zero published ports, zero Docker socket mounts, zero host SSH/credential mounts, and `MAIL_TRANSPORT=file` (zero real email delivery).
4. **Strict lockfile fidelity:** Runs `composer install --no-interaction --no-progress --prefer-dist` followed by `composer check-platform-reqs --no-interaction` without `composer update` or `--ignore-platform-reqs`.
5. **Automatic verified cleanup:** Every container (`--rm`) and volume is deleted in a `finally:` / `trap` block, and leftover resources matching `--prefix` are queried and asserted empty (`cleanupVerified: true`).

## 5. Expected Pass Criteria (Frozen Candidate `55dbdcb1` / Tree `803de483`)

For each of PHP `8.2`, `8.3`, and `8.5`:
- `composer install`: `28 installs, 0 updates, 0 removals`, exit `0`.
- `composer check-platform-reqs`: all 9 requirements (`php`, `ext-dom`, `ext-filter`, `ext-json`, `ext-libxml`, `ext-mbstring`, `ext-phar`, `ext-tokenizer`, `ext-xmlwriter`) `success`, exit `0`.
- `php -l`: `108` PHP files checked, `0` syntax errors.
- `vendor/bin/phpunit`: **`246 tests, 1,743 assertions, 0 failures, 0 errors, 0 skipped`**, mechanically valid JUnit XML (`junit-php-{8.2,8.3,8.5}.xml`).
- `posix_security_probe.php`: all 11 fields pass (`fifoAppKeyRejected`, `fifoRateLimitRejected`, `liveSymlinkKeyRejected`, `outsideTargetUntouched`, `danglingMailerDirRejected`, `stableLockInodePreserved`, `nativeDirMode0700`, `nativeKeyMode0600`, `nativeLockMode0600`, `runningUid: 33`, `runningAsUnprivileged: true`).
- Cleanup: `cleanupVerified: true`, `leftoverContainers: []`, `leftoverVolumes: []`.

## 6. Manual Cleanup Check Command

```bash
docker ps -a --filter "name=sc-r04-verify" --format "{{.Names}}"
docker volume ls --filter "name=sc-r04-verify" --format "{{.Name}}"
```
Both commands must return empty output.
