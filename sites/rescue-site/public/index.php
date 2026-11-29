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

$https = (!empty($_SERVER['HTTPS']) && $_SERVER['HTTPS'] !== 'off')
    || (($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') === 'https');

$app = new ShivaRescue\App($config, $root);
$response = $app->handle($_SERVER['REQUEST_METHOD'] ?? 'GET', $_SERVER['REQUEST_URI'] ?? '/', $https);
$response->send();
