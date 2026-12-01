<?php

declare(strict_types=1);

namespace ScBms\Mail;

use ScBms\Models\Company;

/** The invoice as an HTML e-mail, with every field a Dutch invoice must show. */
final class InvoiceEmailRenderer
{
    /** @param array<string, mixed> $invoice header with 'lines', as IInvoiceRepository::findDetail returns it */
    public function render(Company $seller, array $invoice): string
    {
        return '<div style="font-family:Arial,sans-serif;font-size:14px;color:#1d2320;max-width:640px">'
            . $this->header($seller, $invoice) . $this->linesTable($invoice) . $this->footer($seller, $invoice) . '</div>';
    }

    private function header(Company $seller, array $invoice): string
    {
        $title = (int) $invoice['total_cents'] < 0 ? 'Creditnota' : 'Factuur';
        return sprintf(
            '<h2 style="margin:0">%s %s</h2><p>%s<br>%s<br>KVK %s · Btw %s</p><p><strong>%s</strong><br>%s%s</p><p>Factuurdatum: %s · Leverdatum: %s</p>',
            $title, $this->e($invoice['invoice_number']), $this->e($seller->name), $this->e($seller->address),
            $this->e($seller->kvkNumber), $this->e($seller->vatNumber), $this->e($invoice['customer_name']),
            $this->e($invoice['customer_address']), $invoice['customer_vat_number'] ? '<br>Btw ' . $this->e($invoice['customer_vat_number']) : '',
            $this->date($invoice['invoice_date']), $this->date($invoice['supply_date']),
        );
    }

    private function linesTable(array $invoice): string
    {
        $rows = '';
        $vat = 0;
        foreach ($invoice['lines'] as $l) {
            $rows .= sprintf('<tr><td>%s</td><td align="right">%s</td></tr>', $this->e($l['description']), $this->money((int) $l['net_cents']));
            $vat += (int) $l['vat_cents'];
        }
        $rows .= sprintf('<tr><td>Btw</td><td align="right">%s</td></tr>', $this->money($vat));
        $rows .= sprintf('<tr><td><strong>Totaal</strong></td><td align="right"><strong>%s</strong></td></tr>', $this->money((int) $invoice['total_cents']));
        return '<table width="100%" cellpadding="6" style="border-collapse:collapse;border-top:1px solid #ccc">' . $rows . '</table>';
    }

    private function footer(Company $seller, array $invoice): string
    {
        $notes = $invoice['notes'] !== '' ? '<p>' . nl2br($this->e($invoice['notes'])) . '</p>' : '';
        if ((int) $invoice['total_cents'] <= 0) {
            return $notes;
        }
        $iban = $seller->iban !== '' ? ' op ' . $this->e($seller->iban) . ' t.n.v. ' . $this->e($seller->name) : '';
        return $notes . sprintf('<p>Graag het bedrag vóór %s overmaken%s, onder vermelding van %s.</p>',
            $this->date($invoice['due_date']), $iban, $this->e($invoice['invoice_number']));
    }

    private function money(int $cents): string
    {
        return '€ ' . number_format($cents / 100, 2, ',', '.');
    }

    private function date(mixed $iso): string
    {
        return date('d-m-Y', (int) strtotime((string) $iso));
    }

    private function e(mixed $text): string
    {
        return htmlspecialchars((string) $text, ENT_QUOTES, 'UTF-8');
    }
}
