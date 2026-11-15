<?php

declare(strict_types=1);

namespace ShivaAssist\Tests;

use PHPUnit\Framework\Attributes\DataProvider;
use PHPUnit\Framework\TestCase;
use ShivaAssist\Http\Router;
use ShivaAssist\Pages;

final class RoutingTest extends TestCase
{
    use TestSupport;

    public function testRootRedirectsToEnglish(): void
    {
        $response = self::request('GET', '/');

        self::assertSame(302, $response->status);
        self::assertSame('/en', $response->header('Location'));
    }

    public function testDefaultLanguageIsConfigurable(): void
    {
        self::assertSame('/nl', self::request('GET', '/', ['default_language' => 'nl'])->header('Location'));
    }

    /** @return array<string, array{string, string}> */
    public static function allPages(): array
    {
        $cases = [];
        foreach (['en', 'nl'] as $lang) {
            foreach (array_keys(Pages::ALL) as $slug) {
                $cases[$lang . ' ' . ($slug === '' ? 'home' : $slug)] = [$lang, $slug];
            }
        }

        return $cases;
    }

    #[DataProvider('allPages')]
    public function testEveryPageRendersInEveryLanguage(string $lang, string $slug): void
    {
        $path = Pages::path($lang, $slug);
        $response = self::request('GET', $path);

        self::assertSame(200, $response->status, $path);
        self::assertStringContainsString('<html lang="' . $lang . '">', $response->body);
        self::assertStringContainsString('<link rel="canonical" href="https://assist.shivacomputers.nl' . $path . '">', $response->body);
        self::assertStringContainsString('hreflang="x-default" href="https://assist.shivacomputers.nl' . Pages::path('en', $slug) . '"', $response->body);
        self::assertSame(1, substr_count($response->body, '<h1'), 'Exactly one h1 on ' . $path);
        self::assertStringNotContainsString('style="', $response->body, 'Inline styles are blocked by the CSP');
        self::assertStringNotContainsString('<script', $response->body);
    }

    public function testNavigationMarksTheCurrentPage(): void
    {
        $body = self::request('GET', '/en/pricing')->body;

        self::assertStringContainsString('<a href="/en/pricing" aria-current="page">Pricing</a>', $body);
    }

    public function testLanguageSwitchKeepsTheSamePage(): void
    {
        self::assertStringContainsString('href="/en/security" hreflang="en"', self::request('GET', '/nl/security')->body);
        self::assertStringContainsString('href="/nl/security" hreflang="nl"', self::request('GET', '/en/security')->body);
    }

    public function testLanguageSwitchIsWrittenInTheTargetLanguage(): void
    {
        $body = self::request('GET', '/en')->body;

        self::assertStringContainsString('lang="nl" title="Bekijk deze pagina in het Nederlands"><svg', $body);
        self::assertStringContainsString('<span>Nederlands</span>', $body);
        self::assertStringContainsString('<meta property="og:locale" content="en_GB">', $body);
    }

    public function testThreeOrMoreLanguagesGetAMenu(): void
    {
        // Simulates a future third language by serving the English file under another code.
        $dir = sys_get_temp_dir() . '/assist-i18n-' . getmypid();
        @mkdir($dir);
        foreach (['en', 'nl'] as $code) {
            copy(dirname(__DIR__) . '/translations/' . $code . '.php', $dir . '/' . $code . '.php');
        }
        $de = (string) file_get_contents($dir . '/en.php');
        file_put_contents($dir . '/de.php', str_replace(["'name' => 'English'", "'locale' => 'en_GB'"], ["'name' => 'Deutsch'", "'locale' => 'de_DE'"], $de));

        $kernel = new \ShivaAssist\Kernel(array_merge(self::kernelConfig(), ['languages' => ['en', 'nl', 'de']]), dirname(__DIR__), null, $dir);
        $body = $kernel->handle(\ShivaAssist\Http\Request::create('GET', '/de/pricing'))->body;

        self::assertStringContainsString('<details class="langs">', $body);
        self::assertStringContainsString('<a href="/en/pricing" hreflang="en"', $body);
        self::assertStringContainsString('<a href="/nl/pricing" hreflang="nl"', $body);
        self::assertStringContainsString('hreflang="de" href="https://assist.shivacomputers.nl/de/pricing"', $body);
        self::assertSame(count(Pages::ALL) * 3, substr_count($kernel->handle(\ShivaAssist\Http\Request::create('GET', '/sitemap.xml'))->body, '<loc>'));

        array_map('unlink', glob($dir . '/*.php') ?: []);
        rmdir($dir);
    }

