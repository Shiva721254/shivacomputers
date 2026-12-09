<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\OpeningInvoiceService;

final class OpeningInvoiceController
{
    public function __construct(private readonly OpeningInvoiceService $openingInvoices)
    {
    }

    public function index(Request $request): Response
    {
        return Response::json(['invoices' => $this->openingInvoices->list($request->routeInt('companyId'))]);
    }

    /** Body: {"contactId": 3, "number": "2026-0042", "invoiceDate": "2026-12-15", "dueDate": "2026-12-29", "amount": "121,00"} */
    public function add(Request $request): Response
    {
        return Response::json($this->openingInvoices->add($request->routeInt('companyId'), $request->userId(), $request->body), 201);
    }
}
