<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\DocumentService;

final class DocumentController
{
    public function __construct(private readonly DocumentService $documents)
    {
    }

    /** Body: {"name": "bon.jpg", "data": "<base64>"} */
    public function attachToPurchase(Request $request): Response
    {
        $name = is_string($request->body['name'] ?? null) ? $request->body['name'] : 'receipt';
        $data = is_string($request->body['data'] ?? null) ? $request->body['data'] : '';
        $id = $this->documents->attachReceipt($request->routeInt('companyId'), $request->userId(), $request->routeInt('purchaseId'), $name, $data);
        return Response::json(['id' => $id], 201);
    }

    public function show(Request $request): Response
    {
        $file = $this->documents->download($request->routeInt('companyId'), $request->routeInt('documentId'));
        return Response::file($file['bytes'], $file['mime'], $file['name']);
    }
}
