<?php
/** @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var callable $partial */
$p = 'pages.pricing.';
$promiseIcons = ['eye', 'euro', 'power', 'windows'];
?>
<?= $partial('page-hero', ['key' => 'pages.pricing']) ?>

<section class="section-tight">
    <div class="container">
        <div class="callout callout-warn"><?= $icon('info') ?><p><strong><?= $e($t->text($p . 'provisional.title')) ?></strong> <?= $e($t->text($p . 'provisional.text')) ?></p></div>
    </div>
</section>

<section class="section-tight" aria-labelledby="tiers-title">
    <div class="container">
        <h2 id="tiers-title" class="visually-hidden"><?= $e($t->text($p . 'tiers_title')) ?></h2>
        <div class="tiers">
<?php foreach ($t->get($p . 'tiers') as $i => $tier): ?>
            <article class="tier<?= $i === 1 ? ' featured' : '' ?>">
<?php if ($i === 1): ?>
                <span class="flag"><?= $e($t->text($p . 'popular')) ?></span>
<?php endif; ?>
                <h3><?= $e($tier['name']) ?></h3>
                <p class="for"><?= $e($tier['for']) ?></p>
                <div class="price<?= $tier['price'] === null ? ' tbd' : '' ?>"><?= $tier['price'] === null ? $e($t->text($p . 'tbd')) : $e($tier['price']) ?></div>
                <p class="note"><?= $e($tier['note']) ?></p>
                <ul class="features">
<?php foreach ($tier['features'] as [$included, $label]): ?>
                    <li<?= $included ? '' : ' class="no"' ?>><?= $icon($included ? 'check' : 'x') ?><span><?= $e($label) ?><?php if (!$included): ?><span class="visually-hidden"> (<?= $e($t->text($p . 'not_included')) ?>)</span><?php endif; ?></span></li>
<?php endforeach; ?>
                </ul>
            </article>
<?php endforeach; ?>
        </div>
    </div>
</section>

<section class="section" aria-labelledby="promises-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'promises.eyebrow')) ?></span>
            <h2 id="promises-title"><?= $e($t->text($p . 'promises.title')) ?></h2>
        </div>
        <div class="grid grid-4">
<?php foreach ($t->get($p . 'promises.items') as $i => $item): ?>
            <div class="card"><span class="tile"><?= $icon($promiseIcons[$i]) ?></span><h3><?= $e($item['title']) ?></h3><p><?= $e($item['text']) ?></p></div>
<?php endforeach; ?>
        </div>
    </div>
</section>

<section class="section section-white" aria-labelledby="pfaq-title">
    <div class="container faq-wrap">
        <div>
            <span class="eyebrow"><?= $e($t->text('common.faq')) ?></span>
            <h2 id="pfaq-title"><?= $e($t->text($p . 'faq_title')) ?></h2>
        </div>
        <div class="faq">
<?php foreach ($t->get($p . 'faq') as $item): ?>
            <details><summary><?= $e($item['q']) ?><?= $icon('plus') ?></summary><p><?= $e($item['a']) ?></p></details>
<?php endforeach; ?>
        </div>
    </div>
</section>

<?= $partial('cta') ?>
