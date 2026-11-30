<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Repositories\Interfaces\IPurchaseRepository;
use ScBms\Services\PurchaseService;

final class PurchaseController
{
    public function __construct(private readonly PurchaseService $service, private readonly IPurchaseRepository $purchases)
    {
    }

    public function index(Request $request): Response
    {
        return Response::json(['purchases' => $this->purchases->listForCompany($request->routeInt('companyId'))]);
    }

    public function book(Request $request): Response
    {
        return Response::json($this->service->book($request->routeInt('companyId'), $request->userId(), $request->body), 201);
    }
}
