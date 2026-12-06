<?php

declare(strict_types=1);

namespace ScBms\Backup;

/** Where backups go: a folder on the server and, optionally, an e-mail address outside the hosting. */
final readonly class BackupSettings
{
    public function __construct(
        public string $folder,
        public string $mailTo = '',
        public string $mailFrom = 'facturen@shivacomputers.nl',
    ) {
    }

    /** Next to the documents in scbms/shared when that exists; BACKUP_PATH overrides. */
    public static function fromEnvironment(string $appRoot): self
    {
        $shared = dirname($appRoot, 2) . '/shared';
        $folder = getenv('BACKUP_PATH') ?: (is_dir($shared) ? $shared . '/backups' : $appRoot . '/storage/backups');
        return new self($folder, (string) getenv('BACKUP_EMAIL'), getenv('MAIL_FROM') ?: 'facturen@shivacomputers.nl');
    }
}
