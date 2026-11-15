<?php
/** @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var callable $url @var string $template @var string $contactUrl */
$k = 'errors.' . $template . '.';
?>
<section class="error-page">
    <div class="container narrow">
        <div class="code" aria-hidden="true"><?= $e($template) ?></div>
        <h1><?= $e($t->text($k . 'heading')) ?></h1>
        <p class="muted"><?= $e($t->text($k . 'text')) ?></p>
        <div class="actions">
            <a class="btn" href="<?= $e($url()) ?>"><?= $icon('home') ?><?= $e($t->text('errors.home')) ?></a>
            <a class="btn btn-ghost" href="<?= $e($contactUrl) ?>"><?= $e($t->text('nav.contact')) ?></a>
        </div>
    </div>
</section>
