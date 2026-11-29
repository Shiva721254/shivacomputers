<?php
/** @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var callable $partial @var string $contactUrl @var string $rescueSite */
$p = 'pages.emergency.';
?>
<?= $partial('page-hero', ['key' => 'pages.emergency']) ?>

<section class="section-tight">
    <div class="container">
        <div class="callout callout-crit">
            <?= $icon('alert') ?>
            <p><strong><?= $e($t->text($p . 'stop.title')) ?></strong> <?= $e($t->text($p . 'stop.text')) ?></p>
        </div>
    </div>
</section>

<section class="section-tight" aria-labelledby="now-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'now.eyebrow')) ?></span>
            <h2 id="now-title"><?= $e($t->text($p . 'now.title')) ?></h2>
        </div>
        <ol class="steps">
<?php foreach ($t->get($p . 'now.steps') as $step): ?>
            <li><h3><?= $e($step['title']) ?></h3><p><?= $e($step['text']) ?></p></li>
<?php endforeach; ?>
        </ol>
    </div>
</section>

<section class="section" aria-labelledby="ladder-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'ladder.eyebrow')) ?></span>
            <h2 id="ladder-title"><?= $e($t->text($p . 'ladder.title')) ?></h2>
            <p class="lead"><?= $e($t->text($p . 'ladder.lead')) ?></p>
        </div>
        <ol class="ladder">
<?php foreach ($t->get($p . 'ladder.levels') as $i => $level): ?>
            <li<?= $i === 4 ? ' class="last"' : '' ?>><span class="lvl l<?= $i + 1 ?>"><?= $i + 1 ?></span><strong><?= $e($level['title']) ?></strong><span><?= $e($level['text']) ?></span></li>
<?php endforeach; ?>
        </ol>
    </div>
</section>

<section class="section section-white" aria-labelledby="usb-title">
    <div class="container split">
        <div>
            <span class="badge badge-dev"><span class="dot"></span><?= $e($t->text('common.planned')) ?></span>
            <h2 id="usb-title" class="mt"><?= $e($t->text($p . 'usb.title')) ?></h2>
            <p class="muted"><?= $e($t->text($p . 'usb.lead')) ?></p>
            <ul class="checklist">
<?php foreach ($t->get($p . 'usb.points') as $point): ?>
                <li><span class="tick"><?= $icon('check') ?></span><span><strong><?= $e($point['title']) ?></strong><span><?= $e($point['text']) ?></span></span></li>
<?php endforeach; ?>
            </ul>
        </div>
        <div class="card">
            <span class="tile tile-navy"><?= $icon('wrench') ?></span>
            <h3><?= $e($t->text($p . 'today.title')) ?></h3>
            <p><?= $e($t->text($p . 'today.text')) ?></p>
            <div class="actions mt">
                <a class="btn" href="<?= $e($contactUrl) ?>"><?= $e($t->text($p . 'today.contact')) ?><?= $icon('arrow') ?></a>
                <a class="btn btn-ghost" href="<?= $e($rescueSite) ?>"><?= $e($t->text($p . 'today.rescue')) ?></a>
            </div>
        </div>
    </div>
</section>

<?= $partial('cta') ?>
