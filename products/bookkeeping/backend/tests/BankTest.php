<?php

declare(strict_types=1);

namespace ScBms\Tests;

use DateTimeImmutable;
use InvalidArgumentException;
use PHPUnit\Framework\TestCase;
use ScBms\Bank\BankTransaction;
use ScBms\Bank\Camt053Parser;
use ScBms\Bank\CamtWithoutEntriesException;
use ScBms\Bank\GrossAmountSplitter;
use ScBms\Bank\PaymentMatcher;
use ScBms\Domain\Money;
use ScBms\Vat\VatCode;

final class BankTest extends TestCase
{
    public function testParsesCreditsAndDebits(): void
    {
        $txs = (new Camt053Parser())->parse((string) file_get_contents(__DIR__ . '/fixtures/camt053-sample.xml'));
        self::assertCount(2, $txs);
        self::assertSame(12100, $txs[0]->amount->cents);
        self::assertSame('Test Klant BV', $txs[0]->counterparty);
        self::assertSame('NL91ABNA0417164300', $txs[0]->iban);
        self::assertSame('REF-0001', $txs[0]->externalId);
        self::assertSame(-5000, $txs[1]->amount->cents);
        self::assertSame('STRATO AG', $txs[1]->counterparty);
        self::assertSame('2027-02-21', $txs[1]->bookingDate->format('Y-m-d'));
    }

    public function testRejectsNonXml(): void
    {
        $this->expectException(InvalidArgumentException::class);
        (new Camt053Parser())->parse('not xml');
    }

    public function testRejectsXmlWithoutStatementLines(): void
    {
        $this->expectException(CamtWithoutEntriesException::class);
        (new Camt053Parser())->parse('<?xml version="1.0"?><Document><BkToCstmrStmt/></Document>');
    }

    public function testReadsLatin1DeclaredFileThatTheBrowserTurnedIntoUtf8(): void
    {
        $xml = str_replace(['encoding="UTF-8"', 'Test Klant BV'], ['encoding="ISO-8859-1"', 'Café Müller'],
            (string) file_get_contents(__DIR__ . '/fixtures/camt053-sample.xml'));
        self::assertSame('Café Müller', (new Camt053Parser())->parse($xml)[0]->counterparty);
    }

    public function testMatchNeedsExactAmountAndInvoiceNumber(): void
    {
        $open = [['id' => 7, 'invoice_number' => '2027-0001', 'total_cents' => 12100]];
        $matcher = new PaymentMatcher();
        self::assertSame(7, $matcher->match($this->tx(12100, 'betaling 2027-0001'), $open)['id'] ?? null);
        self::assertNull($matcher->match($this->tx(12000, 'betaling 2027-0001'), $open));
        self::assertNull($matcher->match($this->tx(12100, 'betaling'), $open));
        self::assertNull($matcher->match($this->tx(-12100, '2027-0001'), $open));
    }

    public function testGrossSplitAddsUpExactly(): void
    {
        $splitter = new GrossAmountSplitter();
        foreach ([5000, 121, 1, 99999, 12100] as $gross) {
            $net = $splitter->net(Money::cents($gross), VatCode::PurchaseHigh);
            self::assertSame($gross, $net->cents + $net->percentage(2100)->cents);
        }
        self::assertSame(4132, $splitter->net(Money::cents(5000), VatCode::PurchaseHigh)->cents);
        self::assertSame(5000, $splitter->net(Money::cents(5000), VatCode::PurchaseNoVat)->cents);
    }

    private function tx(int $cents, string $description): BankTransaction
    {
        return new BankTransaction('x', new DateTimeImmutable('2027-02-20'), Money::cents($cents), '', '', $description);
    }
}
