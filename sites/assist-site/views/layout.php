<?php
/**
 * @var \ShivaAssist\I18n\Translator $t
 * @var callable $e
 * @var callable $icon
 * @var callable $url
 * @var string $lang
 * @var list<array{code: string, name: string, label: string, url: string}> $languages
 * @var array<string, mixed> $shivaNav
 * @var ?string $slug
 * @var string $template
 * @var ?string $canonical
 * @var array<string,string> $alternates
 * @var string $defaultLang
 * @var string $pageTitle
 * @var string $description
 * @var string $mainSite
 * @var string $contactUrl
 * @var string $privacyUrl
 * @var ?string $phone
 * @var string $assetVersion
 * @var string $year
 * @var string $content
 */
$current = static fn (string $page): string => $slug === $page ? ' aria-current="page"' : '';
$flushFooter = in_array($template, ['home'], true);
?>
<!DOCTYPE html>
<html lang="<?= $e($lang) ?>">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title><?= $e($pageTitle) ?></title>
    <meta name="description" content="<?= $e($description) ?>">
    <meta name="theme-color" content="#0f2139">
<?php if ($canonical !== null): ?>
    <link rel="canonical" href="<?= $e($canonical) ?>">
<?php foreach ($alternates as $code => $href): ?>
    <link rel="alternate" hreflang="<?= $e($code) ?>" href="<?= $e($href) ?>">
<?php endforeach; ?>
    <link rel="alternate" hreflang="x-default" href="<?= $e($alternates[$defaultLang]) ?>">
    <meta property="og:type" content="website">
    <meta property="og:site_name" content="Shiva Assist">
    <meta property="og:title" content="<?= $e($pageTitle) ?>">
    <meta property="og:description" content="<?= $e($description) ?>">
    <meta property="og:url" content="<?= $e($canonical) ?>">
    <meta property="og:locale" content="<?= $e($t->text('language.locale')) ?>">
<?php else: ?>
    <meta name="robots" content="noindex">
<?php endif; ?>
    <link rel="icon" href="/assets/img/favicon.svg" type="image/svg+xml">
    <link rel="preload" href="/assets/fonts/inter-400.woff2" as="font" type="font/woff2" crossorigin>
    <link rel="preload" href="/assets/fonts/inter-700.woff2" as="font" type="font/woff2" crossorigin>
    <link rel="stylesheet" href="/assets/shiva-nav/shiva-nav.css?v=1.1">
    <link rel="stylesheet" href="/assets/css/site.css?v=<?= $e($assetVersion) ?>">
</head>
<body>
<a class="skip" href="#main"><?= $e($t->text('skip')) ?></a>

<header class="site-header">
<?php require __DIR__ . '/../shiva-nav/header.php'; ?>
    <div class="product-bar">
        <div class="container product-bar-inner">
            <a class="product-name" href="<?= $e($url()) ?>"><span class="product-mark" aria-hidden="true">SA</span>Shiva Assist</a>
            <nav class="product-nav" aria-label="<?= $e($t->text('nav.product_label')) ?>">
                <ul>
<?php foreach (\ShivaAssist\Pages::NAVIGATION as $page): ?>
                    <li><a href="<?= $e($url($page)) ?>"<?= $current($page) ?>><?= $e($t->text('nav.' . $page)) ?></a></li>
<?php endforeach; ?>
                </ul>
            </nav>
        </div>
    </div>
</header>

<main id="main">
<?= $content ?>
</main>

<footer class="site-footer<?= $flushFooter ? ' flush' : '' ?>">
    <div class="container">
        <div class="footer-grid">
            <div>
                <a class="brand" href="<?= $e($url()) ?>">
                    <span class="brand-mark" aria-hidden="true">SC</span>
                    <span class="brand-text"><strong>Shiva Computers</strong><span>Assist</span></span>
                </a>
                <p><?= $e($t->text('footer.about')) ?></p>
            </div>
            <div>
                <h3><?= $e($t->text('footer.product')) ?></h3>
                <ul>
<?php foreach (\ShivaAssist\Pages::NAVIGATION as $page): ?>
                    <li><a href="<?= $e($url($page)) ?>"><?= $e($t->text('nav.' . $page)) ?></a></li>
<?php endforeach; ?>
                </ul>
            </div>
            <div>
                <h3><?= $e($t->text('footer.company')) ?></h3>
                <ul>
                    <li><a href="<?= $e($mainSite) ?>"><?= $e($t->text('footer.main_site')) ?></a></li>
                    <li><a href="<?= $e($rescueSite) ?>">Shiva Rescue OS</a></li>
                    <li><a href="<?= $e($contactUrl) ?>"><?= $e($t->text('footer.contact')) ?></a></li>
                </ul>
            </div>
            <div>
                <h3><?= $e($t->text('footer.legal')) ?></h3>
                <ul>
                    <li><a href="<?= $e($privacyUrl) ?>"><?= $e($t->text('footer.privacy')) ?></a></li>
                    <li><a href="<?= $e($url('security')) ?>#disclosure"><?= $e($t->text('footer.disclosure')) ?></a></li>
                    <li><a href="/api/v1/health"><?= $e($t->text('footer.status')) ?></a></li>
                </ul>
            </div>
        </div>
        <div class="footer-bottom">
            <span>&copy; <?= $e($year) ?> Shiva Computers · <?= $e($t->text('footer.kvk')) ?></span>
            <span><?= $e($t->text('footer.no_cookies')) ?></span>
        </div>
    </div>
</footer>
</body>
</html>
