<?php
/**
 * @var \ShivaRescue\Translator $t
 * @var callable $e
 * @var string $lang
 * @var string $otherLang
 * @var ?string $canonical
 * @var array<string,string> $alternates
 * @var string $defaultLang
 * @var string $mainSite
 * @var string $contactUrl
 * @var string $privacyUrl
 * @var string $year
 * @var string $content
 * @var string $pageTitle
 */
$isHome = $canonical !== null;
$anchor = static fn (string $id): string => $isHome ? '#' . $id : '/' . $lang . '#' . $id;
?>
<!DOCTYPE html>
<html lang="<?= $e($lang) ?>">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title><?= $e($pageTitle) ?></title>
    <meta name="description" content="<?= $e($t->text('meta.description')) ?>">
    <meta name="theme-color" content="#10233e">
<?php if ($canonical !== null): ?>
    <link rel="canonical" href="<?= $e($canonical) ?>">
<?php foreach ($alternates as $code => $url): ?>
    <link rel="alternate" hreflang="<?= $e($code) ?>" href="<?= $e($url) ?>">
<?php endforeach; ?>
    <link rel="alternate" hreflang="x-default" href="<?= $e($alternates[$defaultLang]) ?>">
    <meta property="og:type" content="website">
    <meta property="og:title" content="<?= $e($pageTitle) ?>">
    <meta property="og:description" content="<?= $e($t->text('meta.description')) ?>">
    <meta property="og:url" content="<?= $e($canonical) ?>">
    <meta property="og:locale" content="<?= $lang === 'nl' ? 'nl_NL' : 'en_GB' ?>">
<?php else: ?>
    <meta name="robots" content="noindex">
<?php endif; ?>
    <link rel="icon" href="/assets/img/favicon.svg" type="image/svg+xml">
    <link rel="stylesheet" href="/assets/css/site.css?v=1">
</head>
<body>
<a class="skip" href="#main"><?= $e($t->text('skip')) ?></a>

<header class="site-header">
    <div class="container header-inner">
        <a class="brand" href="/<?= $e($lang) ?>" aria-label="Shiva Rescue OS">
            <span class="brand-mark" aria-hidden="true">SC</span>
            <span class="brand-text"><strong>Shiva Computers</strong><span><?= $e($t->text('brand_sub')) ?></span></span>
        </a>
        <nav class="main-nav" aria-label="<?= $e($t->text('nav.label')) ?>">
            <ul>
                <li><a href="<?= $e($anchor('features')) ?>"><?= $e($t->text('nav.features')) ?></a></li>
                <li><a href="<?= $e($anchor('process')) ?>"><?= $e($t->text('nav.process')) ?></a></li>
                <li><a href="<?= $e($anchor('safety')) ?>"><?= $e($t->text('nav.safety')) ?></a></li>
                <li><a href="<?= $e($anchor('status')) ?>"><?= $e($t->text('nav.status')) ?></a></li>
                <li><a href="<?= $e($anchor('faq')) ?>"><?= $e($t->text('nav.faq')) ?></a></li>
            </ul>
        </nav>
        <div class="header-actions">
            <a class="lang" href="/<?= $e($otherLang) ?>" hreflang="<?= $e($otherLang) ?>" lang="<?= $e($otherLang) ?>" title="<?= $e($t->text('lang_switch_label')) ?>"><?= $e($t->text('lang_switch')) ?></a>
            <a class="btn btn-small" href="<?= $e($contactUrl) ?>"><?= $e($t->text('nav.contact')) ?></a>
        </div>
    </div>
</header>

<main id="main">
<?= $content ?>
</main>

<footer class="site-footer">
    <div class="container footer-inner">
        <div class="footer-brand">
            <a class="brand brand-light" href="<?= $e($mainSite) ?>">
                <span class="brand-mark" aria-hidden="true">SC</span>
                <span class="brand-text"><strong>Shiva Computers</strong><span><?= $e($t->text('brand_sub')) ?></span></span>
            </a>
            <p><?= $e($t->text('footer.about')) ?></p>
        </div>
        <ul class="footer-links">
            <li><a href="<?= $e($mainSite) ?>"><?= $e($t->text('footer.main_site')) ?></a></li>
            <li><a href="<?= $e($contactUrl) ?>"><?= $e($t->text('footer.contact')) ?></a></li>
            <li><a href="<?= $e($privacyUrl) ?>"><?= $e($t->text('footer.privacy')) ?></a></li>
        </ul>
    </div>
    <div class="container footer-bottom">
        <span>&copy; <?= $e($year) ?> <?= $e($t->text('footer.rights')) ?></span>
        <span><?= $e($t->text('footer.no_cookies')) ?></span>
    </div>
</footer>
</body>
</html>