    public function testTrailingSlashIsPermanentlyRedirected(): void
    {
        $response = self::request('GET', '/en/');

        self::assertSame(301, $response->status);
        self::assertSame('/en', $response->header('Location'));
    }

    #[DataProvider('mainSitePages')]
    public function testContactAndPrivacyRedirectToTheMainSite(string $path, string $target): void
    {
        $response = self::request('GET', $path);

        self::assertSame(302, $response->status);
        self::assertSame($target, $response->header('Location'));
    }

    /** @return array<string, array{string, string}> */
    public static function mainSitePages(): array
    {
        return [
            'contact nl' => ['/nl/contact', 'https://shivacomputers.nl/nl/contact'],
            'privacy en' => ['/en/privacy', 'https://shivacomputers.nl/en/privacy'],
        ];
    }

    #[DataProvider('unknownPaths')]
    public function testUnknownPathsGiveA404InTheRightLanguage(string $path, string $lang): void
    {
        $response = self::request('GET', $path);

        self::assertSame(404, $response->status);
        self::assertStringContainsString('<html lang="' . $lang . '">', $response->body);
        self::assertStringContainsString('<meta name="robots" content="noindex">', $response->body);
    }

    /** @return array<string, array{string, string}> */
    public static function unknownPaths(): array
    {
        return [
            'unknown page nl' => ['/nl/does-not-exist', 'nl'],
            'unknown page en' => ['/en/does-not-exist', 'en'],
            'unknown language' => ['/fr', 'en'],
            'deep path' => ['/en/pricing/extra', 'en'],
            'path traversal' => ['/en/../config/app.php', 'en'],
        ];
    }

    public function testWriteMethodsAreRejected(): void
    {
        $response = self::request('POST', '/nl');

        self::assertSame(405, $response->status);
        self::assertSame('GET, HEAD', $response->header('Allow'));
    }

    public function testHeadIsAnsweredLikeGet(): void
    {
        self::assertSame(200, self::request('HEAD', '/nl/download')->status);
    }

    public function testRouterRestrictsPlaceholderChoices(): void
    {
        $router = new Router();
        $router->get('/{lang:nl|en}/{page}', static fn (): string => 'ok');

        self::assertSame('found', $router->match('GET', '/nl/x')['status']);
        self::assertSame(['lang' => 'en', 'page' => 'x'], $router->match('GET', '/en/x')['params']);
        self::assertSame('not_found', $router->match('GET', '/de/x')['status']);
        self::assertSame('not_found', $router->match('GET', '/nl/x/y')['status']);
        self::assertSame('method_not_allowed', $router->match('DELETE', '/nl/x')['status']);
    }

    public function testSitemapListsEveryPageInBothLanguages(): void
    {
        $response = self::request('GET', '/sitemap.xml');

        self::assertSame(200, $response->status);
        self::assertSame(count(Pages::ALL) * 2, substr_count($response->body, '<loc>'));
        self::assertStringContainsString('<loc>https://assist.shivacomputers.nl/en/how-it-works</loc>', $response->body);
        self::assertTrue(simplexml_load_string($response->body) !== false, 'Sitemap is well-formed XML');
    }
}
