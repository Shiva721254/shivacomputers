<?php

declare(strict_types=1);

namespace ScBms\Tests\Integration;

final class OpeningInvoiceApiTest extends ApiTestCase
{
    private int $company;
    private int $customer;

    protected function setUp(): void
    {
        parent::setUp();
        $this->createUser('owner@shivacomputers.nl');
        $this->loginWithNewTwoFactor('owner@shivacomputers.nl');
        $this->company = $this->createCompany('Shiva Computers');
        $this->customer = $this->createCustomer($this->company);
    }

    public function testOpeningInvoiceRaisesReceivablesInTheOpeningBalance(): void
    {
        $added = $this->add('2026-0042', '121,00');
        self::assertSame(201, $added->status);
        $opening = $this->call('GET', "/api/companies/{$this->company}/opening-balance")->body;
        self::assertSame(12100, array_column($opening['accounts'], 'amountCents', 'code')['1300']);
        self::assertSame(12100, $opening['equityCents']);
        $list = $this->call('GET', "/api/companies/{$this->company}/opening-balance/invoices")->body['invoices'];
        self::assertSame('2026-0042', $list[0]['invoice_number']);
        self::assertSame('Klant BV', $list[0]['customer']);
        self::assertSame(12100, $this->call('GET', "/api/companies/{$this->company}/dashboard")->body['receivableCents']);
    }

    public function testPaymentInTheNewYearIsMatchedToTheOpeningInvoice(): void
    {
        $this->add('2026-0042', '121,00');
        $xml = str_replace('2027-0001', '2026-0042', (string) file_get_contents(dirname(__DIR__) . '/fixtures/camt053-sample.xml'));
        $result = $this->call('POST', "/api/companies/{$this->company}/bank/import", ['xml' => $xml])->body;
        self::assertSame(1, $result['matched']);
        $dashboard = $this->call('GET', "/api/companies/{$this->company}/dashboard")->body;
        self::assertSame(0, $dashboard['receivableCents']);
        self::assertSame(0, $dashboard['vatToReserveCents']);
    }

    public function testSavingTheOpeningBalanceFormDoesNotCountItTwice(): void
    {
        $this->add('2026-0042', '121,00');
        $body = $this->call('PUT', "/api/companies/{$this->company}/opening-balance", ['lines' => [
            ['accountCode' => '1300', 'amount' => '121,00'], ['accountCode' => '1100', 'amount' => '1000'],
        ]])->body;
        self::assertSame(12100, array_column($body['accounts'], 'amountCents', 'code')['1300']);
        self::assertSame(112100, $body['equityCents']);
    }

    public function testInvalidOpeningInvoicesAreRefused(): void
    {
        $this->add('2026-0042', '121,00');
        $response = $this->call('POST', "/api/companies/{$this->company}/opening-balance/invoices", [
            'contactId' => 999, 'number' => '2026-0042', 'invoiceDate' => '2027-01-05', 'amount' => '-5',
        ]);
        self::assertSame(422, $response->status);
        self::assertEqualsCanonicalizing(['contactId', 'number', 'invoiceDate', 'amount'], array_keys($response->body['error']['details']));
    }

    private function add(string $number, string $amount): \ScBms\Framework\Response
    {
        return $this->call('POST', "/api/companies/{$this->company}/opening-balance/invoices", [
            'contactId' => $this->customer, 'number' => $number, 'invoiceDate' => '2026-12-15', 'amount' => $amount,
        ]);
    }
}
