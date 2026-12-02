<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use DateTimeImmutable;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\WorkHoursService;

final class WorkHoursController
{
    public function __construct(private readonly WorkHoursService $hours)
    {
    }

    public function index(Request $request): Response
    {
        $year = (int) ($request->query['year'] ?? date('Y'));
        return Response::json($this->hours->overview($request->routeInt('companyId'), $year, new DateTimeImmutable('today')));
    }

    public function add(Request $request): Response
    {
        return Response::json(['id' => $this->hours->add($request->routeInt('companyId'), $request->body)], 201);
    }

    public function delete(Request $request): Response
    {
        $this->hours->delete($request->routeInt('companyId'), $request->routeInt('hourId'));
        return Response::json(['ok' => true]);
    }
}
