<?php

declare(strict_types=1);

namespace ScBms\Tests\Integration;

final class OpeningBalanceApiTest extends ApiTestCase
{
    private int $company;

    protected function setUp(): void
    {
        parent::setUp();
        $this->createUser('owner@shivacomputers.nl');
        $this->loginWithNewTwoFactor('owner@shivacomputers.nl');
        $this->company = $this->createCompany('Shiva Computers');
    }

    public function testEmptyOpeningBalanceListsBalanceSheetAccountsOnly(): void
    {
        $body = $this->call('GET', $this->path())->body;
        self::assertSame('2027-01-01', $body['date']);
        self::assertFalse($body['posted']);
        $codes = array_column($body['accounts'], 'code');
        self::assertContains('1100', $codes);
        self::assertNotContains('0900', $codes);
        self::assertNotContains('8000', $codes);
    }

    public function testSaveBooksOneBalancedEntryOnTheStartDate(): void
    {
        $body = $this->save(['1100' => '2500,00', '1300' => '121,00', '1600' => '300']);
        self::assertSame(1, $body['entryNumber']);
        self::assertTrue($body['posted']);
        self::assertSame(232100, $body['equityCents']);
        self::assertSame(30000, $this->amount($body, '1600'));
        $date = $this->db->pdo()->query("SELECT entry_date FROM journal_entries WHERE reference = 'OPENING'")->fetchColumn();
        self::assertSame('2027-01-01', $date);
    }

    public function testCorrectionAddsADifferenceEntryAndKeepsTheFirst(): void
    {
        $this->save(['1100' => '2500', '1600' => '300']);
        $body = $this->save(['1100' => '2600']);
        self::assertSame(2, $body['entryNumber']);
        self::assertSame(260000, $this->amount($body, '1100'));
        self::assertSame(30000, $this->amount($body, '1600'));
        self::assertSame(230000, $body['equityCents']);
        self::assertSame(2, (int) $this->db->pdo()->query('SELECT COUNT(*) FROM journal_entries')->fetchColumn());
    }

    public function testSavingTheSameAmountsBooksNothing(): void
    {
        $this->save(['1100' => '2500']);
        self::assertNull($this->save(['1100' => '2500'])['entryNumber']);
    }

    public function testInvalidInputIsRefused(): void
    {
        $bad = $this->call('PUT', $this->path(), ['lines' => [['accountCode' => '1100', 'amount' => 'abc']]]);
        self::assertSame(422, $bad->status);
        self::assertArrayHasKey('lines.0.amount', $bad->body['error']['details']);
        self::assertSame(409, $this->call('PUT', $this->path(), ['lines' => [['accountCode' => '8000', 'amount' => '10']]])->status);
    }

    private function path(): string
    {
        return "/api/companies/{$this->company}/opening-balance";
    }

    /** @param array<string, string> $amounts */
    private function save(array $amounts): array
    {
        $lines = [];
        foreach ($amounts as $code => $amount) {
            $lines[] = ['accountCode' => (string) $code, 'amount' => $amount];
        }
        $response = $this->call('PUT', $this->path(), ['lines' => $lines]);
        self::assertSame(200, $response->status, json_encode($response->body) ?: '');
        return $response->body;
    }

    private function amount(array $body, string $code): int
    {
        $rows = array_column($body['accounts'], 'amountCents', 'code');
        return $rows[$code];
    }
}
