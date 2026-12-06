<?php

declare(strict_types=1);

namespace ScBms\Tests\Integration;

use ScBms\Backup\BackupCipher;
use ScBms\Backup\BackupService;
use ScBms\Backup\BackupSettings;
use ScBms\Backup\DatabaseDumper;
use ScBms\Mail\ArrayMailer;

final class BackupTest extends ApiTestCase
{
    private string $folder;
    private ArrayMailer $mailer;

    protected function setUp(): void
    {
        parent::setUp();
        $this->folder = sys_get_temp_dir() . '/scbms-backup-test-' . bin2hex(random_bytes(4));
        $this->mailer = new ArrayMailer();
        $this->createUser('owner@shivacomputers.nl');
        $this->loginWithNewTwoFactor('owner@shivacomputers.nl');
        $company = $this->createCompany('Shiva Computers');
        $this->call('PUT', "/api/companies/{$company}/opening-balance", ['lines' => [['accountCode' => '1100', 'amount' => '2500,00']]]);
    }

    protected function tearDown(): void
    {
        array_map('unlink', glob($this->folder . '/*') ?: []);
        is_dir($this->folder) && rmdir($this->folder);
        parent::tearDown();
    }

    public function testBackupRestoresEveryRowAndIsMailed(): void
    {
        $service = $this->service('owner@shivacomputers.nl');
        $before = $this->counts();
        $file = $service->create();
        $this->db->pdo()->exec('SET FOREIGN_KEY_CHECKS = 0; DROP TABLE journal_lines; DROP TABLE journal_entries; SET FOREIGN_KEY_CHECKS = 1');
        $this->db->pdo()->exec($service->decrypt($file));
        self::assertSame($before, $this->counts());
        self::assertCount(1, $this->mailer->sent);
        self::assertSame(basename($file), $this->mailer->sent[0]->attachmentName);
    }

    public function testOnlyTheNewestBackupsAreKept(): void
    {
        mkdir($this->folder, 0700, true);
        for ($i = 0; $i < BackupService::KEEP + 3; $i++) {
            touch(sprintf('%s/scbms-20260101-%06d.sql.gz.enc', $this->folder, $i));
        }
        $this->service('')->create();
        self::assertCount(BackupService::KEEP, glob($this->folder . '/scbms-*.sql.gz.enc') ?: []);
        self::assertFileDoesNotExist($this->folder . '/scbms-20260101-000000.sql.gz.enc');
        self::assertCount(0, $this->mailer->sent);
    }

    private function service(string $mailTo): BackupService
    {
        $settings = new BackupSettings($this->folder, $mailTo);
        return new BackupService(new DatabaseDumper($this->db->pdo()), new BackupCipher(BackupCipher::newKey()), $this->mailer, $settings);
    }

    /** @return array<string, int> */
    private function counts(): array
    {
        $counts = [];
        foreach (['companies', 'accounts', 'journal_entries', 'journal_lines', 'users'] as $table) {
            $counts[$table] = (int) $this->db->pdo()->query("SELECT COUNT(*) FROM {$table}")->fetchColumn();
        }
        return $counts;
    }
}
