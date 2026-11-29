<?php
/** @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var callable $partial @var string $contactUrl @var string $privacyUrl */
$p = 'pages.security.';
$controlIcons = ['eye', 'hand', 'list', 'layers', 'restore', 'sign', 'lock', 'file', 'key'];
?>
<?= $partial('page-hero', ['key' => 'pages.security']) ?>

<section class="section" aria-labelledby="controls-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'controls.eyebrow')) ?></span>
            <h2 id="controls-title"><?= $e($t->text($p . 'controls.title')) ?></h2>
            <p class="lead"><?= $e($t->text($p . 'controls.lead')) ?></p>
        </div>
        <div class="grid grid-3">
<?php foreach ($t->get($p . 'controls.items') as $i => $item): ?>
            <div class="card card-hover"><span class="tile"><?= $icon($controlIcons[$i]) ?></span><h3><?= $e($item['title']) ?></h3><p><?= $e($item['text']) ?></p></div>
<?php endforeach; ?>
        </div>
    </div>
</section>

<section class="section section-white" aria-labelledby="model-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'model.eyebrow')) ?></span>
            <h2 id="model-title"><?= $e($t->text($p . 'model.title')) ?></h2>
            <p class="lead"><?= $e($t->text($p . 'model.lead')) ?></p>
        </div>
        <div class="diagram" role="img" aria-label="<?= $e($t->text($p . 'model.aria')) ?>">
            <div class="node"><span class="tile"><?= $icon('monitor') ?></span><strong><?= $e($t->text($p . 'model.app')) ?></strong><span><?= $e($t->text($p . 'model.app_text')) ?></span></div>
            <div class="link"><?= $icon('pipe') ?><span><?= $e($t->text($p . 'model.channel')) ?></span></div>
            <div class="node dark"><span class="tile"><?= $icon('shield') ?></span><strong><?= $e($t->text($p . 'model.agent')) ?></strong><span><?= $e($t->text($p . 'model.agent_text')) ?></span></div>
            <div class="link"><?= $icon('arrow') ?><span><?= $e($t->text($p . 'model.allowed')) ?></span></div>
            <div class="node"><span class="tile"><?= $icon('windows') ?></span><strong>Windows</strong><span><?= $e($t->text($p . 'model.windows_text')) ?></span></div>
        </div>
        <div class="callout mt"><?= $icon('info') ?><p><?= $e($t->text($p . 'model.server')) ?></p></div>
    </div>
</section>

<section class="section" aria-labelledby="data-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'data.eyebrow')) ?></span>
            <h2 id="data-title"><?= $e($t->text($p . 'data.title')) ?></h2>
            <p class="lead"><?= $e($t->text($p . 'data.lead')) ?></p>
        </div>
        <div class="table-wrap">
            <table>
                <thead><tr><th scope="col"><?= $e($t->text($p . 'data.col_what')) ?></th><th scope="col"><?= $e($t->text($p . 'data.col_where')) ?></th><th scope="col"><?= $e($t->text($p . 'data.col_why')) ?></th></tr></thead>
                <tbody>
<?php foreach ($t->get($p . 'data.rows') as $row): ?>
                    <tr><td><?= $e($row[0]) ?></td><td><?= $e($row[1]) ?></td><td><?= $e($row[2]) ?></td></tr>
<?php endforeach; ?>
                </tbody>
            </table>
        </div>
        <p class="small mt"><?= $e($t->text($p . 'data.note')) ?> <a href="<?= $e($privacyUrl) ?>"><?= $e($t->text('footer.privacy')) ?></a>.</p>
    </div>
</section>

<section class="section section-dark" aria-labelledby="never-title">
    <div class="container split top">
        <div>
            <span class="eyebrow"><?= $e($t->text($p . 'never.eyebrow')) ?></span>
            <h2 id="never-title"><?= $e($t->text($p . 'never.title')) ?></h2>
            <p><?= $e($t->text($p . 'never.lead')) ?></p>
        </div>
        <ul class="grid">
<?php foreach ($t->get($p . 'never.items') as $item): ?>
            <li class="card"><p><strong class="never-x"><?= $icon('x') ?></strong><?= $e($item) ?></p></li>
<?php endforeach; ?>
        </ul>
    </div>
</section>

<section class="section" id="disclosure" aria-labelledby="disclosure-title">
    <div class="container narrow">
        <span class="eyebrow"><?= $e($t->text($p . 'disclosure.eyebrow')) ?></span>
        <h2 id="disclosure-title"><?= $e($t->text($p . 'disclosure.title')) ?></h2>
<?php foreach ($t->get($p . 'disclosure.paragraphs') as $paragraph): ?>
        <p class="muted"><?= $e($paragraph) ?></p>
<?php endforeach; ?>
        <a class="btn" href="<?= $e($contactUrl) ?>"><?= $e($t->text($p . 'disclosure.button')) ?><?= $icon('arrow') ?></a>
    </div>
</section>
