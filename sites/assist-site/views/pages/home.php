<?php
/**
 * @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var callable $partial
 * @var ?\ShivaAssist\Releases\Release $release
 */
$h = 'pages.home.';
$released = ($release ?? null) !== null;
$faqItems = $t->get($h . 'faq.items');
if ($released) {
    $faqItems[0] = $t->get($h . 'faq.available_item');
}
$moduleIcons = ['cpu', 'memory', 'drive', 'battery', 'windows', 'refresh', 'chip', 'shield', 'network', 'app', 'gauge', 'power'];
$safetyIcons = ['eye', 'hand', 'list', 'lock', 'key', 'sign'];
?>
<section class="hero">
    <div class="container hero-inner">
        <div>
            <span class="badge badge-dark"><span class="dot"></span><?= $e($t->text($released ? 'status_badge_available' : 'status_badge')) ?></span>
            <h1><?= $e($t->text($h . 'hero.title_1')) ?> <em><?= $e($t->text($h . 'hero.title_2')) ?></em></h1>
            <p class="lead"><?= $e($t->text($h . 'hero.lead')) ?></p>
            <div class="actions">
                <a class="btn" href="<?= $e($url('how-it-works')) ?>"><?= $e($t->text($h . 'hero.primary')) ?><?= $icon('arrow') ?></a>
                <a class="btn btn-glass" href="<?= $e($url('emergency')) ?>"><?= $icon('power') ?><?= $e($t->text($h . 'hero.secondary')) ?></a>
            </div>
            <ul class="hero-meta">
<?php foreach ($t->get($h . 'hero.points') as $point): ?>
                <li><?= $icon('check') ?><?= $e($point) ?></li>
<?php endforeach; ?>
            </ul>
        </div>
        <div class="hero-visual">
            <?= $partial('app-window') ?>
            <div class="float-card" aria-hidden="true">
                <span class="ico"><?= $icon('verify') ?></span>
                <span><strong><?= $e($t->text($h . 'hero.float_title')) ?></strong><?= $e($t->text($h . 'hero.float_text')) ?></span>
            </div>
            <p class="app-note"><?= $e($t->text('common.illustrative')) ?></p>
        </div>
    </div>
</section>

<section class="section" aria-labelledby="principle-title">
    <div class="container">
        <div class="section-head center">
            <span class="eyebrow"><?= $e($t->text($h . 'principle.eyebrow')) ?></span>
            <h2 id="principle-title"><?= $e($t->text($h . 'principle.title')) ?></h2>
            <p class="lead"><?= $e($t->text($h . 'principle.lead')) ?></p>
        </div>
        <ol class="principle">
<?php foreach ($t->get($h . 'principle.steps') as $i => $step): ?>
            <li<?= $i === 2 ? ' class="hl"' : '' ?>><h3><?= $e($step['title']) ?></h3><p><?= $e($step['text']) ?></p></li>
<?php endforeach; ?>
        </ol>
    </div>
</section>

<section class="section section-white" id="modules" aria-labelledby="modules-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($h . 'modules.eyebrow')) ?></span>
            <h2 id="modules-title"><?= $e($t->text($h . 'modules.title')) ?></h2>
            <p class="lead"><?= $e($t->text($h . 'modules.lead')) ?></p>
        </div>
        <div class="modules">
<?php foreach ($t->get($h . 'modules.items') as $i => $module): ?>
            <div class="module">
                <span class="tile"><?= $icon($moduleIcons[$i]) ?></span>
                <div><h3><?= $e($module['title']) ?></h3><p><?= $e($module['text']) ?></p></div>
            </div>
<?php endforeach; ?>
        </div>
    </div>
</section>

<section class="section" aria-labelledby="findings-title">
    <div class="container split">
        <div>
            <span class="eyebrow"><?= $e($t->text($h . 'findings.eyebrow')) ?></span>
            <h2 id="findings-title"><?= $e($t->text($h . 'findings.title')) ?></h2>
            <p class="muted"><?= $e($t->text($h . 'findings.lead')) ?></p>
            <ul class="legend">
<?php foreach (['critical', 'warning', 'information', 'healthy', 'unknown'] as $state): ?>
                <li><span class="sev sev-<?= $state ?>"><?= $e($t->text('severity.' . $state)) ?></span><?= $e($t->text($h . 'findings.legend.' . $state)) ?></li>
<?php endforeach; ?>
            </ul>
            <div class="callout mt">
                <?= $icon('info') ?>
                <p><strong><?= $e($t->text($h . 'findings.unknown_title')) ?></strong> <?= $e($t->text($h . 'findings.unknown_text')) ?></p>
            </div>
        </div>
        <article class="finding" aria-label="<?= $e($t->text($h . 'findings.example_label')) ?>">
            <div class="finding-head">
                <span class="sev sev-critical"><?= $e($t->text('severity.critical')) ?></span>
                <h3><?= $e($t->text($h . 'findings.example.title')) ?></h3>
                <span class="finding-id">WIN-INTEGRITY-001</span>
            </div>
            <dl>
