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
    default => fwrite(STDERR, "Usage: php bin/console.php migrate | create-user <email>\n"),
};

function createUser(ScBms\Framework\Database $db, string $email): void
{
    if (!filter_var($email, FILTER_VALIDATE_EMAIL)) {
        fwrite(STDERR, "Give a valid e-mail address.\n");
        exit(1);
    }
    $password = readline('Password (min. 12 characters): ');
    if (strlen((string) $password) < 12) {
        fwrite(STDERR, "Password too short.\n");
        exit(1);
    }
    $id = (new PdoUserRepository($db))->create($email, password_hash($password, PASSWORD_DEFAULT));
    echo "User {$id} created. 2FA is set up at the first login.\n";
}
