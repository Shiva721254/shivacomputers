<?php

declare(strict_types=1);

// Admin tasks from the command line:
//   php bin/console.php migrate
//   php bin/console.php create-user <email>          (asks for the password)
//   php bin/console.php backup                       (daily, from the STRATO cronjob)
//   php bin/console.php decrypt-backup <file>        (writes <file>.sql next to it)
//   php bin/console.php backup-key                   (prints a new BACKUP_KEY for .env)

use ScBms\Backup\BackupCipher;
use ScBms\Backup\BackupService;
use ScBms\Backup\BackupSettings;
use ScBms\Backup\DatabaseDumper;
use ScBms\Framework\Bootstrap;
use ScBms\Framework\Migrator;
use ScBms\Repositories\Pdo\PdoUserRepository;

require dirname(__DIR__) . '/vendor/autoload.php';
Bootstrap::loadEnv(dirname(__DIR__) . '/.env');

match ($argv[1] ?? '') {
    'migrate' => print_r((new Migrator(Bootstrap::database(), dirname(__DIR__) . '/database/migrations'))->migrate()),
    'create-user' => createUser(Bootstrap::database(), $argv[2] ?? ''),
    'backup' => print(backupService(true)->create() . "\n"),
    'decrypt-backup' => decryptBackup($argv[2] ?? ''),
    'backup-key' => print(BackupCipher::newKey() . "\n"),
    default => fwrite(fopen('php://stderr', 'w'), "Usage: php bin/console.php migrate | create-user <email> | backup | decrypt-backup <file> | backup-key\n"),
};

function backupService(bool $withDatabase): BackupService
{
    $pdo = $withDatabase ? Bootstrap::database()->pdo() : new PDO('sqlite::memory:');
    $mailer = getenv('APP_ENV') === 'production' ? new ScBms\Mail\NativeMailer() : new ScBms\Mail\ArrayMailer();
    return new BackupService(new DatabaseDumper($pdo), new BackupCipher((string) getenv('BACKUP_KEY')), $mailer, BackupSettings::fromEnvironment(dirname(__DIR__)));
}

function decryptBackup(string $file): void
{
    file_put_contents($file . '.sql', backupService(false)->decrypt($file));
    echo "Written: {$file}.sql\nRestore: mysql -h <host> -u <user> -p <database> < {$file}.sql\n";
}

function createUser(ScBms\Framework\Database $db, string $email): void
{
    if (!filter_var($email, FILTER_VALIDATE_EMAIL)) {
        fwrite(fopen('php://stderr', 'w'), "Give a valid e-mail address.\n");
        exit(1);
    }
    $password = askHidden('Password (min. 12 characters): ');
    if (strlen((string) $password) < 12) {
        fwrite(fopen('php://stderr', 'w'), "Password too short.\n");
        exit(1);
    }
    $id = (new PdoUserRepository($db))->create($email, password_hash($password, PASSWORD_DEFAULT));
    echo "User {$id} created. 2FA is set up at the first login.\n";
}

/** Reads one line; the deploy script hides the typing with stty. Works in php-cli and php-cgi. */
function askHidden(string $prompt): string
{
    fwrite(fopen('php://stderr', 'w'), $prompt);
    $line = trim((string) fgets(fopen('php://stdin', 'r')));
    fwrite(fopen('php://stderr', 'w'), "\n");
    return $line;
}

