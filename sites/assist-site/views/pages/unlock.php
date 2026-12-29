<?php
/** @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var callable $partial @var string $lang @var string $contactUrl */
$p = 'pages.unlock.';
?>
<?= $partial('page-hero', ['key' => 'pages.unlock']) ?>

<section class="section-tight" aria-labelledby="unlock-checkout-title">
    <div class="container">
        <div class="card">
            <h2 id="unlock-checkout-title"><?= $e($t->text($p . 'checkout.title')) ?></h2>
            <p><?= $e($t->text($p . 'checkout.text')) ?></p>
            <ul class="features">
<?php foreach ($t->get($p . 'checkout.included') as $item): ?>
                <li><?= $icon('check') ?><span><?= $e($item) ?></span></li>
<?php endforeach; ?>
            </ul>
            <form method="post" action="/api/v1/unlock/checkout" class="actions mt">
                <input type="hidden" name="lang" value="<?= $e($lang) ?>">
                <input type="hidden" name="tier" value="recovery">
                <button type="submit" class="btn btn-primary"><?= $e($t->text($p . 'checkout.button')) ?></button>
            </form>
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
