<?php
/**
 * "Talk to a technician" band, shown at the end of most pages.
 * @var \ShivaAssist\I18n\Translator $t @var callable $e @var callable $icon @var string $contactUrl @var ?string $phone
 */
?>
<section class="section-tight" aria-labelledby="cta-title">
    <div class="container">
        <div class="cta">
            <div>
                <h2 id="cta-title"><?= $e($t->text('cta.title')) ?></h2>
                <p><?= $e($t->text('cta.text')) ?></p>
            </div>
            <div class="actions">
                <a class="btn btn-light" href="<?= $e($contactUrl) ?>"><?= $e($t->text('cta.button')) ?><?= $icon('arrow') ?></a>
<?php if ($phone !== null): ?>
                <a class="btn btn-glass" href="tel:<?= $e($phone) ?>"><?= $icon('phone') ?><?= $e($t->text('cta.call')) ?></a>
<?php endif; ?>
            </div>
        </div>
    </div>
</section>
