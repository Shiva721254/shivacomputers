<?php

declare(strict_types=1);

namespace ShivaRescue;

use ShivaRescue\Controllers\PageController;
use ShivaRescue\Http\Response;
use ShivaNav\Navigation;

/**
 * Front controller: maps a request to a response.
 *
 *   /                 302 → /en (default language)
 *   /{lang}           landing page (nl, en)
 *   /{lang}/          301 → /{lang}
 *   /{lang}/contact   302 → main website contact page
 *   /{lang}/privacy   302 → main website privacy statement
 *   anything else     404 in the requested (or default) language
 */
final class App
{
    private readonly PageController $pages;

    /** @param array<string, mixed> $config */
    public function __construct(private readonly array $config, string $root)
    {
        // The shared Shiva Computers menu (identical copy in every site, see shiva-nav/README.md).
        require_once $root . '/shiva-nav/Navigation.php';
        $navigation = new Navigation(
            ['main' => $config['main_site_url'], 'rescue' => $config['base_url'], 'assist' => $config['assist_site_url']],
            'rescue',
            $config['env'] === 'development',
        );
        $this->pages = new PageController($config, new View($root . '/views'), $root . '/translations', $navigation);
    }

    public function handle(string $method, string $uri, bool $https = false): Response
    {
        return $this->secure($this->route(strtoupper($method), $uri), $https);
    }

    private function route(string $method, string $uri): Response
    {
        if ($method !== 'GET' && $method !== 'HEAD') {
            return new Response(405, '', ['Allow' => 'GET, HEAD']);
        }

        $path = (string) (parse_url($uri, PHP_URL_PATH) ?? '/');
        $languages = $this->config['languages'];
        $default = $this->config['default_language'];

        if ($path === '/' || $path === '') {
            return Response::redirect('/' . $default);
        }

        $segments = explode('/', trim($path, '/'));
        $lang = $segments[0];

        if (!in_array($lang, $languages, true)) {
            return $this->pages->notFound($default);
        }

        if (count($segments) === 1) {
            return str_ends_with($path, '/')
                ? Response::redirect('/' . $lang, 301)
                : $this->pages->home($lang);
        }

        if (count($segments) === 2 && in_array($segments[1], ['contact', 'privacy'], true)) {
            return Response::redirect($this->config['main_site_url'] . '/' . $lang . '/' . $segments[1]);
        }

        return $this->pages->notFound($lang);
    }

    private function secure(Response $response, bool $https): Response
    {
        $headers = [
            'Content-Security-Policy' => "default-src 'none'; style-src 'self'; img-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
            'X-Content-Type-Options' => 'nosniff',
            'Referrer-Policy' => 'strict-origin-when-cross-origin',
            'Permissions-Policy' => 'camera=(), microphone=(), geolocation=()',
            'Cross-Origin-Opener-Policy' => 'same-origin',
        ];

        if ($response->body !== '') {
            $headers['Content-Type'] = 'text/html; charset=UTF-8';
        }

        if ($https && $this->config['hsts'] && $this->config['env'] === 'production') {
            $headers['Strict-Transport-Security'] = 'max-age=31536000; includeSubDomains';
        }

        foreach ($headers as $name => $value) {
            $response = $response->withHeader($name, $value);
        }

        return $response;
    }
}
