<?php

declare(strict_types=1);

namespace ScBms\Tests\Integration;

use DateTimeImmutable;
use PHPUnit\Framework\TestCase;
use ScBms\Domain\FilingFrequency;
use ScBms\Framework\Database;
use ScBms\Framework\Migrator;
use ScBms\Models\Company;
use ScBms\Repositories\Pdo\PdoAccountRepository;
use ScBms\Repositories\Pdo\PdoAuditLogRepository;
use ScBms\Repositories\Pdo\PdoCompanyRepository;
use ScBms\Repositories\Pdo\PdoCompanyUserRepository;
use ScBms\Repositories\Pdo\PdoJournalRepository;
use ScBms\Repositories\Pdo\PdoNumberSequenceRepository;
use ScBms\Repositories\Pdo\PdoPeriodLockRepository;
use ScBms\Services\CompanyService;
use ScBms\Services\JournalService;

/**
 * Runs against a real MySQL/MariaDB database named in SCBMS_TEST_DSN (skipped when absent).
 * Every test starts from an empty, freshly migrated schema.
 */
abstract class DatabaseTestCase extends TestCase
{
    protected Database $db;

    protected function setUp(): void
    {
        $dsn = getenv('SCBMS_TEST_DSN') ?: '';
        if ($dsn === '') {
            self::markTestSkipped('Set SCBMS_TEST_DSN to run database tests.');
        }
        $this->db = Database::connect($dsn, getenv('SCBMS_TEST_USER') ?: '', getenv('SCBMS_TEST_PASSWORD') ?: '');
        $this->resetSchema();
    }

    protected function journalService(): JournalService
    {
        return new JournalService(
            $this->db, new PdoJournalRepository($this->db), new PdoAccountRepository($this->db),
            new PdoNumberSequenceRepository($this->db), new PdoPeriodLockRepository($this->db), new PdoAuditLogRepository($this->db),
        );
    }

    protected function registerCompany(string $name): int
    {
        $service = new CompanyService($this->db, new PdoCompanyRepository($this->db), new PdoAccountRepository($this->db), new PdoAuditLogRepository($this->db), new PdoCompanyUserRepository($this->db));
        return $service->register(new Company(null, $name, 'Almere', '74760378', 'NL002498444B35', FilingFrequency::Yearly, new DateTimeImmutable('2027-01-01')));
    }

    private function resetSchema(): void
    {
        $pdo = $this->db->pdo();
        $pdo->exec('SET FOREIGN_KEY_CHECKS = 0');
        foreach ($pdo->query('SHOW TABLES')->fetchAll(\PDO::FETCH_COLUMN) as $table) {
            $pdo->exec("DROP TABLE `{$table}`");
        }
        $pdo->exec('SET FOREIGN_KEY_CHECKS = 1');
        (new Migrator($this->db, __DIR__ . '/../../database/migrations'))->migrate();
    }
}
