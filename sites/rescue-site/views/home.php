<?php
/**
 * @var \ShivaRescue\Translator $t
 * @var callable $e
 * @var string $contactUrl
 * @var ?string $phone
 */
$icon = require __DIR__ . '/partials/icon.php';
$why = ['database', 'list', 'file'];
$featureIcons = ['cpu', 'drive', 'report', 'restore', 'wrench', 'erase'];
$safetyIcons = ['eye', 'copy', 'shield', 'key', 'lock', 'check'];
$tel = $phone !== null ? preg_replace('/[^0-9+]/', '', $phone) : null;
?>
<section class="hero">
    <div class="container hero-inner">
        <div class="hero-copy">
            <p class="badge"><span class="dot" aria-hidden="true"></span><?= $e($t->text('hero.badge')) ?></p>
            <p class="eyebrow">Shiva Rescue OS</p>
            <h1><?= $e($t->text('hero.title')) ?></h1>
            <p class="lead"><?= $e($t->text('hero.lead')) ?></p>
            <div class="actions">
                <a class="btn" href="<?= $e($contactUrl) ?>"><?= $e($t->text('hero.cta_primary')) ?> <?= $icon('arrow') ?></a>
                <a class="btn btn-ghost" href="#process"><?= $e($t->text('hero.cta_secondary')) ?></a>
            </div>
            <p class="hero-note"><?= $e($t->text('hero.note')) ?></p>
        </div>

        <figure class="panel" aria-labelledby="panel-caption">
            <div class="panel-bar" aria-hidden="true"><span></span><span></span><span></span></div>
            <div class="panel-head">
                <strong><?= $e($t->text('panel.title')) ?></strong>
                <span><?= $e($t->text('panel.device')) ?></span>
            </div>
            <ul class="scan">
<?php foreach ($t->get('panel.rows') as $row): ?>
                <li>
                    <span class="scan-label"><?= $e($row['label']) ?></span>
                    <span class="scan-value"><?= $e($row['value']) ?></span>
                    <span class="pill pill-<?= $e($row['status']) ?>"><?= $e($row['tag']) ?></span>
                </li>
<?php endforeach; ?>
            </ul>
            <p class="panel-advice"><strong><?= $e($t->text('panel.advice_label')) ?>:</strong> <?= $e($t->text('panel.advice')) ?></p>
            <figcaption id="panel-caption"><?= $e($t->text('panel.caption')) ?></figcaption>
        </figure>
    </div>
</section>

<section class="section" id="why" aria-labelledby="why-title">
    <div class="container">
        <div class="section-head">
            <p class="eyebrow"><?= $e($t->text('why.kicker')) ?></p>
            <h2 id="why-title"><?= $e($t->text('why.title')) ?></h2>
            <p class="lead"><?= $e($t->text('why.lead')) ?></p>
        </div>
        <div class="grid grid-3">
<?php foreach ($t->get('why.items') as $i => $item): ?>
            <article class="card">
                <span class="card-icon"><?= $icon($why[$i] ?? 'check') ?></span>
                <h3><?= $e($item['title']) ?></h3>
                <p><?= $e($item['text']) ?></p>
            </article>
<?php endforeach; ?>
        </div>
    </div>
</section>

<section class="section section-tint" id="features" aria-labelledby="features-title">
    <div class="container">
        <div class="section-head">
            <p class="eyebrow"><?= $e($t->text('features.kicker')) ?></p>
            <h2 id="features-title"><?= $e($t->text('features.title')) ?></h2>
            <p class="lead"><?= $e($t->text('features.lead')) ?></p>
        </div>
        <div class="grid grid-3">
<?php foreach ($t->get('features.items') as $i => $item): ?>
            <article class="card feature <?= $item['phase'] === 'later' ? 'feature-later' : '' ?>">
                <div class="feature-top">
                    <span class="card-icon"><?= $icon($featureIcons[$i] ?? 'check') ?></span>
                    <span class="phase phase-<?= $e($item['phase']) ?>"><?= $e($t->text('features.' . $item['phase'])) ?></span>
                </div>
                <h3><?= $e($item['title']) ?></h3>
                <p><?= $e($item['text']) ?></p>
            </article>
<?php endforeach; ?>
        </div>
    </div>
</section>

<section class="section" id="process" aria-labelledby="process-title">
    <div class="container">
        <div class="section-head">
            <p class="eyebrow"><?= $e($t->text('process.kicker')) ?></p>
            <h2 id="process-title"><?= $e($t->text('process.title')) ?></h2>
            <p class="lead"><?= $e($t->text('process.lead')) ?></p>
        </div>
        <ol class="steps">
