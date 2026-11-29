<?php

declare(strict_types=1);

namespace ShivaAssist\Tests;

use PHPUnit\Framework\Attributes\DataProvider;
use PHPUnit\Framework\TestCase;

final class SecurityTest extends TestCase
{
    use TestSupport;

    /** @return array<string, array{string}> */
    public static function paths(): array
    {
        return ['page' => ['/nl'], 'not found' => ['/nl/x'], 'redirect' => ['/'], 'api' => ['/api/v1/health'], 'sitemap' => ['/sitemap.xml']];
    }

    #[DataProvider('paths')]
    public function testEveryResponseCarriesSecurityHeaders(string $path): void
    {
        $response = self::request('GET', $path);

        self::assertStringContainsString("default-src 'none'", (string) $response->header('Content-Security-Policy'));
        self::assertStringContainsString("frame-ancestors 'none'", (string) $response->header('Content-Security-Policy'));
        self::assertSame('nosniff', $response->header('X-Content-Type-Options'));
        self::assertSame('strict-origin-when-cross-origin', $response->header('Referrer-Policy'));
    }

    public function testPagesAllowOnlyOwnStylesFontsAndImages(): void
    {
        $csp = (string) self::request('GET', '/nl')->header('Content-Security-Policy');

        self::assertStringContainsString("style-src 'self'", $csp);
        self::assertStringContainsString("font-src 'self'", $csp);
        self::assertStringNotContainsString('script-src', $csp);
        self::assertStringNotContainsString('unsafe', $csp);
    }

    public function testHstsOnlyOverHttpsInProduction(): void
    {
        self::assertNull(self::request('GET', '/nl')->header('Strict-Transport-Security'));
        self::assertSame('max-age=31536000; includeSubDomains', self::request('GET', '/nl', [], true)->header('Strict-Transport-Security'));
        self::assertNull(self::request('GET', '/nl', ['env' => 'development'], true)->header('Strict-Transport-Security'));
    }

    public function testErrorsShowNoDetailsInProduction(): void
    {
        $response = self::request('GET', '/nl/download', ['releases_file' => self::fixture('releases-broken')]);

        self::assertSame(500, $response->status);
        self::assertStringNotContainsString('JSON', $response->body);
        self::assertStringNotContainsString('fixtures', $response->body);
        self::assertStringContainsString('<html lang="nl">', $response->body);
    }

    public function testApiErrorsShowDetailsOnlyInDevelopment(): void
    {
        $production = self::request('GET', '/api/v1/releases/latest', ['releases_file' => self::fixture('releases-broken')]);
        $development = self::request('GET', '/api/v1/releases/latest', ['releases_file' => self::fixture('releases-broken'), 'env' => 'development']);

        self::assertSame(500, $production->status);
        self::assertStringNotContainsString('JSON', $production->body);
        self::assertStringContainsString('not valid JSON', $development->body);
    }

    public function testOutputIsEscaped(): void
    {
        $body = self::request('GET', '/nl/%3Cscript%3Ealert(1)%3C/script%3E')->body;

        self::assertStringNotContainsString('<script>', $body);
    }

    public function testNoCookiesAreSet(): void
    {
        foreach (['/nl', '/en/download', '/api/v1/health'] as $path) {
            self::assertNull(self::request('GET', $path)->header('Set-Cookie'), $path);
        }
    }
}
