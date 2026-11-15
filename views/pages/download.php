<?php
/**
 * @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var callable $partial
 * @var ?\ShivaAssist\Releases\Release $release @var ?\ShivaAssist\Releases\Release $preview
 * @var string $lang @var string $contactUrl
 */
$p = 'pages.download.';
$current = 1; // Roadmap stage in progress (SC-SA-PRA section 13).
$date = static fn (\DateTimeImmutable $d): string => $d->format($lang === 'nl' ? 'd-m-Y' : 'j M Y');
?>
<?= $partial('page-hero', ['key' => 'pages.download']) ?>

<section class="section" aria-labelledby="dl-title">
    <div class="container dl">
        <div class="dl-card">
<?php if ($release !== null): ?>
            <div class="state">
                <span class="tile"><?= $icon('download') ?></span>
                <div><h2 id="dl-title"><?= $e(sprintf($t->text($p . 'available.title'), $release->version)) ?></h2><span class="small"><?= $e(sprintf($t->text($p . 'available.published'), $date($release->published))) ?></span></div>
            </div>
<?php if ($release->notes($lang) !== null): ?>
            <p class="muted"><?= $e((string) $release->notes($lang)) ?></p>
<?php endif; ?>
            <dl class="meta-list">
                <dt><?= $e($t->text($p . 'available.size')) ?></dt><dd><?= $e($release->sizeLabel()) ?></dd>
                <dt><?= $e($t->text($p . 'available.arch')) ?></dt><dd><?= $e(implode(', ', $release->architectures)) ?></dd>
                <dt>SHA-256</dt><dd class="mono"><?= $e($release->sha256) ?></dd>
            </dl>
            <a class="btn" href="<?= $e($release->downloadUrl) ?>"><?= $icon('download') ?><?= $e(sprintf($t->text($p . 'available.button'), $release->version)) ?></a>
<?php else: ?>
            <div class="state">
                <span class="tile"><?= $icon('clock') ?></span>
                <div><span class="badge badge-dev"><span class="dot"></span><?= $e($t->text('status_badge')) ?></span><h2 id="dl-title" class="mt-s"><?= $e($t->text($p . 'unavailable.title')) ?></h2></div>
            </div>
            <p class="muted"><?= $e($t->text($p . 'unavailable.text')) ?></p>
            <div class="actions">
                <a class="btn" href="<?= $e($contactUrl) ?>"><?= $e($t->text($p . 'unavailable.button')) ?><?= $icon('arrow') ?></a>
                <a class="btn btn-ghost" href="<?= $e($url('how-it-works')) ?>"><?= $e($t->text('nav.how-it-works')) ?></a>
            </div>
<?php endif; ?>
<?php if ($preview !== null): ?>
            <p class="small mt"><?= $icon('info') ?><?= $e(sprintf($t->text($p . 'preview'), $preview->version)) ?></p>
<?php endif; ?>
        </div>
        <aside class="card">
            <h3><?= $e($t->text($p . 'requirements.title')) ?></h3>
            <ul class="req-list">
<?php foreach ($t->get($p . 'requirements.items') as $item): ?>
                <li><?= $icon('check') ?><span><strong><?= $e($item['title']) ?></strong><br><span class="small"><?= $e($item['text']) ?></span></span></li>
<?php endforeach; ?>
            </ul>
        </aside>
    </div>
</section>

<section class="section section-white" aria-labelledby="roadmap-title">
    <div class="container">
        <div class="section-head">
            <span class="eyebrow"><?= $e($t->text($p . 'roadmap.eyebrow')) ?></span>
            <h2 id="roadmap-title"><?= $e($t->text($p . 'roadmap.title')) ?></h2>
            <p class="lead"><?= $e($t->text($p . 'roadmap.lead')) ?></p>
        </div>
        <ol class="roadmap">
<?php foreach ($t->get($p . 'roadmap.stages') as $i => $stage): ?>
            <li<?= $i + 1 === $current ? ' class="now"' : '' ?>>
                <span class="n"><?= $e(sprintf($t->text($p . 'roadmap.stage'), $i + 1)) ?></span>
<?php if ($i + 1 === $current): ?>
                <span class="badge badge-teal now-flag"><?= $e($t->text($p . 'roadmap.now')) ?></span>
<?php endif; ?>
                <h3><?= $e($stage['title']) ?></h3>
                <p><?= $e($stage['text']) ?></p>
            </li>
<?php endforeach; ?>
        </ol>
    </div>
</section>

<section class="section" aria-labelledby="verify-title">
    <div class="container split">
        <div>
            <span class="eyebrow"><?= $e($t->text($p . 'verify.eyebrow')) ?></span>
            <h2 id="verify-title"><?= $e($t->text($p . 'verify.title')) ?></h2>
            <p class="muted"><?= $e($t->text($p . 'verify.text')) ?></p>
            <pre class="cmd"><span class="c"># PowerShell</span>
Get-FileHash .\ShivaAssistSetup.exe -Algorithm SHA256
Get-AuthenticodeSignature .\ShivaAssistSetup.exe</pre>
        </div>
        <div class="card">
            <span class="tile tile-navy"><?= $icon('code') ?></span>
            <h3><?= $e($t->text($p . 'api.title')) ?></h3>
            <p><?= $e($t->text($p . 'api.text')) ?></p>
            <pre class="cmd">GET /api/v1/releases/latest?channel=stable
GET /api/v1/health</pre>
        </div>
    </div>
</section>
