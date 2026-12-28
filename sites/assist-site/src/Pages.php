<?php

declare(strict_types=1);

namespace ShivaAssist;

/**
 * The public pages of the site. One list drives routing, navigation, the sitemap and the tests,
 * so adding a page means adding it here, a template and its translations.
 */
final class Pages
{
    /** Slug => template. The empty slug is the home page. */
    public const ALL = [
        '' => 'home',
        'how-it-works' => 'how-it-works',
        'emergency' => 'emergency',
        'pricing' => 'pricing',
        'security' => 'security',
        'download' => 'download',
        'unlock' => 'unlock',
    ];

    /** Pages shown in the main navigation, in order. */
    public const NAVIGATION = ['how-it-works', 'emergency', 'security', 'pricing', 'download'];

    /** Pages that live on the main website; this site redirects to them. */
    public const MAIN_SITE = ['contact', 'privacy'];

    public static function path(string $lang, string $slug = ''): string
    {
        return '/' . $lang . ($slug === '' ? '' : '/' . $slug);
    }
}
