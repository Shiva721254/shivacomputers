<?php

declare(strict_types=1);

namespace ScBms\Backup;

use RuntimeException;
use ScBms\Mail\IMailer;
use ScBms\Mail\OutgoingMail;

/**
 * Daily backup: the database, compressed and encrypted, written to the backup folder on the server
 * and (when an address is set) e-mailed, so a copy always exists outside the hosting.
 */
final class BackupService
{
    public const KEEP = 30;
    private const PATTERN = 'scbms-*.sql.gz.enc';

    public function __construct(
        private readonly DatabaseDumper $dumper,
        private readonly BackupCipher $cipher,
        private readonly IMailer $mailer,
        private readonly BackupSettings $settings,
    ) {
    }

    /** @return string the path of the new backup file */
    public function create(): string
    {
        $sealed = $this->cipher->encrypt((string) gzencode($this->dumper->dump(), 9));
        $path = $this->write($sealed);
        $this->prune();
        $this->mail(basename($path), $sealed);
        return $path;
    }

    /** Turns a backup file back into SQL that can be imported with the database tool. */
    public function decrypt(string $file): string
    {
        $sealed = is_file($file) ? (string) file_get_contents($file) : throw new RuntimeException("File not found: {$file}");
        $sql = gzdecode($this->cipher->decrypt($sealed));
        return $sql === false ? throw new RuntimeException('Backup is damaged (not gzip).') : $sql;
    }

    private function write(string $sealed): string
    {
        if (!is_dir($this->settings->folder) && !mkdir($this->settings->folder, 0700, true)) {
            throw new RuntimeException("Cannot create {$this->settings->folder}");
        }
        $path = $this->settings->folder . '/scbms-' . gmdate('Ymd-His') . '.sql.gz.enc';
        if (file_put_contents($path, $sealed) === false) {
            throw new RuntimeException("Cannot write {$path}");
        }
        return $path;
    }

    /** Keeps the newest KEEP files; older ones are removed. */
    private function prune(): void
    {
        $files = glob($this->settings->folder . '/' . self::PATTERN) ?: [];
        sort($files);
        foreach (array_slice($files, 0, max(0, count($files) - self::KEEP)) as $old) {
            unlink($old);
        }
    }

    private function mail(string $name, string $sealed): void
    {
        if ($this->settings->mailTo === '') {
            return;
        }
        $html = '<p>Daily SC-BMS backup attached (encrypted). Keep this e-mail; restore with <code>php bin/console.php decrypt-backup</code>.</p>';
        $mail = new OutgoingMail($this->settings->mailTo, "SC-BMS backup {$name}", $html, $this->settings->mailFrom, 'SC-BMS', $this->settings->mailFrom, '', $name, $sealed);
        if (!$this->mailer->send($mail)) {
            throw new RuntimeException('Backup saved on the server, but the e-mail was not accepted.');
        }
    }
}
