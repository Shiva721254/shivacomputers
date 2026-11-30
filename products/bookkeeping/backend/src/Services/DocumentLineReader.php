<?php

declare(strict_types=1);

namespace ScBms\Services;

use ScBms\Domain\ChartOfAccounts as C;
use ScBms\Framework\Input;
use ScBms\Posting\DocumentLine;
use ScBms\Vat\VatCode;

/** Reads invoice or receipt lines from request data, with smart default accounts. */
final class DocumentLineReader
{
    /** @return list<DocumentLine> */
    public function read(Input $in, bool $sale): array
    {
        $lines = [];
        foreach ($in->list('lines') as $n => $row) {
            $child = $in->child(is_array($row) ? $row : [], "lines.{$n}.");
            $lines[] = $this->readLine($child, $sale);
            $in->absorb($child);
        }
        if ($lines === []) {
            $in->addError('lines', 'required');
        }
        return $lines;
    }

    private function readLine(Input $in, bool $sale): DocumentLine
    {
        $code = VatCode::tryFrom($in->text('vatCode'));
        if ($code === null || $code->isSale() !== $sale) {
            $in->addError('vatCode', 'invalid_choice');
            $code = $sale ? VatCode::SalesHigh : VatCode::PurchaseHigh;
        }
        $account = $in->text('accountCode', false, 10) ?: $this->defaultAccount($code);
        return new DocumentLine($in->text('description'), $in->money('amount'), $code, $account);
    }

    private function defaultAccount(VatCode $code): string
    {
        return match (true) {
            in_array($code, [VatCode::SalesEuServices, VatCode::SalesEuGoods], true) => '8010',
            $code->isSale() => C::REVENUE_DEFAULT,
            default => C::EXPENSE_DEFAULT,
        };
    }
}
