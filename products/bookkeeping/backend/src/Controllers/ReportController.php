<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use DateTimeImmutable;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\ReportService;

final class ReportController
{
    public function __construct(private readonly ReportService $reports)
    {
    }

    public function profitAndLoss(Request $request): Response
    {
        return Response::json($this->reports->profitAndLoss($request->routeInt('companyId'), $this->year($request)));
    }

    public function balanceSheet(Request $request): Response
    {
        $date = DateTimeImmutable::createFromFormat('!Y-m-d', (string) ($request->query['date'] ?? '')) ?: new DateTimeImmutable('today');
        return Response::json($this->reports->balanceSheet($request->routeInt('companyId'), $date));
    }

    public function journal(Request $request): Response
    {
        return Response::json(['lines' => $this->reports->journal($request->routeInt('companyId'), $this->year($request))]);
    }

    public function incomeTax(Request $request): Response
    {
        $hours = isset($request->query['hours']) && $request->query['hours'] !== '' ? max(0, (int) $request->query['hours']) : null;
        $starter = ($request->query['starter'] ?? '0') === '1';
        return Response::json($this->reports->incomeTax($request->routeInt('companyId'), $this->year($request), $hours, $starter));
    }

    private function year(Request $request): int
    {
        $year = (int) ($request->query['year'] ?? date('Y'));
        return $year >= 2000 && $year <= 2100 ? $year : (int) date('Y');
    }
}
