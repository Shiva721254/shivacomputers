<?php
/** @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var callable $partial @var string $lang @var string $contactUrl */
$p = 'pages.unlock.';
?>
<?= $partial('page-hero', ['key' => 'pages.unlock']) ?>

<section class="section-tight" aria-labelledby="unlock-plans-title">
    <div class="container">
        <h2 id="unlock-plans-title" class="visually-hidden"><?= $e($t->text($p . 'plans_title')) ?></h2>
        <div class="tiers">
<?php foreach ($t->get($p . 'plans') as $plan): ?>
            <article class="tier<?= !empty($plan['featured']) ? ' featured' : '' ?>">
<?php if (!empty($plan['badge'])): ?>
                <span class="flag"><?= $e($plan['badge']) ?></span>
<?php endif; ?>
                <h3><?= $e($plan['name']) ?></h3>
                <p class="for"><?= $e($plan['for']) ?></p>
                <div class="price"><?= $e($plan['price']) ?></div>
                <p class="note"><?= $e($plan['note']) ?></p>
                <ul class="features">
<?php foreach ($plan['features'] as $feat): ?>
                    <li><?= $icon('check') ?><span><?= $e($feat) ?></span></li>
<?php endforeach; ?>
                </ul>
                <form method="post" action="/api/v1/unlock/checkout" class="actions mt">
                    <input type="hidden" name="lang" value="<?= $e($lang) ?>">
                    <input type="hidden" name="plan" value="<?= $e($plan['id']) ?>">
                    <button type="submit" class="btn btn-primary"><?= $e($plan['button']) ?></button>
                </form>
            </article>
<?php endforeach; ?>
        </div>

        <div class="pay-methods" aria-label="<?= $e($t->text($p . 'methods.label')) ?>">
            <p class="pay-methods-title"><?= $e($t->text($p . 'methods.title')) ?></p>
            <div class="pay-badges">
                <span class="pay-badge">
                    <svg class="pay-icon" viewBox="0 0 36 24" aria-hidden="true" focusable="false"><rect x="1" y="1" width="34" height="22" rx="4" fill="#cc0066"/><text x="18" y="15.5" text-anchor="middle" fill="#fff" font-size="9" font-weight="700" font-family="system-ui,sans-serif">iDEAL</text></svg>
                    <span>iDEAL</span>
                </span>
                <span class="pay-badge">
                    <svg class="pay-icon" viewBox="0 0 36 24" aria-hidden="true" focusable="false"><rect x="1" y="1" width="34" height="22" rx="4" fill="#1a1f71"/><text x="18" y="15.5" text-anchor="middle" fill="#fff" font-size="9" font-weight="700" font-family="system-ui,sans-serif">VISA</text></svg>
                    <span><?= $e($t->text($p . 'methods.debit')) ?></span>
                </span>
                <span class="pay-badge">
                    <svg class="pay-icon" viewBox="0 0 36 24" aria-hidden="true" focusable="false"><rect x="1" y="1" width="34" height="22" rx="4" fill="#263545"/><circle cx="14.5" cy="12" r="6" fill="#eb001b"/><circle cx="21.5" cy="12" r="6" fill="#f79e1b" fill-opacity="0.9"/></svg>
                    <span><?= $e($t->text($p . 'methods.credit')) ?></span>
                </span>
            </div>
            <p class="note"><?= $e($t->text($p . 'checkout.note')) ?> <a href="<?= $e($contactUrl) ?>"><?= $e($t->text($p . 'checkout.contact_link')) ?></a>.</p>
        </div>
    </div>
</section>

<section class="section" aria-labelledby="unlock-steps-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'steps.eyebrow')) ?></span>
            <h2 id="unlock-steps-title"><?= $e($t->text($p . 'steps.title')) ?></h2>
        </div>
        <div class="grid grid-3">
<?php foreach ($t->get($p . 'steps.items') as $step): ?>
            <div class="card"><h3><?= $e($step['title']) ?></h3><p><?= $e($step['text']) ?></p></div>
<?php endforeach; ?>
        </div>
    </div>
</section>
