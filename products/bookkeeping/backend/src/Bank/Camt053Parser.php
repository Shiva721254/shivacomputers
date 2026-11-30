<?php

declare(strict_types=1);

namespace ScBms\Bank;

use DateTimeImmutable;
use DOMDocument;
use DOMElement;
use DOMXPath;
use InvalidArgumentException;
use ScBms\Domain\Money;

/**
 * Reads a CAMT.053 bank statement (the XML export every Dutch bank offers).
 * Works on element names only, so every camt.053 version is accepted.
 */
final class Camt053Parser
{
    /** @return list<BankTransaction> */
    public function parse(string $xml): array
    {
        $doc = new DOMDocument();
        if (trim($xml) === '' || !@$doc->loadXML($xml, LIBXML_NONET)) {
            throw new InvalidArgumentException('This is not a valid CAMT.053 file.');
        }
        $xpath = new DOMXPath($doc);
        $transactions = [];
        foreach ($xpath->query('//*[local-name()="Ntry"]') ?: [] as $entry) {
            $transactions[] = $this->transaction($xpath, $entry);
        }
        return $transactions;
    }

    private function transaction(DOMXPath $x, DOMElement $e): BankTransaction
    {
        $amount = Money::fromString($this->value($x, $e, self::path('Amt')));
        $isDebit = $this->value($x, $e, self::path('CdtDbtInd')) === 'DBIT';
        $party = $isDebit ? 'Cdtr' : 'Dbtr';
        return new BankTransaction(
            $this->externalId($x, $e),
            new DateTimeImmutable(substr($this->value($x, $e, self::path('BookgDt', '*')), 0, 10)),
            $isDebit ? $amount->negate() : $amount,
            $this->value($x, $e, './/' . self::path($party, 'Nm')),
            $this->value($x, $e, './/' . self::path("{$party}Acct") . '//' . self::path('IBAN')),
            $this->value($x, $e, './/' . self::path('Ustrd')) ?: $this->value($x, $e, self::path('AddtlNtryInf')),
        );
    }

    /** The bank's own reference, or a fingerprint of the entry when the bank gives none. */
    private function externalId(DOMXPath $x, DOMElement $e): string
    {
        $reference = $this->value($x, $e, './/' . self::path('AcctSvcrRef'));
        return $reference !== '' ? substr($reference, 0, 64) : hash('sha256', (string) $e->ownerDocument?->saveXML($e));
    }

    private function value(DOMXPath $x, DOMElement $e, string $query): string
    {
        $node = $x->query($query, $e)?->item(0);
        return $node === null ? '' : trim($node->textContent);
    }

    /** XPath for nested element names, ignoring the camt namespace version ("*" = any child). */
    private static function path(string ...$names): string
    {
        return implode('/', array_map(static fn (string $n): string => $n === '*' ? '*' : "*[local-name()=\"{$n}\"]", $names));
    }
}
