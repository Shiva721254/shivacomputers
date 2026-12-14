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
            'href="https://shivacomputers.nl/en/software-development"',
            'href="https://shivacomputers.nl/en/portfolio"',
            'href="https://shivacomputers.nl/en/computer-support/assist"',
            'href="https://shivacomputers.nl/en/computer-support/recovery"',
            'href="https://shivacomputers.nl/en/remote-support"',
            'href="https://shivacomputers.nl/en/about"',
            'href="https://shivacomputers.nl/en/contact"',
        ] as $link) {
            self::assertStringContainsString($link, $bar);
        }
    }

    public function testShivaAssistIsMarkedAsCurrentInsideComputerHelp(): void
    {
        $bar = self::sharedBar(self::request('GET', '/nl/download')->body);

        // shiva-nav 2.0.0: the product site marks the Computer Support group, never a link on another origin.
        self::assertStringContainsString('<summary class="snav-link is-active">Computerondersteuning</summary>', $bar);
        self::assertStringNotContainsString('aria-current', $bar);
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
        self::assertStringContainsString('data-snav-version="2.0.0"', self::request('GET', '/en')->body);
    }

    public function testLocalDockerAddressesWorkInDevelopment(): void
    {
        $body = self::request('GET', '/en', ['env' => 'development', 'main_site_url' => 'http://localhost:8080', 'rescue_site_url' => 'http://localhost:8082'])->body;

        self::assertStringContainsString('href="http://localhost:8080/en/software-development"', $body);
    }
}