<?php foreach ($t->get('process.steps') as $i => $step): ?>
            <li class="step<?= $i === 3 ? ' step-key' : '' ?>">
                <span class="step-num" aria-hidden="true"><?= sprintf('%02d', $i + 1) ?></span>
                <h3><?= $e($step['title']) ?></h3>
                <p><?= $e($step['text']) ?></p>
            </li>
<?php endforeach; ?>
        </ol>
    </div>
</section>

<section class="section section-dark" id="safety" aria-labelledby="safety-title">
    <div class="container">
        <div class="section-head">
            <p class="eyebrow"><?= $e($t->text('safety.kicker')) ?></p>
            <h2 id="safety-title"><?= $e($t->text('safety.title')) ?></h2>
            <p class="lead"><?= $e($t->text('safety.lead')) ?></p>
        </div>
        <ul class="grid grid-3 safety-list">
<?php foreach ($t->get('safety.items') as $i => $item): ?>
            <li>
                <span class="card-icon"><?= $icon($safetyIcons[$i] ?? 'check') ?></span>
                <div>
                    <h3><?= $e($item['title']) ?></h3>
                    <p><?= $e($item['text']) ?></p>
                </div>
            </li>
<?php endforeach; ?>
        </ul>
        <aside class="limits">
            <span class="card-icon"><?= $icon('alert') ?></span>
            <div>
                <h3><?= $e($t->text('safety.limits_title')) ?></h3>
                <p><?= $e($t->text('safety.limits')) ?></p>
            </div>
        </aside>
    </div>
</section>

<section class="section section-tint" id="pricing" aria-labelledby="pricing-title">
    <div class="container">
        <div class="section-head">
            <p class="eyebrow"><?= $e($t->text('pricing.kicker')) ?></p>
            <h2 id="pricing-title"><?= $e($t->text('pricing.title')) ?></h2>
            <p class="lead"><?= $e($t->text('pricing.lead')) ?></p>
        </div>
        <ul class="grid grid-3">
<?php foreach ($t->get('pricing.items') as $item): ?>
            <li class="card">
                <p class="eyebrow"><?= $e($item['price']) ?></p>
                <h3><?= $e($item['title']) ?></h3>
                <p><?= $e($item['text']) ?></p>
            </li>
<?php endforeach; ?>
        </ul>
    </div>
</section>

<section class="section" id="status" aria-labelledby="status-title">
    <div class="container status-layout">
        <div class="section-head">
            <p class="eyebrow"><?= $e($t->text('status.kicker')) ?></p>
            <h2 id="status-title"><?= $e($t->text('status.title')) ?></h2>
            <p class="lead"><?= $e($t->text('status.lead')) ?></p>
            <p class="small"><?= $e($t->text('status.note')) ?></p>
        </div>
        <ol class="timeline">
<?php foreach ($t->get('status.items') as $item): ?>
            <li class="timeline-item timeline-<?= $e($item['state']) ?>">
                <div class="timeline-meta">
                    <span class="state"><?= $e($t->text('status.states.' . $item['state'])) ?></span>
                    <span class="when"><?= $e($item['when']) ?></span>
                </div>
                <h3><?= $e($item['title']) ?></h3>
                <p><?= $e($item['text']) ?></p>
            </li>
<?php endforeach; ?>
        </ol>
    </div>
</section>

<section class="section section-tint" id="faq" aria-labelledby="faq-title">
    <div class="container faq-layout">
        <div class="section-head">
            <p class="eyebrow"><?= $e($t->text('faq.kicker')) ?></p>
            <h2 id="faq-title"><?= $e($t->text('faq.title')) ?></h2>
        </div>
        <div class="faq">
<?php foreach ($t->get('faq.items') as $i => $item): ?>
            <details<?= $i === 0 ? ' open' : '' ?>>
                <summary><?= $e($item['q']) ?></summary>
                <p><?= $e($item['a']) ?></p>
            </details>
<?php endforeach; ?>
        </div>
    </div>
</section>

<section class="cta" aria-labelledby="cta-title">
    <div class="container cta-inner">
        <div>
            <h2 id="cta-title"><?= $e($t->text('cta.title')) ?></h2>
            <p><?= $e($t->text('cta.text')) ?></p>
        </div>
        <div class="actions">
            <a class="btn btn-light" href="<?= $e($contactUrl) ?>"><?= $e($t->text('cta.button')) ?> <?= $icon('arrow') ?></a>
<?php if ($tel !== null && $tel !== ''): ?>
            <a class="btn btn-outline-light" href="tel:<?= $e($tel) ?>"><?= $icon('phone') ?> <?= $e($t->text('cta.call')) ?></a>
<?php endif; ?>
        </div>
    </div>
</section>
