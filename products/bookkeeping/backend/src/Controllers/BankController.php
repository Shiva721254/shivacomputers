<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Repositories\Interfaces\IBankTransactionRepository;
use DateTimeImmutable;
use ScBms\Services\BankAnalyticsService;
use ScBms\Services\BankInsightService;
use ScBms\Services\BankLineService;
use ScBms\Services\BankService;

final class BankController
{
    public function __construct(
        private readonly BankService $service,
        private readonly BankLineService $lines,
        private readonly IBankTransactionRepository $transactions,
        private readonly BankAnalyticsService $analytics,
        private readonly BankInsightService $insights,
    ) {
    }

    public function index(Request $request): Response
    {
        return Response::json(['transactions' => $this->transactions->listForCompany($request->routeInt('companyId'))]);
    }

    /** Query: ?from=YYYY-MM-DD&to=YYYY-MM-DD (both optional). */
    public function analytics(Request $request): Response
    {
        $from = (string) ($request->query['from'] ?? '');
        $to = (string) ($request->query['to'] ?? '');
        return Response::json($this->analytics->spending($request->routeInt('companyId'), $from, $to));
    }

    /** Body: {"payeeKey": "strato ag", "category": "software_hosting"} */
    public function setCategory(Request $request): Response
    {
        $key = is_string($request->body['payeeKey'] ?? null) ? $request->body['payeeKey'] : '';
        $category = is_string($request->body['category'] ?? null) ? $request->body['category'] : '';
        $this->analytics->setCategory($request->routeInt('companyId'), $request->userId(), $key, $category);
        return Response::json(['ok' => true]);
    }

    public function alerts(Request $request): Response
    {
        return Response::json(['alerts' => $this->insights->alerts($request->routeInt('companyId'), new DateTimeImmutable('today'))]);
    }

    /** Body: {"key": "<alert key>"} */
    public function dismissAlert(Request $request): Response
    {
        $key = is_string($request->body['key'] ?? null) ? $request->body['key'] : '';
        $this->insights->dismissAlert($request->routeInt('companyId'), $request->userId(), $key);
        return Response::json(['ok' => true]);
    }

    public function forecast(Request $request): Response
    {
        return Response::json($this->insights->forecast($request->routeInt('companyId'), new DateTimeImmutable('today')));
    }

    /** Body: {"xml": "<the CAMT.053 file contents>"} */
    public function import(Request $request): Response
    {
        $xml = is_string($request->body['xml'] ?? null) ? $request->body['xml'] : '';
        return Response::json($this->service->import($request->routeInt('companyId'), $request->userId(), $xml), 201);
    }

    public function bookExpense(Request $request): Response
    {
        $this->lines->bookExpense($request->routeInt('companyId'), $request->userId(), $request->routeInt('lineId'), $request->body);
        return Response::json(['ok' => true]);
    }

    public function matchInvoice(Request $request): Response
    {
        $invoiceId = (int) ($request->body['invoiceId'] ?? 0);
        $this->lines->matchInvoice($request->routeInt('companyId'), $request->userId(), $request->routeInt('lineId'), $invoiceId);
        return Response::json(['ok' => true]);
    }

    public function ignore(Request $request): Response
    {
        $this->lines->ignore($request->routeInt('companyId'), $request->routeInt('lineId'));
        return Response::json(['ok' => true]);
    }
}
