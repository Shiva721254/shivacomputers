<?php

declare(strict_types=1);

namespace ScBms\Framework;

use FastRoute\RouteCollector;

use function FastRoute\simpleDispatcher;

/** Builds the application from config/: used by public/index.php and by the API tests. */
final class Bootstrap
{
    public static function application(Database $db): Application
    {
        $configDir = dirname(__DIR__, 2) . '/config';
        $container = new Container();
        (require $configDir . '/services.php')($container, $db);
        $routes = require $configDir . '/routes.php';
        return new Application(simpleDispatcher(fn (RouteCollector $r) => $routes($r)), $container);
    }

    /** Reads KEY=VALUE lines from a .env file into getenv(); existing variables win. */
    public static function loadEnv(string $file): void
    {
        if (!is_file($file)) {
            return;
        }
        foreach (file($file, FILE_IGNORE_NEW_LINES | FILE_SKIP_EMPTY_LINES) ?: [] as $line) {
            if (str_starts_with(trim($line), '#') || !str_contains($line, '=')) {
                continue;
            }
            [$key, $value] = array_map('trim', explode('=', $line, 2));
            if (getenv($key) === false) {
                putenv("{$key}={$value}");
            }
        }
    }

    public static function database(): Database
    {
        return Database::connect((string) getenv('DB_DSN'), (string) getenv('DB_USER'), (string) getenv('DB_PASSWORD'));
    }
}
