<?php
/**
 * Header block for inner pages. Expects $key (translation prefix, e.g. "pages.pricing").
 * @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $url @var string $key
 */
?>
<section class="page-hero">
    <div class="container">
        <nav aria-label="<?= $e($t->text('nav.breadcrumb')) ?>">
            <ol class="crumbs">
                <li><a href="<?= $e($url()) ?>">Shiva Assist</a></li>
                <li aria-current="page"><?= $e($t->text($key . '.crumb')) ?></li>
            </ol>
        </nav>
        <span class="eyebrow"><?= $e($t->text($key . '.eyebrow')) ?></span>
        <h1><?= $e($t->text($key . '.title')) ?></h1>
        <p class="lead"><?= $e($t->text($key . '.lead')) ?></p>
    </div>
</section>
