<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Repositories\Interfaces\IInvoiceRepository;
use ScBms\Services\InvoiceService;

final class InvoiceController
{
    public function __construct(private readonly InvoiceService $service, private readonly IInvoiceRepository $invoices)
    {
    }

    public function index(Request $request): Response
    {
        return Response::json(['invoices' => $this->invoices->listForCompany($request->routeInt('companyId'))]);
    }

    public function issue(Request $request): Response
    {
        return Response::json($this->service->issue($request->routeInt('companyId'), $request->userId(), $request->body), 201);
    }
}
