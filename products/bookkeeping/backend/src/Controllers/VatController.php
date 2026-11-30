<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use DateTimeImmutable;
use ScBms\Framework\Input;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\VatService;

final class VatController
{
    public function __construct(private readonly VatService $vat)
    {
    }

    public function show(Request $request): Response
    {
        $in = new Input($request->query);
        $date = $in->date('date', new DateTimeImmutable('today'));
        $in->throwIfInvalid();
        return Response::json($this->vat->prepare($request->routeInt('companyId'), $date));
    }

    public function markFiled(Request $request): Response
    {
        $in = new Input($request->body);
        $date = $in->date('date');
        $in->throwIfInvalid();
        $period = $this->vat->markFiled($request->routeInt('companyId'), $request->userId(), $date);
        return Response::json(['locked' => $period->label()]);
    }
}
