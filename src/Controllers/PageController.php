<?php

declare(strict_types=1);

namespace ShivaAssist\Controllers;

use ShivaAssist\Http\Response;
use ShivaAssist\I18n\Translator;
use ShivaAssist\Pages;
use ShivaAssist\Releases\ReleaseRepository;
use ShivaAssist\View\View;

final class PageController
{
    /** @param array<string, mixed> $config */
    public function __construct(
        private readonly array $config,
        private readonly View $view,
        private readonly string $translationDir,
        private readonly ReleaseRepository $releases,
    ) {
    }

    public function show(string $lang, string $slug): Response
    {
        $template = Pages::ALL[$slug];
        $extra = [];

        if ($template === 'download') {
            $extra['release'] = $this->releases->latest('stable');
            $extra['preview'] = $this->releases->latest('preview');
        }

        return Response::html($this->render($template, $lang, $slug, $extra))
            ->withHeader('Cache-Control', 'public, max-age=300');
    }

    public function notFound(string $lang): Response
    {
        return Response::html($this->render('404', $lang, null), 404);
    }

    public function error(string $lang): Response
    {
        return Response::html($this->render('500', $lang, null), 500);
    }

    /** @param array<string, mixed> $extra */
    private function render(string $template, string $lang, ?string $slug, array $extra = []): string
    {
        $t = new Translator($lang, $this->translationDir);
        $base = $this->config['base_url'];
        $main = $this->config['main_site_url'];
        $titleKey = in_array($template, ['404', '500'], true) ? 'errors.' . $template . '.title' : 'pages.' . $template . '.meta_title';

        $alternates = [];
        if ($slug !== null) {
            foreach ($this->config['languages'] as $code) {
                $alternates[$code] = $base . Pages::path($code, $slug);
            }
        }

        return $this->view->page(in_array($template, ['404', '500'], true) ? 'error' : $template, array_merge([
            't' => $t,
            'lang' => $lang,
            'otherLang' => $lang === 'nl' ? 'en' : 'nl',
            'slug' => $slug,
            'template' => $template,
            'pageTitle' => $t->text($titleKey),
            'description' => $t->text(in_array($template, ['404', '500'], true) ? 'meta.description' : 'pages.' . $template . '.meta_description'),
            'canonical' => $slug !== null ? $base . Pages::path($lang, $slug) : null,
            'alternates' => $alternates,
            'defaultLang' => $this->config['default_language'],
            'url' => static fn (string $page = ''): string => Pages::path($lang, $page),
            'otherLangUrl' => Pages::path($lang === 'nl' ? 'en' : 'nl', $slug ?? ''),
            'mainSite' => $main . '/' . $lang,
            'contactUrl' => $main . '/' . $lang . '/contact',
            'privacyUrl' => $main . '/' . $lang . '/privacy',
            'rescueSite' => $this->config['rescue_site_url'] . '/' . $lang,
            'phone' => $this->config['phone'],
            'assetVersion' => $this->config['asset_version'],
            'year' => (new \DateTimeImmutable('now', new \DateTimeZone('Europe/Amsterdam')))->format('Y'),
        ], $extra));
    }
}
