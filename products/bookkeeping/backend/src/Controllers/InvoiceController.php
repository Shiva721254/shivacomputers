<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\HttpException;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Services\CreditNoteService;
use ScBms\Services\InvoiceMailService;
use ScBms\Services\InvoiceService;

final class InvoiceController
{
    public function __construct(
        private readonly InvoiceService $service,
        private readonly IInvoiceRepository $invoices,
        private readonly ICompanyRepository $companies,
        private readonly CreditNoteService $creditNotes,
        private readonly InvoiceMailService $mail,
    )
    {
    }

    public function index(Request $request): Response
    {
        return Response::json(['invoices' => $this->invoices->listForCompany($request->routeInt('companyId'))]);
    }

    /** One invoice with lines plus the company's own details, for the printable view. */
    public function show(Request $request): Response
    {
        $companyId = $request->routeInt('companyId');
        $invoice = $this->invoices->findDetail($companyId, $request->routeInt('invoiceId'));
        if ($invoice === null) {
            throw new HttpException(404, 'not_found', 'Invoice not found.');
        }
        $company = $this->companies->findById($companyId);
        $seller = ['name' => $company->name, 'address' => $company->address, 'kvkNumber' => $company->kvkNumber, 'vatNumber' => $company->vatNumber, 'iban' => $company->iban];
        return Response::json(['invoice' => $invoice, 'seller' => $seller]);
    }

    public function issue(Request $request): Response
    {
        return Response::json($this->service->issue($request->routeInt('companyId'), $request->userId(), $request->body), 201);
    }

    /** Full credit note for one invoice, dated today. */
    public function credit(Request $request): Response
    {
        $result = $this->creditNotes->credit($request->routeInt('companyId'), $request->userId(), $request->routeInt('invoiceId'), new \DateTimeImmutable('today'));
        return Response::json($result, 201);
    }

    /** Body: {"to": "optional other address"}; default is the customer's e-mail. */
    public function send(Request $request): Response
    {
        $to = is_string($request->body['to'] ?? null) ? trim($request->body['to']) : '';
        $this->mail->send($request->routeInt('companyId'), $request->userId(), $request->routeInt('invoiceId'), $to);
        return Response::json(['ok' => true]);
    }
}
