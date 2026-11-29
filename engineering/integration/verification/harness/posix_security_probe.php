<?php

declare(strict_types=1);

/**
 * Standalone native Linux POSIX security probe for SC-WEB-RELEASE-001 R04.
 * Runs inside an isolated unprivileged Linux container on native ext4/Docker volume storage.
 */
require '/work/app/vendor/autoload.php';

use App\Enums\Language;
use App\Framework\Storage;
use App\Models\ContactMessage;
use App\Services\FileMailer;
use App\Services\FileRateLimiter;
use App\Services\Interfaces\IMailer;
use App\Services\Interfaces\IRateLimiter;
use App\Services\MailFormatter;

$base = '/work/posix-probe-' . bin2hex(random_bytes(4));
mkdir($base, 0700, true);
chmod($base, 0700);
$results = [];

// 1. Named pipe (FIFO) rejection without blocking on Storage & FileRateLimiter
$fifoDir = $base . '/fifo';
mkdir($fifoDir, 0700, true);
chmod($fifoDir, 0700);
exec('mkfifo -m 0600 ' . escapeshellarg($fifoDir . '/app.key'));
$fifoKeyRejected = false;
try {
    (new Storage($fifoDir))->secret();
} catch (RuntimeException) {
    $fifoKeyRejected = true;
}
$results['fifoAppKeyRejected'] = $fifoKeyRejected;

$fifoRl = $fifoDir . '/rl.json';
exec('mkfifo -m 0600 ' . escapeshellarg($fifoRl));
$rlFifo = (new FileRateLimiter($fifoRl, str_repeat('a', 64)))
    ->withHooks(logger: static function (string $m): void {});
$results['fifoRateLimitRejected'] = ($rlFifo->attempt('198.51.100.50') === IRateLimiter::UNAVAILABLE);

// 2. Live symlink pointing outside private storage root rejected & external target untouched
$outside = $base . '/outside-target.txt';
file_put_contents($outside, 'ORIGINAL-OUTSIDE');
chmod($outside, 0600);
$symDir = $base . '/sym';
mkdir($symDir, 0700, true);
chmod($symDir, 0700);
symlink($outside, $symDir . '/app.key');
$liveSymKeyRejected = false;
try {
    (new Storage($symDir))->secret();
} catch (RuntimeException) {
    $liveSymKeyRejected = true;
}
$results['liveSymlinkKeyRejected'] = $liveSymKeyRejected;
$results['outsideTargetUntouched'] = (file_get_contents($outside) === 'ORIGINAL-OUTSIDE');

// 3. Dangling symlink at FileMailer directory rejected & target never created
$danglingMailDir = $base . '/dangling-unsent';
$neverDir = $base . '/never-created-dir';
symlink($neverDir, $danglingMailDir);
$fm = (new FileMailer($danglingMailDir, new MailFormatter('website@shivacomputers.nl', 'Shiva'), true))
    ->withHooks(logger: static function (string $m): void {});
$msg = new ContactMessage('Jan', 'jan@example.com', '', 'Synthetic message body.', Language::English);
$results['danglingMailerDirRejected'] = ($fm->send($msg) === IMailer::FAILED) && !file_exists($neverDir);

// 4. Native 0700/0600 + stable lock inode preserved across failed-permission retries and recovery
$stableDir = $base . '/stable';
$st = new Storage($stableDir);
$sec1 = $st->secret();
$lockInodeBefore = fileinode($stableDir . '/app.key.lock');
chmod($stableDir . '/app.key.lock', 0644);
$fail1 = false;
try {
    $st->secret();
} catch (RuntimeException) {
    $fail1 = true;
}
$fail2 = false;
try {
    $st->secret();
} catch (RuntimeException) {
    $fail2 = true;
}
$lockInodeAfterFails = fileinode($stableDir . '/app.key.lock');
chmod($stableDir . '/app.key.lock', 0600);
$sec2 = $st->secret();
$lockInodeAfterRecover = fileinode($stableDir . '/app.key.lock');
$results['stableLockInodePreserved'] = (
    $fail1
    && $fail2
    && $sec1 === $sec2
    && $lockInodeBefore === $lockInodeAfterFails
    && $lockInodeBefore === $lockInodeAfterRecover
);
$results['nativeDirMode0700'] = ((fileperms($stableDir) & 0777) === 0700);
$results['nativeKeyMode0600'] = ((fileperms($stableDir . '/app.key') & 0777) === 0600);
$results['nativeLockMode0600'] = ((fileperms($stableDir . '/app.key.lock') & 0777) === 0600);

// 5. Verify execution as unprivileged non-root user
$results['runningUid'] = posix_geteuid();
$results['runningAsUnprivileged'] = (posix_geteuid() !== 0);

echo json_encode($results, JSON_PRETTY_PRINT) . "\n";
exit(in_array(false, $results, true) ? 1 : 0);
