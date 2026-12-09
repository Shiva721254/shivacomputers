<?php

declare(strict_types=1);

namespace ScBms\Tests\Integration;

final class BookkeepingApiTest extends ApiTestCase
{
    protected function setUp(): void
    {
        parent::setUp();
        $this->createUser('owner@shivacomputers.nl');
        $this->loginWithNewTwoFactor('owner@shivacomputers.nl');
    }

    public function testIssueInvoiceGivesNumberAndBooksIt(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $response = $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_21'));
        self::assertSame(201, $response->status);
        self::assertSame('2027-0001', $response->body['number']);
        self::assertSame(12100, $response->body['totalCents']);
        $dashboard = $this->call('GET', "/api/companies/{$company}/dashboard")->body;
        self::assertSame(12100, $dashboard['receivableCents']);
        self::assertSame(1, $dashboard['openInvoices']);
    }

    public function testReverseChargeWithoutCustomerVatNumberIsRefused(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $response = $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_eu_services'));
        self::assertSame(422, $response->status);
        self::assertArrayHasKey('missing_customer_vat_number', $response->body['error']['details']);
    }

    public function testReverseChargeNoteIsAddedAutomatically(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $customer = $this->createCustomer($company, 'DE123456789');
        $response = $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($customer, 'sales_eu_services'));
        self::assertSame(201, $response->status);
        $notes = $this->db->pdo()->query('SELECT notes FROM invoices')->fetchColumn();
        self::assertStringContainsStringIgnoringCase('btw verlegd', $notes);
    }

    public function testInvalidInputListsEveryError(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $response = $this->call('POST', "/api/companies/{$company}/invoices", ['contactId' => 999, 'lines' => [['description' => '', 'amount' => 'x', 'vatCode' => 'nope']]]);
        self::assertSame(422, $response->status);
        self::assertEqualsCanonicalizing(
            ['contactId', 'lines.0.description', 'lines.0.amount', 'lines.0.vatCode'],
            array_keys($response->body['error']['details']),
        );
    }

    public function testInvoiceDetailForPrinting(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $id = $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_21'))->body['id'];
        $body = $this->call('GET', "/api/companies/{$company}/invoices/{$id}")->body;
        self::assertSame('2027-0001', $body['invoice']['invoice_number']);
        self::assertCount(1, $body['invoice']['lines']);
        self::assertSame('Shiva Computers', $body['seller']['name']);
        self::assertSame(404, $this->call('GET', "/api/companies/{$company}/invoices/9999")->status);
    }

    public function testFirstVatDeadlineFollowsBookkeepingStart(): void
    {
        $company = $this->createCompany('Shiva Computers', 'yearly');
        self::assertSame('2028-03-31', $this->call('GET', "/api/companies/{$company}/dashboard")->body['nextVatDeadline']);
    }

    public function testBankImportMatchesPaymentAndSkipsDuplicates(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_21'));
        $xml = (string) file_get_contents(dirname(__DIR__) . '/fixtures/camt053-sample.xml');
        $first = $this->call('POST', "/api/companies/{$company}/bank/import", ['xml' => $xml])->body;
        self::assertSame(['imported' => 2, 'duplicates' => 0, 'matched' => 1], $first);
        $again = $this->call('POST', "/api/companies/{$company}/bank/import", ['xml' => $xml])->body;
        self::assertSame(['imported' => 0, 'duplicates' => 2, 'matched' => 0], $again);
        $dashboard = $this->call('GET', "/api/companies/{$company}/dashboard")->body;
        self::assertSame(0, $dashboard['receivableCents']);
        self::assertSame(12100, $dashboard['bankCents']);
        self::assertSame(422, $this->call('POST', "/api/companies/{$company}/bank/import", ['xml' => 'nope'])->status);
    }

    public function testBankAnalyticsSummarisesSpendingForAPeriod(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $xml = (string) file_get_contents(dirname(__DIR__) . '/fixtures/camt053-sample.xml');
        $this->call('POST', "/api/companies/{$company}/bank/import", ['xml' => $xml]);
        $url = "/api/companies/{$company}/bank/analytics";
        $result = $this->call('GET', $url, [], ['from' => '2027-02-01', 'to' => '2027-02-28'])->body;
        self::assertSame(5000, $result['summary']['spentCents']);
        self::assertSame(['STRATO AG', 'one_off'], [$result['payees'][0]['name'], $result['payees'][0]['kind']]);
        self::assertSame([], $this->call('GET', $url, [], ['from' => '2027-03-01', 'to' => '2027-03-31'])->body['payees']);
        self::assertSame(422, $this->call('GET', $url, [], ['from' => '2027-13-01'])->status);
        $empty = '<?xml version="1.0"?><Document><BkToCstmrStmt/></Document>';
        $refused = $this->call('POST', "/api/companies/{$company}/bank/import", ['xml' => $empty]);
        self::assertSame(['file' => 'camt_without_entries'], $refused->body['error']['details']);
    }

    public function testCategoryRulesAlertsAndForecast(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $xml = (string) file_get_contents(dirname(__DIR__) . '/fixtures/camt053-sample.xml');
        $this->call('POST', "/api/companies/{$company}/bank/import", ['xml' => $xml]);
        $base = "/api/companies/{$company}/bank";
        $before = $this->call('GET', "{$base}/analytics")->body['payees'][0];
        self::assertSame(['strato ag', 'software_hosting', 'guess'], [$before['key'], $before['category'], $before['categorySource']]);
        self::assertSame(200, $this->call('PUT', "{$base}/categories", ['payeeKey' => 'strato ag', 'category' => 'other'])->status);
        self::assertSame(422, $this->call('PUT', "{$base}/categories", ['payeeKey' => 'strato ag', 'category' => 'nonsense'])->status);
        $after = $this->call('GET', "{$base}/analytics")->body;
        self::assertSame(['other', 'rule'], [$after['payees'][0]['category'], $after['payees'][0]['categorySource']]);
        self::assertSame('other', $after['categoryTrend']['categories'][0]['category']);
        $forecast = $this->call('GET', "{$base}/forecast")->body;
        self::assertSame(['statement', '2027-02-28', 107100], [$forecast['balanceSource'], $forecast['balanceDate'], $forecast['startCents']]);
        self::assertSame([], $this->call('GET', "{$base}/alerts")->body['alerts']);
        self::assertSame(200, $this->call('POST', "{$base}/alerts/dismiss", ['key' => 'missing_payment:x:2027-01-01'])->status);
    }

    public function testUnmatchedBankLinesCanBeBookedOrIgnored(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $xml = (string) file_get_contents(dirname(__DIR__) . '/fixtures/camt053-sample.xml');
        $this->call('POST', "/api/companies/{$company}/bank/import", ['xml' => $xml]);
        [$out, $in] = $this->bankLineIds($company);
        $expense = ['vatCode' => 'purchase_21', 'accountCode' => '4100', 'description' => 'Hosting'];
        self::assertSame(200, $this->call('POST', "/api/companies/{$company}/bank/{$out}/expense", $expense)->status);
        self::assertSame(409, $this->call('POST', "/api/companies/{$company}/bank/{$out}/expense", $expense)->status);
        self::assertSame(409, $this->call('POST', "/api/companies/{$company}/bank/{$in}/expense", $expense)->status);
        self::assertSame(200, $this->call('POST', "/api/companies/{$company}/bank/{$in}/ignore")->status);
        $dashboard = $this->call('GET', "/api/companies/{$company}/dashboard")->body;
        self::assertSame(-5000, $dashboard['bankCents']);
        self::assertSame(-868, $dashboard['vatToReserveCents']);
    }

    /** @return array{0: int, 1: int} ids of the money-out and money-in lines */
    private function bankLineIds(int $company): array
    {
        $lines = $this->call('GET', "/api/companies/{$company}/bank")->body['transactions'];
        $out = current(array_filter($lines, static fn (array $l): bool => (int) $l['amount_cents'] < 0));
        $in = current(array_filter($lines, static fn (array $l): bool => (int) $l['amount_cents'] > 0));
        return [(int) $out['id'], (int) $in['id']];
    }

    public function testYearReportsAddUp(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_21'));
        $this->call('POST', "/api/companies/{$company}/purchases", $this->purchaseBody());
        $pl = $this->call('GET', "/api/companies/{$company}/reports/profit-loss", [], ['year' => '2027'])->body;
        self::assertSame([10000, 5000, 5000], [$pl['revenueCents'], $pl['expenseCents'], $pl['profitCents']]);
        $balance = $this->call('GET', "/api/companies/{$company}/reports/balance-sheet", [], ['date' => '2027-12-31'])->body;
        self::assertSame($balance['assetsCents'], $balance['liabilitiesAndEquityCents']);
        $tax = $this->call('GET', "/api/companies/{$company}/reports/income-tax", [], ['year' => '2027', 'hours' => '1300'])->body;
        self::assertTrue($tax['urencriteriumMet']);
        self::assertSame(5000, $tax['ondernemersaftrekCents']);
        self::assertSame(0, $tax['taxableProfitCents']);
    }

    public function testCreditNoteReversesInvoiceOnce(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $id = $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_21'))->body['id'];
        $credit = $this->call('POST', "/api/companies/{$company}/invoices/{$id}/credit");
        self::assertSame(201, $credit->status);
        self::assertSame(-12100, $credit->body['totalCents']);
        self::assertSame(409, $this->call('POST', "/api/companies/{$company}/invoices/{$id}/credit")->status);
        self::assertSame(409, $this->call('POST', "/api/companies/{$company}/invoices/{$credit->body['id']}/credit")->status);
        $dashboard = $this->call('GET', "/api/companies/{$company}/dashboard")->body;
        self::assertSame([0, 0, 0], [$dashboard['receivableCents'], $dashboard['openInvoices'], $dashboard['vatToReserveCents']]);
        $detail = $this->call('GET', "/api/companies/{$company}/invoices/{$credit->body['id']}")->body['invoice'];
        self::assertStringContainsString('Creditnota voor factuur 2027-0001', $detail['notes']);
    }

    public function testJournalExportListsEveryLine(): void
    {
        $company = $this->createCompany('Shiva Computers');
        $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_21'));
        $lines = $this->call('GET', "/api/companies/{$company}/reports/journal", [], ['year' => '2027'])->body['lines'];
        self::assertCount(3, $lines);
        self::assertSame(array_sum(array_column($lines, 'debit_cents')), array_sum(array_column($lines, 'credit_cents')));
    }

    public function testSettingsAndSendingAnInvoice(): void
    {
        $company = $this->createCompany('Shiva Computers');
        self::assertSame(422, $this->call('PUT', "/api/companies/{$company}/settings", ['iban' => 'nope', 'email' => 'x'])->status);
        $this->call('PUT', "/api/companies/{$company}/settings", ['iban' => 'NL91 ABNA 0417 1643 00', 'email' => 'shiva@example.com']);
        self::assertSame('NL91ABNA0417164300', $this->call('GET', "/api/companies/{$company}/settings")->body['iban']);
        $id = $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_21'))->body['id'];
        self::assertSame(409, $this->call('POST', "/api/companies/{$company}/invoices/{$id}/send")->status);
        self::assertSame(200, $this->call('POST', "/api/companies/{$company}/invoices/{$id}/send", ['to' => 'klant@example.com'])->status);
        self::assertNotNull($this->call('GET', "/api/companies/{$company}/invoices/{$id}")->body['invoice']['sent_at']);
    }

    public function testHoursRegistrationAndProgress(): void
    {
        $company = $this->createCompany('Shiva Computers');
        self::assertSame(422, $this->call('POST', "/api/companies/{$company}/hours", ['date' => '2027-01-04', 'hours' => '0'])->status);
        $id = $this->call('POST', "/api/companies/{$company}/hours", ['date' => '2027-01-04', 'hours' => '7,5', 'description' => 'Repairs'])->body['id'];
        $this->call('POST', "/api/companies/{$company}/hours", ['date' => '2027-01-05', 'hours' => '4']);
        $overview = $this->call('GET', "/api/companies/{$company}/hours", [], ['year' => '2027'])->body;
        self::assertCount(2, $overview['entries']);
        self::assertEqualsWithDelta(11.5, $overview['progress']['hours'], 0.001);
        self::assertSame(200, $this->call('DELETE', "/api/companies/{$company}/hours/{$id}")->status);
        self::assertSame(404, $this->call('DELETE', "/api/companies/{$company}/hours/{$id}")->status);
    }

    public function testReceiptUploadAndDownload(): void
    {
        putenv('DOCUMENTS_PATH=' . sys_get_temp_dir() . '/scbms-docs-' . getmypid());
        $company = $this->createCompany('Shiva Computers');
        $purchase = $this->call('POST', "/api/companies/{$company}/purchases", $this->purchaseBody())->body['id'];
        $pdf = "%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF";
        self::assertSame(422, $this->call('POST', "/api/companies/{$company}/purchases/{$purchase}/document", ['name' => 'x.txt', 'data' => base64_encode('hello')])->status);
        $doc = $this->call('POST', "/api/companies/{$company}/purchases/{$purchase}/document", ['name' => 'bon.pdf', 'data' => base64_encode($pdf)]);
        self::assertSame(201, $doc->status);
        $file = $this->call('GET', "/api/companies/{$company}/documents/{$doc->body['id']}");
        self::assertSame($pdf, $file->body);
        self::assertSame('application/pdf', $file->headers['Content-Type']);
        self::assertSame(404, $this->call('GET', "/api/companies/{$company}/documents/9999")->status);
        putenv('DOCUMENTS_PATH');
    }

    public function testOtherCompaniesAreInvisible(): void
    {
        $this->createCompany('Shiva Computers');
        self::assertSame(404, $this->call('GET', '/api/companies/999/dashboard')->status);
    }

    public function testYearlyVatReturnAndLock(): void
    {
        $company = $this->createCompany('Shiva Computers', 'yearly');
        $this->call('POST', "/api/companies/{$company}/invoices", $this->invoiceBody($this->createCustomer($company), 'sales_21'));
        $this->call('POST', "/api/companies/{$company}/purchases", $this->purchaseBody());
        $vat = $this->call('GET', "/api/companies/{$company}/vat", [], ['date' => '2027-06-01'])->body;
        self::assertSame('2027', $vat['period']);
        self::assertSame('2028-03-31', $vat['deadline']);
        self::assertSame(2100 - 1050, $vat['balanceCents']);
        self::assertFalse($vat['filed']);
        self::assertSame(['2026-12-31', '2028-01-01'], [$vat['previousDate'], $vat['nextDate']]);
        self::assertSame(['ok', 10000], [$vat['kor']['status'], $vat['kor']['turnoverCents']]);
        self::assertSame(['1a_omzet' => 100, '1a_btw' => 21], array_intersect_key($vat['form'], ['1a_omzet' => 0, '1a_btw' => 0]));
        $this->call('POST', "/api/companies/{$company}/vat/filed", ['date' => '2027-06-01']);
        self::assertSame(409, $this->call('POST', "/api/companies/{$company}/purchases", $this->purchaseBody())->status);
        self::assertTrue($this->call('GET', "/api/companies/{$company}/vat", [], ['date' => '2027-06-01'])->body['filed']);
        self::assertNull($this->call('GET', "/api/companies/{$company}/vat", [], ['date' => '2031-06-01'])->body['kor']);   // no rules for 2031 yet
    }

    /** @return array<string, mixed> */
    private function invoiceBody(int $customer, string $vatCode): array
    {
        return [
            'contactId' => $customer, 'invoiceDate' => '2027-02-10',
            'lines' => [['description' => 'PC repair', 'amount' => '100.00', 'vatCode' => $vatCode]],
        ];
    }

    /** @return array<string, mixed> */
    private function purchaseBody(): array
    {
        return [
            'reference' => 'STRATO-2027-01', 'date' => '2027-03-01', 'paidFromBank' => true,
            'lines' => [['description' => 'Hosting', 'amount' => '50.00', 'vatCode' => 'purchase_21', 'accountCode' => '4100']],
        ];
    }
}
