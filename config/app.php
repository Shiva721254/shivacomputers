<?php

declare(strict_types=1);

/*
 * Site configuration for assist.shivacomputers.nl.
 * Environment variables override the defaults, so the same code runs locally (Docker) and on STRATO.
 */

$env = static function (string $key, ?string $default = null): ?string {
    $value = getenv($key);

    return ($value === false || $value === '') ? $default : $value;
};

$root = dirname(__DIR__);

return [
    // development | production. Development shows error details; production never does.
    'env' => $env('APP_ENV', 'production'),

    // Public address of this site, without a trailing slash. Used for canonical, hreflang and sitemap links.
    'base_url' => rtrim((string) $env('APP_URL', 'https://assist.shivacomputers.nl'), '/'),

    // Main website. Contact and privacy links point here, so this site has no forms and no cookies.
    'main_site_url' => rtrim((string) $env('MAIN_SITE_URL', 'https://shivacomputers.nl'), '/'),

    // Sister product page, linked from the emergency page.
    'rescue_site_url' => rtrim((string) $env('RESCUE_SITE_URL', 'https://rescue.shivacomputers.nl'), '/'),

    // Optional business phone number in international format, e.g. "+31612345678". Null hides the call button.
    'phone' => $env('BUSINESS_PHONE'),

    // Supported languages, in menu order. The first entry is not special; default_language decides where / goes.
    // To add a language: create translations/{code}.php (copy en.php and translate it), then add the code here.
    'languages' => ['en', 'nl'],
    'default_language' => 'en',

    // Release manifest read by the download page and the update API (see README, "Publishing a release").
    'releases_file' => $env('RELEASES_FILE', $root . '/data/releases.json'),

    // Only these hosts may appear in a download URL. Protects customers if the manifest is edited by mistake.
    'download_hosts' => array_values(array_filter(array_map('trim', explode(',', (string) $env(
        'DOWNLOAD_HOSTS',
        'assist.shivacomputers.nl,github.com,objects.githubusercontent.com'
    ))))),

    // Send Strict-Transport-Security only when the site is served over HTTPS in production.
    'hsts' => true,

    // Increase when CSS changes, so browsers fetch the new file.
    'asset_version' => '1',
];
