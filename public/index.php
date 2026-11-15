<?php

declare(strict_types=1);

$root = dirname(__DIR__);

// PHP built-in server: let it serve existing static files (CSS, images, robots.txt) directly.
if (PHP_SAPI === 'cli-server') {
    $file = __DIR__ . (string) parse_url($_SERVER['REQUEST_URI'] ?? '/', PHP_URL_PATH);
    if ($file !== __DIR__ . '/' && is_file($file)) {
        return false;
    }
}

require $root . '/src/bootstrap.php';

$config = require $root . '/config/app.php';
$request = ShivaAssist\Http\Request::fromGlobals();

(new ShivaAssist\Kernel($config, $root))
    ->handle($request)
    ->send($request->method !== 'HEAD');
