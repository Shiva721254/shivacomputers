<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Repositories\Interfaces\IBankTransactionRepository;
use ScBms\Services\BankService;

final class BankController
{
    public function __construct(private readonly BankService $service, private readonly IBankTransactionRepository $transactions)
    {
    }

    public function index(Request $request): Response
    {
        return Response::json(['transactions' => $this->transactions->listForCompany($request->routeInt('companyId'))]);
    }

    /** Body: {"xml": "<the CAMT.053 file contents>"} */
    public function import(Request $request): Response
    {
        $xml = is_string($request->body['xml'] ?? null) ? $request->body['xml'] : '';
        return Response::json($this->service->import($request->routeInt('companyId'), $request->userId(), $xml), 201);
    }
}
