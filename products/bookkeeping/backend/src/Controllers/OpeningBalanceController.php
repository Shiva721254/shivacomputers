<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Domain\Money;
use ScBms\Framework\Input;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\OpeningBalanceService;

final class OpeningBalanceController
{
    public function __construct(private readonly OpeningBalanceService $openingBalance)
    {
    }

    public function show(Request $request): Response
    {
        return Response::json($this->openingBalance->show($request->routeInt('companyId')));
    }

    /** Body: {"lines": [{"accountCode": "1100", "amount": "2500,00"}, ...]}; accounts left out keep their amount. */
    public function save(Request $request): Response
    {
        $in = new Input($request->body);
        $amounts = $this->amounts($in);
        $in->throwIfInvalid();
        return Response::json($this->openingBalance->save($request->routeInt('companyId'), $request->userId(), $amounts));
    }

    /** @return array<string, Money> */
    private function amounts(Input $in): array
    {
        $amounts = [];
        foreach ($in->list('lines') as $i => $line) {
            $row = $in->child(is_array($line) ? $line : [], "lines.{$i}.");
            $amounts[$row->text('accountCode', true, 10)] = $row->money('amount');
            $in->absorb($row);
        }
        return $amounts;
    }
}
