<?php

declare(strict_types=1);

namespace ShivaAssist;

use ShivaAssist\Controllers\ApiController;
use ShivaAssist\Controllers\PageController;
use ShivaAssist\Controllers\SeoController;
use ShivaAssist\Http\Request;
use ShivaAssist\Http\Response;
use ShivaAssist\Http\Router;
use ShivaAssist\Http\SecurityHeaders;
use ShivaAssist\Releases\JsonReleaseRepository;
use ShivaAssist\Releases\ReleaseRepository;
use ShivaAssist\View\View;
use ShivaNav\Navigation;

/**
 * Composition root and request pipeline:
 *
 *   Request → Router → Controller → Response → SecurityHeaders
 *
 * Routes
 *   GET /                         302 → /{default_language} (en)
 *   GET /{lang}                   home page in any configured language
 *   GET /{lang}/{page}            pages listed in Pages::ALL
 *   GET /{lang}/contact|privacy   302 → main website
 *   GET /api/v1/health            service status (JSON)
 *   GET /api/v1/releases/latest   latest release for ?channel=stable|preview (JSON)
 *   GET /sitemap.xml              generated sitemap
 *
 * Any uncaught error becomes a 500 page (HTML) or problem+json (API); details are logged, never shown in production.
 */
final class Kernel
{
    private readonly Router $router;
    private readonly PageController $pages;
    private readonly SecurityHeaders $security;

    /** @param array<string, mixed> $config */
    public function __construct(private readonly array $config, string $root, ?ReleaseRepository $releases = null, ?string $translationDir = null)
    {
        $releases ??= new JsonReleaseRepository($config['releases_file'], $config['download_hosts']);
        // The shared Shiva Computers menu (identical copy in every site, see shiva-nav/README.md).
        require_once $root . '/shiva-nav/Navigation.php';
        $navigation = new Navigation(
            ['main' => $config['main_site_url'], 'rescue' => $config['rescue_site_url'], 'assist' => $config['base_url']],
            'assist',
            $config['env'] === 'development',
        );
        $this->pages = new PageController($config, new View($root . '/views'), $translationDir ?? $root . '/translations', $releases, $navigation);
        $this->security = new SecurityHeaders((bool) $config['hsts'] && $config['env'] === 'production');
        $this->router = $this->routes(new ApiController($releases), new SeoController($config));
    }

    public function handle(Request $request): Response
    {
        try {
            $response = $this->dispatch($request);
        } catch (\Throwable $e) {
            error_log(sprintf('[shiva-assist] %s: %s in %s:%d', $e::class, $e->getMessage(), $e->getFile(), $e->getLine()));
            $response = $this->failure($request, $e);
        }

        return $this->security->apply($response, $request);
    }

    private function routes(ApiController $api, SeoController $seo): Router
    {
        $router = new Router();
        $langs = implode('|', $this->config['languages']);
        $pages = implode('|', array_filter(array_keys(Pages::ALL)));
        $main = implode('|', Pages::MAIN_SITE);

        $router->get('/', fn (): Response => Response::redirect('/' . $this->config['default_language']));
        $router->get('/{lang:' . $langs . '}', fn (array $p): Response => $this->pages->show($p['lang'], ''));
        $router->get('/{lang:' . $langs . '}/', fn (array $p): Response => Response::redirect('/' . $p['lang'], 301));
        $router->get('/{lang:' . $langs . '}/{page:' . $pages . '}', fn (array $p): Response => $this->pages->show($p['lang'], $p['page']));
        $router->get('/{lang:' . $langs . '}/{page:' . $main . '}', fn (array $p): Response => Response::redirect($this->config['main_site_url'] . '/' . $p['lang'] . '/' . $p['page']));
        $router->get('/api/v1/health', fn (): Response => $api->health());
        $router->get('/api/v1/releases/latest', fn (array $p, Request $r): Response => $api->latestRelease($r));
        $router->get('/sitemap.xml', fn (): Response => $seo->sitemap());

        return $router;
    }

    private function dispatch(Request $request): Response
    {
        $match = $this->router->match($request->method, $request->path);

        if ($match['status'] === 'found') {
            return ($match['handler'])($match['params'], $request);
        }

        if ($match['status'] === 'method_not_allowed' || !$request->isReadOnly()) {
            $allow = $match['allowed'] ?? ['GET', 'HEAD'];

            return ($request->isApi()
                ? Response::problem(405, 'Method not allowed', 'This API is read-only.')
                : new Response(405, ''))->withHeader('Allow', implode(', ', $allow));
        }

        return $request->isApi()
            ? Response::problem(404, 'Not found', 'Unknown API endpoint.')
            : $this->pages->notFound($this->languageOf($request));
    }

    private function failure(Request $request, \Throwable $e): Response
    {
        $detail = $this->config['env'] === 'development' ? $e->getMessage() : 'An unexpected error occurred. Please try again later.';
        if ($request->isApi()) {
            return Response::problem(500, 'Internal server error', $detail);
        }

        try {
            return $this->pages->error($this->languageOf($request));
        } catch (\Throwable) {
            return new Response(500, 'Internal server error', ['Content-Type' => 'text/plain; charset=UTF-8']);
        }
    }

    private function languageOf(Request $request): string
    {
        $first = explode('/', trim($request->path, '/'))[0];

        return in_array($first, $this->config['languages'], true) ? $first : $this->config['default_language'];
    }
}
