<?php

declare(strict_types=1);

namespace ScBms\Services;

use DomainException;
use ScBms\Framework\HttpException;
use ScBms\Mail\IMailer;
use ScBms\Mail\InvoiceEmailRenderer;
use ScBms\Mail\OutgoingMail;
use ScBms\Repositories\Interfaces\IAuditLogRepository;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;

/** E-mails an invoice to the customer, with a copy to the owner. */
final class InvoiceMailService
{
    public function __construct(
        private readonly ICompanyRepository $companies,
        private readonly IInvoiceRepository $invoices,
        private readonly IAuditLogRepository $audit,
        private readonly IMailer $mailer,
        private readonly string $fromAddress,
    ) {
    }

    public function send(int $companyId, int $userId, int $invoiceId, string $to): void
    {
        $invoice = $this->invoices->findDetail($companyId, $invoiceId) ?? throw new HttpException(404, 'not_found', 'Invoice not found.');
        $to = $to !== '' ? $to : (string) ($invoice['customer_email'] ?? '');
        if (!filter_var($to, FILTER_VALIDATE_EMAIL)) {
            throw new DomainException('This customer has no valid e-mail address.');
        }
        if (!$this->mailer->send($this->mail($companyId, $invoice, $to))) {
            throw new DomainException('The mail server did not accept the message. Try again later.');
        }
        $this->invoices->markSent($companyId, $invoiceId);
        $this->audit->record($companyId, $userId, 'invoice.sent', 'invoice', (string) $invoiceId, ['to' => $to]);
    }

    /** @param array<string, mixed> $invoice */
    private function mail(int $companyId, array $invoice, string $to): OutgoingMail
    {
        $company = $this->companies->findById($companyId);
        $kind = (int) $invoice['total_cents'] < 0 ? 'Creditnota' : 'Factuur';
        return new OutgoingMail(
            $to, "{$kind} {$invoice['invoice_number']} van {$company->name}", (new InvoiceEmailRenderer())->render($company, $invoice),
            $this->fromAddress, $company->name, $company->email ?: $this->fromAddress, $company->email,
        );
    }
}
