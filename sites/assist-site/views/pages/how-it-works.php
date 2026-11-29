<?php
/** @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var callable $partial */
$p = 'pages.how-it-works.';
$stageIcons = ['download', 'search', 'list', 'choice', 'wrench', 'verify', 'user'];
$extraIcons = ['cloud-off', 'file', 'chat'];
?>
<?= $partial('page-hero', ['key' => 'pages.how-it-works']) ?>

<section class="section" aria-labelledby="journey-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'journey.eyebrow')) ?></span>
            <h2 id="journey-title"><?= $e($t->text($p . 'journey.title')) ?></h2>
            <p class="lead"><?= $e($t->text($p . 'journey.lead')) ?></p>
        </div>
        <ol class="timeline">
<?php foreach ($t->get($p . 'journey.stages') as $i => $stage): ?>
            <li>
                <span class="num"><?= $icon($stageIcons[$i]) ?></span>
                <div class="body">
                    <h3><small><?= $e(sprintf('%02d', $i + 1)) ?></small><?= $e($stage['title']) ?></h3>
                    <div class="cols">
                        <div><strong><?= $e($t->text($p . 'journey.you_see')) ?></strong><?= $e($stage['see']) ?></div>
                        <div><strong><?= $e($t->text($p . 'journey.it_does')) ?></strong><?= $e($stage['does']) ?></div>
                    </div>
                </div>
            </li>
<?php endforeach; ?>
        </ol>
    </div>
</section>

<section class="section section-dark" aria-labelledby="repair-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'repair.eyebrow')) ?></span>
            <h2 id="repair-title"><?= $e($t->text($p . 'repair.title')) ?></h2>
            <p class="lead"><?= $e($t->text($p . 'repair.lead')) ?></p>
        </div>
        <ol class="flow">
<?php foreach ($t->get($p . 'repair.steps') as $i => $step): ?>
            <li<?= in_array($i, [2, 6], true) ? ' class="hl"' : '' ?>><strong><?= $e($step['title']) ?></strong><?= $e($step['text']) ?></li>
<?php endforeach; ?>
        </ol>
        <div class="grid grid-3 mt">
<?php foreach ($t->get($p . 'repair.rules') as $rule): ?>
            <div class="card"><h3><?= $e($rule['title']) ?></h3><p><?= $e($rule['text']) ?></p></div>
<?php endforeach; ?>
        </div>
    </div>
</section>

<section class="section" aria-labelledby="extra-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'extra.eyebrow')) ?></span>
            <h2 id="extra-title"><?= $e($t->text($p . 'extra.title')) ?></h2>
        </div>
        <div class="grid grid-3">
<?php foreach ($t->get($p . 'extra.items') as $i => $item): ?>
            <div class="card card-hover"><span class="tile"><?= $icon($extraIcons[$i]) ?></span><h3><?= $e($item['title']) ?></h3><p><?= $e($item['text']) ?></p></div>
<?php endforeach; ?>
        </div>
    </div>
</section>

<?= $partial('cta') ?>
