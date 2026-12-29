<?php
/**
 * @var App\ViewModels\PageViewModel $page
 * @var App\Framework\PageTranslator $t
 * @var string $overviewUrl
 */
?>
<section class="page-heading page-heading--support">
    <div class="wrap">
        <p class="division-label"><a href="<?= e($overviewUrl) ?>"><?= e($t->text('division.support')) ?></a></p>
        <h1><?= e($t->text('support.repair.title')) ?></h1>
        <p class="lead"><?= e($t->text('support.repair.lead')) ?></p>
        <div class="actions">
            <a class="button button--support" href="<?= e($page->shivaNav['assistDownloadUrl']) ?>" rel="noopener"><?= e($t->text('cta.download_assist')) ?></a>
        </div>
    </div>
</section>

<section class="section section--white">
    <div class="wrap">
        <h2 id="pricing" class="section-heading"><?= e($t->text('support.repair.pricing_heading')) ?></h2>
        <p class="section-intro"><?= e($t->text('support.repair.pricing_intro')) ?></p>
        <div class="table-scroll" tabindex="0" role="region" aria-labelledby="pricing">
            <table class="os-table">
                <thead>
                    <tr>
                        <th scope="col"><?= e($t->text('support.repair.pricing_col_service')) ?></th>
                        <th scope="col"><?= e($t->text('support.repair.pricing_col_price')) ?></th>
                        <th scope="col"><?= e($t->text('support.repair.pricing_col_details')) ?></th>
                    </tr>
                </thead>
                <tbody>
<?php foreach ($t->items('support.repair.pricing') as $row): ?>
                    <tr>
                        <th scope="row"><?= e($row['service']) ?></th>
                        <td><strong><?= e($row['price']) ?></strong></td>
                        <td><?= e($row['details']) ?></td>
                    </tr>
<?php endforeach; ?>
                </tbody>
            </table>
        </div>
        <h2 id="maintenance" class="section-heading"><?= e($t->text('home.service.maintenance.title')) ?></h2>
        <p><?= e($t->text('home.service.maintenance.text')) ?></p>
        <h2 class="section-heading"><?= e($t->text('support.repair.steps_heading')) ?></h2>
        <ol class="steps steps--support">
<?php foreach ($t->items('support.repair.steps') as $step): ?>
            <li><h3><?= e($step['title']) ?></h3><p><?= e($step['text']) ?></p></li>
<?php endforeach; ?>
        </ol>
        <p class="note"><?= e($t->text('support.repair.warning')) ?></p>
        <p class="more-link"><a class="text-link" href="<?= e($overviewUrl) ?>"><?= e($t->text('division.support_back')) ?></a></p>
    </div>
</section>

<?= $this->partial('Partials/cta', compact('page', 't')) ?>
