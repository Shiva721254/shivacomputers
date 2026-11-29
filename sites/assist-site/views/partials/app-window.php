<?php
/**
 * Illustrative dashboard of the desktop application. All values are fictitious.
 * @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon
 */
$cats = [
    ['hardware', 'bar-c', 40, 2], ['windows', 'bar-w', 100, 5],
    ['drivers', 'bar-w', 60, 3], ['security', 'bar-c', 40, 2],
    ['network', 'bar-i', 20, 1], ['performance', 'bar-w', 80, 4],
    ['apps', 'bar-i', 20, 1], ['boot', 'bar-ok', 100, 0],
];
?>
<figure class="app" aria-label="<?= $e($t->text('app.aria')) ?>">
    <div class="app-bar">
        <span class="app-dots" aria-hidden="true"><i></i><i></i><i></i></span>
        <span class="app-title"><b aria-hidden="true">SA</b>Shiva Assist</span>
        <span class="app-status"><?= $icon('check') ?><?= $e($t->text('app.status')) ?></span>
    </div>
    <div class="app-body">
        <div class="kpis">
            <div class="kpi"><strong>18</strong><span><?= $e($t->text('app.total')) ?></span></div>
            <div class="kpi c"><strong>3</strong><span><?= $e($t->text('severity.critical')) ?></span></div>
            <div class="kpi w"><strong>10</strong><span><?= $e($t->text('app.warnings')) ?></span></div>
            <div class="kpi i"><strong>5</strong><span><?= $e($t->text('severity.information')) ?></span></div>
        </div>
        <div class="cats">
<?php foreach ($cats as [$key, $class, $width, $count]): ?>
            <div class="cat"><span><?= $e($t->text('app.cat.' . $key)) ?></span><span class="bar"><i class="<?= $class ?> w<?= (int) $width ?>"></i></span><b><?= (int) $count ?></b></div>
<?php endforeach; ?>
        </div>
        <div class="app-finding">
            <span class="ico"><?= $icon('alert') ?></span>
            <span><strong><?= $e($t->text('app.finding')) ?></strong><small><?= $e($t->text('app.finding_meta')) ?></small></span>
            <span class="go"><?= $e($t->text('app.view')) ?></span>
        </div>
    </div>
</figure>
