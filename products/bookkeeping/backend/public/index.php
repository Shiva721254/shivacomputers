<?php

declare(strict_types=1);

use ScBms\Framework\Bootstrap;
use ScBms\Framework\PhpSession;
use ScBms\Framework\Request;

require dirname(__DIR__) . '/vendor/autoload.php';

Bootstrap::loadEnv(dirname(__DIR__) . '/.env');
header('X-Content-Type-Options: nosniff');
header('X-Frame-Options: DENY');
header('Referrer-Policy: no-referrer');

$session = new PhpSession(getenv('APP_ENV') !== 'development');
$app = Bootstrap::application(Bootstrap::database());
$app->handle(Request::fromGlobals($session))->send();
