<?php

declare(strict_types=1);

namespace ShivaRescue\Tests;

use PHPUnit\Framework\Attributes\DataProvider;
use PHPUnit\Framework\TestCase;
use ShivaRescue\App;

final class AppTest extends TestCase
{
    private function app(array $overrides = []): App
    {
        $config = array_merge([
            'env' => 'production',
            'base_url' => 'https://rescue.shivacomputers.nl',
            'main_site_url' => 'https://shivacomputers.nl',
            'phone' => null,
            'languages' => ['en', 'nl'],
            'default_language' => 'en',
            'assist_site_url' => 'https://assist.shivacomputers.nl',
            'hsts' => true,
        ], $overrides);

        return new App($config, dirname(__DIR__));
    }

    public function testRootRedirectsToEnglish(): void
    {
        $response = $this->app()->handle('GET', '/');

        self::assertSame(302, $response->status);
        self::assertSame('/en', $response->headers['Location']);
    }

    #[DataProvider('languages')]
    public function testLandingPageRendersInEachLanguage(string $lang, string $title): void
    {
        $response = $this->app()->handle('GET', '/' . $lang);

        self::assertSame(200, $response->status);
        self::assertStringContainsString('<html lang="' . $lang . '">', $response->body);
        self::assertStringContainsString($title, $response->body);
        self::assertStringContainsString('<link rel="canonical" href="https://rescue.shivacomputers.nl/' . $lang . '">', $response->body);
        self::assertStringContainsString('hreflang="x-default" href="https://rescue.shivacomputers.nl/en"', $response->body);
    }

    public static function languages(): array
    {
        return [
            'Dutch' => ['nl', 'Start uw pc niet meer op?'],
            'English' => ['en', 'PC won&#039;t start?'],
        ];
    }

    public function testTrailingSlashIsPermanentlyRedirected(): void
    {
        $response = $this->app()->handle('GET', '/en/');

        self::assertSame(301, $response->status);
        self::assertSame('/en', $response->headers['Location']);
    }

    #[DataProvider('mainSiteLinks')]
    public function testContactAndPrivacyRedirectToMainSite(string $path, string $target): void
    {
        $response = $this->app()->handle('GET', $path);

        self::assertSame(302, $response->status);
        self::assertSame($target, $response->headers['Location']);
    }

    public static function mainSiteLinks(): array
    {
        return [
            ['/nl/contact', 'https://shivacomputers.nl/nl/contact'],
            ['/en/privacy', 'https://shivacomputers.nl/en/privacy'],
        ];
    }

    #[DataProvider('unknownPaths')]
    public function testUnknownPathsReturnNotFound(string $path, string $lang): void
    {
        $response = $this->app()->handle('GET', $path);

        self::assertSame(404, $response->status);
        self::assertStringContainsString('<html lang="' . $lang . '">', $response->body);
        self::assertStringContainsString('<meta name="robots" content="noindex">', $response->body);
    }

    public static function unknownPaths(): array
    {
        return [
            'unknown language' => ['/de', 'en'],
            'unknown page' => ['/en/download', 'en'],
            'path traversal' => ['/en/../../config/app.php', 'en'],
        ];
    }

    public function testOnlyGetAndHeadAreAllowed(): void
    {
        $response = $this->app()->handle('POST', '/nl');

        self::assertSame(405, $response->status);
        self::assertSame('GET, HEAD', $response->headers['Allow']);
    }

    public function testSecurityHeadersAreSent(): void
    {
        $headers = $this->app()->handle('GET', '/nl')->headers;

        self::assertStringContainsString("default-src 'none'", $headers['Content-Security-Policy']);
        self::assertStringContainsString("frame-ancestors 'none'", $headers['Content-Security-Policy']);
        self::assertSame('nosniff', $headers['X-Content-Type-Options']);
        self::assertArrayNotHasKey('Strict-Transport-Security', $headers, 'No HSTS over plain HTTP');
    }

