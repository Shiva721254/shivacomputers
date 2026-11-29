<?php

declare(strict_types=1);

namespace ShivaRescue\Controllers;

use ShivaRescue\Http\Response;
use ShivaRescue\Translator;
use ShivaRescue\View;
use ShivaNav\Navigation;

final class PageController
{
    /** @param array<string, mixed> $config */
    public function __construct(
        private readonly array $config,
        private readonly View $view,
        private readonly string $translationDir,
        private readonly Navigation $navigation,
    ) {
    }

    public function home(string $lang): Response
    {
        return new Response(200, $this->page('home', $lang, '/' . $lang));
    }

    public function notFound(string $lang): Response
    {
        return new Response(404, $this->page('404', $lang, null));
    }

    private function page(string $template, string $lang, ?string $path): string
    {
        $t = new Translator($lang, $this->translationDir);
        $base = $this->config['base_url'];
        $main = $this->config['main_site_url'];

        $alternates = [];
        if ($path !== null) {
            foreach ($this->config['languages'] as $code) {
                $alternates[$code] = $base . '/' . $code;
            }
        }

        $other = $lang === 'nl' ? 'en' : 'nl';

        return $this->view->render($template, [
            'shivaNav' => $this->navigation->build($lang, 'rescue', [[
                'code' => $other,
                'name' => $t->text('lang_switch'),
                'title' => $t->text('lang_switch_label'),
                'url' => '/' . $other,
            ]]),
            't' => $t,
            'pageTitle' => $t->text($template === '404' ? 'meta.not_found_title' : 'meta.title'),
            'lang' => $lang,
            'otherLang' => $lang === 'nl' ? 'en' : 'nl',
            'canonical' => $path !== null ? $base . $path : null,
            'alternates' => $alternates,
            'defaultLang' => $this->config['default_language'],
            'mainSite' => $main . '/' . $lang,
            'contactUrl' => $main . '/' . $lang . '/contact',
            'privacyUrl' => $main . '/' . $lang . '/privacy',
            'phone' => $this->config['phone'],
            'year' => (new \DateTimeImmutable('now', new \DateTimeZone('Europe/Amsterdam')))->format('Y'),
        ]);
    }
}
