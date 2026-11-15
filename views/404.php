<?php
/**
 * @var \ShivaRescue\Translator $t
 * @var callable $e
 * @var string $lang
 */
?>
<section class="section not-found">
    <div class="container">
        <p class="eyebrow">404</p>
        <h1><?= $e($t->text('not_found.title')) ?></h1>
        <p class="lead"><?= $e($t->text('not_found.text')) ?></p>
        <p><a class="btn" href="/<?= $e($lang) ?>"><?= $e($t->text('not_found.back')) ?></a></p>
    </div>
</section>
