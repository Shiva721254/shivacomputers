<?php

declare(strict_types=1);

/*
 * Site configuration for rescue.shivacomputers.nl.
 * Environment variables override the defaults, so the same code runs locally (Docker) and on STRATO.
 */

$env = static function (string $key, ?string $default = null): ?string {
    $value = getenv($key);

    return ($value === false || $value === '') ? $default : $value;
};

return [
    // development | production
    'env' => $env('APP_ENV', 'production'),

    // Public address of this site, without a trailing slash. Used for canonical and hreflang links.
    'base_url' => rtrim((string) $env('APP_URL', 'https://rescue.shivacomputers.nl'), '/'),

    // Main website. Contact and privacy links point here, so this site has no forms and no cookies.
    'main_site_url' => rtrim((string) $env('MAIN_SITE_URL', 'https://shivacomputers.nl'), '/'),

    // Shiva Assist subdomain, linked from the shared Shiva Computers menu (shiva-nav/).
    'assist_site_url' => rtrim((string) $env('ASSIST_SITE_URL', 'https://assist.shivacomputers.nl'), '/'),

    // Optional business phone number in international format, e.g. "+31612345678". Null hides the call button.
    'phone' => $env('BUSINESS_PHONE'),

    'languages' => ['en', 'nl'],
    'default_language' => 'en',

    // Send Strict-Transport-Security only when the site is served over HTTPS in production.
    'hsts' => true,
];
