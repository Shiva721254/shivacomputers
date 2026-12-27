<?php

declare(strict_types=1);

namespace ShivaAssist\Tests;

use PHPUnit\Framework\TestCase;

/** The shared Shiva Computers menu on top, the Shiva Assist pages below it. */
final class SharedNavigationTest extends TestCase
{
    use TestSupport;

    private static function sharedBar(string $body): string
    {
        $start = (int) strpos($body, '<div class="snav"');

        return substr($body, $start, (int) strpos($body, '<div class="product-bar">') - $start);
    }

    public function testSharedMenuLinksToTheMainSiteAndTheOtherProducts(): void
    {
        $bar = self::sharedBar(self::request('GET', '/en/pricing')->body);

        foreach ([
            '<a class="snav-brand" href="https://shivacomputers.nl/en"',
            'href="https://shivacomputers.nl/en/services"',
            'href="https://shivacomputers.nl/en/computer-support/repair-services"',
            'href="https://rescue.shivacomputers.nl/en"',
            'href="https://shivacomputers.nl/en/remote-support"',
            'href="https://shivacomputers.nl/en/about"',
            'href="https://shivacomputers.nl/en/contact"',
        ] as $link) {
            self::assertStringContainsString($link, $bar);
        }
    }

    public function testRetiredNavigationLinksAreAbsentInBothLanguages(): void
    {
        foreach (['en', 'nl'] as $lang) {
            $bar = self::sharedBar(self::request('GET', '/' . $lang . '/pricing')->body);
            self::assertStringContainsString('https://shivacomputers.nl/' . $lang . '/computer-support/repair-services', $bar);
            self::assertStringNotContainsString('https://shivacomputers.nl/' . $lang . '/portfolio', $bar);
            self::assertStringNotContainsString('https://shivacomputers.nl/' . $lang . '/software-development', $bar);
        }
    }

    public function testShivaAssistIsMarkedAsCurrentInsideComputerHelp(): void
    {
        $bar = self::sharedBar(self::request('GET', '/nl/download')->body);

        self::assertStringContainsString('<summary class="snav-link is-active">Computerondersteuning</summary>', $bar);
        self::assertStringContainsString('<a href="/nl" aria-current="page"><strong>Shiva Assist</strong>', $bar);
    }

    public function testProductBarListsTheAssistPagesBelowTheSharedMenu(): void
    {
        $body = self::request('GET', '/en/security')->body;
        $product = substr($body, (int) strpos($body, '<div class="product-bar">'));
        $product = substr($product, 0, (int) strpos($product, '</header>'));

        self::assertStringContainsString('<a class="product-name" href="/en">', $product);
        self::assertStringContainsString('<a href="/en/security" aria-current="page">Security</a>', $product);
        self::assertSame(5, substr_count($product, '<li>'));
    }

    public function testVersionOfTheSharedMenuIsVisibleInThePage(): void
    {
        self::assertStringContainsString('data-snav-version="1.1.0"', self::request('GET', '/en')->body);
    }

    public function testLocalDockerAddressesWorkInDevelopment(): void
    {
        $body = self::request('GET', '/en', ['env' => 'development', 'main_site_url' => 'http://localhost:8080', 'rescue_site_url' => 'http://localhost:8082'])->body;

        self::assertStringContainsString('href="http://localhost:8080/en/services"', $body);
    }
}
