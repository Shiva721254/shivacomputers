<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\HttpException;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Services\InvoiceService;

final class InvoiceController
{
    public function __construct(
        private readonly InvoiceService $service,
        private readonly IInvoiceRepository $invoices,
        private readonly ICompanyRepository $companies,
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
        $seller = ['name' => $company->name, 'address' => $company->address, 'kvkNumber' => $company->kvkNumber, 'vatNumber' => $company->vatNumber];
        return Response::json(['invoice' => $invoice, 'seller' => $seller]);
    }

    public function issue(Request $request): Response
    {
        return Response::json($this->service->issue($request->routeInt('companyId'), $request->userId(), $request->body), 201);
    }
}
