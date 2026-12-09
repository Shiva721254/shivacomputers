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
        $xpath = new DOMXPath($this->load($xml));
        $transactions = [];
        foreach ($xpath->query('//*[local-name()="Ntry"]') ?: [] as $entry) {
            $transactions[] = $this->transaction($xpath, $entry);
        }
        if ($transactions === []) {
            throw new CamtWithoutEntriesException('The file holds no bank statement lines.');
        }
        return $transactions;
    }

    /**
     * The newest closing balance (CLBD) in the file: what the bank account held at the end of the statement.
     *
     * @return array{date: DateTimeImmutable, amount: Money}|null null when the bank did not include one
     */
    public function closingBalance(string $xml): ?array
    {
        $xpath = new DOMXPath($this->load($xml));
        $newest = null;
        foreach ($xpath->query('//*[local-name()="Bal"][.//*[local-name()="Cd"]="CLBD"]') ?: [] as $balance) {
            $candidate = $this->balance($xpath, $balance);
            if ($newest === null || $candidate['date'] >= $newest['date']) {
                $newest = $candidate;
            }
        }
        return $newest;
    }

    /** @return array{date: DateTimeImmutable, amount: Money} */
    private function balance(DOMXPath $x, DOMElement $e): array
    {
        $amount = Money::fromString($this->value($x, $e, self::path('Amt')));
        $isDebit = $this->value($x, $e, self::path('CdtDbtInd')) === 'DBIT';
        return [
            'date' => new DateTimeImmutable(substr($this->value($x, $e, self::path('Dt', '*')), 0, 10)),
            'amount' => $isDebit ? $amount->negate() : $amount,
        ];
    }

    private function load(string $xml): DOMDocument
    {
        $doc = new DOMDocument();
        if (trim($xml) === '' || !@$doc->loadXML(self::asUtf8Declaration($xml), LIBXML_NONET)) {
            throw new InvalidArgumentException('This is not a valid CAMT.053 file.');
        }
        return $doc;
    }

    /**
     * The browser already turned the file into UTF-8 text; a bank file that still says
     * encoding="ISO-8859-1" would otherwise make names like "Café" come out garbled.
     */
    private static function asUtf8Declaration(string $xml): string
    {
        if (!mb_check_encoding($xml, 'UTF-8')) {
            return $xml;
        }
        return (string) preg_replace('/^(\s*<\?xml[^>]*encoding=)(["\'])[^"\']*\2/i', '$1"UTF-8"', $xml, 1);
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
