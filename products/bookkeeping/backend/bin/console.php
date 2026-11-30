<?php

declare(strict_types=1);

// Admin tasks from the command line:
//   php bin/console.php migrate
//   php bin/console.php create-user <email>          (asks for the password)

use ScBms\Framework\Bootstrap;
use ScBms\Framework\Migrator;
use ScBms\Repositories\Pdo\PdoUserRepository;

require dirname(__DIR__) . '/vendor/autoload.php';
Bootstrap::loadEnv(dirname(__DIR__) . '/.env');
$db = Bootstrap::database();

match ($argv[1] ?? '') {
    'migrate' => print_r((new Migrator($db, dirname(__DIR__) . '/database/migrations'))->migrate()),
    'create-user' => createUser($db, $argv[2] ?? ''),
    default => fwrite(fopen('php://stderr', 'w'), "Usage: php bin/console.php migrate | create-user <email>\n"),
};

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

