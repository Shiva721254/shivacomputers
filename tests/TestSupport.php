<?php

declare(strict_types=1);

namespace ShivaAssist\Tests;

use ShivaAssist\Http\Request;
use ShivaAssist\Http\Response;
use ShivaAssist\Kernel;

/** Shared helpers: a kernel with test configuration and a one-line request call. */
trait TestSupport
{
    /** @param array<string, mixed> $overrides */
    private static function kernel(array $overrides = []): Kernel
    {
        $root = dirname(__DIR__);
        $config = array_merge([
            'env' => 'production',
            'base_url' => 'https://assist.shivacomputers.nl',
            'main_site_url' => 'https://shivacomputers.nl',
            'rescue_site_url' => 'https://rescue.shivacomputers.nl',
            'phone' => null,
            'languages' => ['nl', 'en'],
            'default_language' => 'nl',
            'releases_file' => __DIR__ . '/fixtures/releases-empty.json',
            'download_hosts' => ['assist.shivacomputers.nl'],
            'hsts' => true,
            'asset_version' => 'test',
        ], $overrides);

        return new Kernel($config, $root);
    }

    /** @param array<string, mixed> $config */
    private static function request(string $method, string $uri, array $config = [], bool $https = false): Response
    {
        return self::kernel($config)->handle(Request::create($method, $uri, $https));
    }

    private static function fixture(string $name): string
    {
        return __DIR__ . '/fixtures/' . $name . '.json';
    }
}