<?php foreach (['evidence', 'cause', 'advice', 'check'] as $field): ?>
                <div class="row"><dt><?= $e($t->text($h . 'findings.fields.' . $field)) ?></dt><dd><?= $field === 'cause' ? '<em>' . $e($t->text($h . 'findings.example.' . $field)) . '</em>' : $e($t->text($h . 'findings.example.' . $field)) ?></dd></div>
<?php endforeach; ?>
            </dl>
            <div class="finding-foot">
                <span class="badge badge-teal"><?= $icon('clock') ?><?= $e($t->text($h . 'findings.example.duration')) ?></span>
                <span class="badge badge-teal"><?= $icon('hand') ?><?= $e($t->text($h . 'findings.example.consent')) ?></span>
            </div>
        </article>
    </div>
</section>

<section class="section section-white" aria-labelledby="paths-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($h . 'paths.eyebrow')) ?></span>
            <h2 id="paths-title"><?= $e($t->text($h . 'paths.title')) ?></h2>
            <p class="lead"><?= $e($t->text($h . 'paths.lead')) ?></p>
        </div>
        <div class="paths">
<?php foreach (['normal' => 'windows', 'emergency' => 'power'] as $key => $ico): ?>
            <div class="path<?= $key === 'emergency' ? ' emergency' : '' ?>">
                <div class="path-head"><span class="tile"><?= $icon($ico) ?></span><h3><?= $e($t->text($h . 'paths.' . $key . '.title')) ?></h3></div>
                <ol>
<?php foreach ($t->get($h . 'paths.' . $key . '.steps') as $step): ?>
                    <li><span><strong><?= $e($step['title']) ?>.</strong> <?= $e($step['text']) ?></span></li>
<?php endforeach; ?>
                </ol>
                <a class="link-arrow" href="<?= $e($url($key === 'normal' ? 'how-it-works' : 'emergency')) ?>"><?= $e($t->text($h . 'paths.' . $key . '.link')) ?><?= $icon('arrow') ?></a>
            </div>
<?php endforeach; ?>
        </div>
        <div class="merge"><?= $icon('layers') ?><span><strong><?= $e($t->text($h . 'paths.merge_title')) ?></strong> <?= $e($t->text($h . 'paths.merge_text')) ?></span></div>
    </div>
</section>

<section class="section section-dark" aria-labelledby="safety-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($h . 'safety.eyebrow')) ?></span>
            <h2 id="safety-title"><?= $e($t->text($h . 'safety.title')) ?></h2>
            <p class="lead"><?= $e($t->text($h . 'safety.lead')) ?></p>
        </div>
        <div class="grid grid-3">
<?php foreach ($t->get($h . 'safety.items') as $i => $item): ?>
            <div class="card"><span class="tile"><?= $icon($safetyIcons[$i]) ?></span><h3><?= $e($item['title']) ?></h3><p><?= $e($item['text']) ?></p></div>
<?php endforeach; ?>
        </div>
        <p class="principle-line"><a class="btn btn-glass" href="<?= $e($url('security')) ?>"><?= $e($t->text($h . 'safety.link')) ?><?= $icon('arrow') ?></a></p>
    </div>
</section>

<section class="section-tight" aria-labelledby="promise-title">
    <div class="container">
        <div class="promise">
            <span class="big" aria-hidden="true">€0</span>
            <div>
                <h2 id="promise-title"><?= $e($t->text($h . 'promise.title')) ?></h2>
                <p><?= $e($t->text($h . 'promise.text')) ?></p>
            </div>
            <a class="btn btn-ghost" href="<?= $e($url('pricing')) ?>"><?= $e($t->text($h . 'promise.link')) ?><?= $icon('arrow') ?></a>
        </div>
    </div>
</section>

<section class="section" id="faq" aria-labelledby="faq-title">
    <div class="container faq-wrap">
        <div>
            <span class="eyebrow"><?= $e($t->text($h . 'faq.eyebrow')) ?></span>
            <h2 id="faq-title"><?= $e($t->text($h . 'faq.title')) ?></h2>
            <p class="muted"><?= $e($t->text($h . 'faq.lead')) ?></p>
        </div>
        <div class="faq">
<?php foreach ($faqItems as $i => $item): ?>
            <details<?= $i === 0 ? ' open' : '' ?>>
                <summary><?= $e($item['q']) ?><?= $icon('plus') ?></summary>
                <p><?= $e($item['a']) ?></p>
            </details>
<?php endforeach; ?>
        </div>
    </div>
</section>

<?= $partial('cta') ?>