    public function testHstsOnlyOverHttpsInProduction(): void
    {
        self::assertArrayHasKey('Strict-Transport-Security', $this->app()->handle('GET', '/nl', true)->headers);
        self::assertArrayNotHasKey('Strict-Transport-Security', $this->app(['env' => 'development'])->handle('GET', '/nl', true)->headers);
    }

    public function testPageHasNoScriptsFormsOrExternalAssets(): void
    {
        $body = $this->app()->handle('GET', '/nl')->body;

        self::assertStringNotContainsString('<script', $body);
        self::assertStringNotContainsString('<form', $body);
        self::assertStringNotContainsString('<iframe', $body);
        // Links may only go to shivacomputers.nl and its subdomains (the shared menu links to all three sites).
        self::assertDoesNotMatchRegularExpression('/(src|href)="https?:\/\/(?!(?:[a-z0-9-]+\.)?shivacomputers\.nl[\/"])/', $body);
    }

    public function testCallButtonOnlyAppearsWhenPhoneIsConfigured(): void
    {
        self::assertStringNotContainsString('href="tel:', $this->app()->handle('GET', '/nl')->body);

        $body = $this->app(['phone' => '+31 6 1234 5678'])->handle('GET', '/nl')->body;
        self::assertStringContainsString('href="tel:+31612345678"', $body);
    }

    public function testPageIsHonestAboutDevelopmentStatus(): void
    {
        $nl = $this->app()->handle('GET', '/nl')->body;
        $en = $this->app()->handle('GET', '/en')->body;

        self::assertStringContainsString('Technicus-tool', $nl);
        self::assertStringContainsString('fictieve gegevens', $nl);
        self::assertStringContainsString('Technician tool', $en);
        self::assertStringContainsString('fictional data', $en);
    }

    public function testSharedShivaComputersMenuIsOnTop(): void
    {
        $body = $this->app()->handle('GET', '/nl')->body;
        $bar = substr($body, (int) strpos($body, '<div class="snav"'), (int) strpos($body, '<div class="product-bar">') - (int) strpos($body, '<div class="snav"'));

        self::assertStringContainsString('<a class="snav-brand" href="https://shivacomputers.nl/nl"', $bar);
        self::assertStringContainsString('href="https://assist.shivacomputers.nl/nl"', $bar);
        self::assertStringContainsString('href="https://shivacomputers.nl/nl/contact"', $bar);
        self::assertStringContainsString('<a href="/nl" aria-current="page"><strong>Shiva Rescue OS</strong>', $bar);
        self::assertStringContainsString('<summary class="snav-link is-active">Computerondersteuning</summary>', $bar);
        self::assertStringContainsString('<a class="snav-lang" href="/en" hreflang="en"', $bar);
    }

    public function testRepairNavigationUsesBilingualRoutesWithoutPortfolio(): void
    {
        foreach (['en', 'nl'] as $lang) {
            $body = $this->app()->handle('GET', '/' . $lang)->body;
            self::assertStringContainsString('https://shivacomputers.nl/' . $lang . '/services', $body);
            self::assertStringContainsString('https://shivacomputers.nl/' . $lang . '/computer-support/repair-services', $body);
            self::assertStringNotContainsString('https://shivacomputers.nl/' . $lang . '/portfolio', $body);
            self::assertStringNotContainsString('https://shivacomputers.nl/' . $lang . '/software-development', $body);
            self::assertStringContainsString('data-snav-version="1.1.0"', $body);
        }
    }

    public function testProductBarLinksToTheSectionsOfThisPage(): void
    {
        $body = $this->app()->handle('GET', '/en')->body;
        $product = substr($body, (int) strpos($body, '<div class="product-bar">'));
        $product = substr($product, 0, (int) strpos($product, '</header>'));

        foreach (['features', 'process', 'safety', 'status', 'faq'] as $section) {
            self::assertStringContainsString('href="#' . $section . '"', $product);
            self::assertStringContainsString('id="' . $section . '"', $body);
        }
    }
}
