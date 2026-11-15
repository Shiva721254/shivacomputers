<?php

declare(strict_types=1);

namespace ShivaAssist\Controllers;

use ShivaAssist\Http\Response;
use ShivaAssist\Pages;

/** Sitemap generated from the page list, so it can never drift from the real routes. */
final class SeoController
{
    /** @param array<string, mixed> $config */
    public function __construct(private readonly array $config)
    {
    }

    public function sitemap(): Response
    {
        $base = $this->config['base_url'];
        $esc = static fn (string $v): string => htmlspecialchars($v, ENT_XML1 | ENT_QUOTES, 'UTF-8');

        $xml = '<?xml version="1.0" encoding="UTF-8"?>' . "\n"
            . '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">' . "\n";

        foreach (array_keys(Pages::ALL) as $slug) {
            foreach ($this->config['languages'] as $lang) {
                $xml .= "  <url>\n    <loc>" . $esc($base . Pages::path($lang, $slug)) . "</loc>\n";
                foreach ($this->config['languages'] as $alt) {
                    $xml .= '    <xhtml:link rel="alternate" hreflang="' . $alt . '" href="' . $esc($base . Pages::path($alt, $slug)) . '"/>' . "\n";
                }
                $xml .= "  </url>\n";
            }
        }

        return Response::xml($xml . "</urlset>\n")->withHeader('Cache-Control', 'public, max-age=3600');
    }
}
