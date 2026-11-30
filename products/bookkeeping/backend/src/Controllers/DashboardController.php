<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use DateTimeImmutable;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\DashboardService;

final class DashboardController
{
    public function __construct(private readonly DashboardService $dashboard)
    {
    }

    public function show(Request $request): Response
    {
        return Response::json($this->dashboard->summary($request->routeInt('companyId'), new DateTimeImmutable('today')));
    }
}
