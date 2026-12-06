<?php

declare(strict_types=1);

namespace ScBms\Tests;

use InvalidArgumentException;
use PHPUnit\Framework\TestCase;
use RuntimeException;
use ScBms\Backup\BackupCipher;

final class BackupCipherTest extends TestCase
{
    public function testEncryptedBackupOpensOnlyWithTheSameKey(): void
    {
        $cipher = new BackupCipher(BackupCipher::newKey());
        $sealed = $cipher->encrypt('INSERT INTO x VALUES (1);');
        self::assertStringNotContainsString('INSERT', $sealed);
        self::assertSame('INSERT INTO x VALUES (1);', $cipher->decrypt($sealed));
        $this->expectException(RuntimeException::class);
        (new BackupCipher(BackupCipher::newKey()))->decrypt($sealed);
    }

    public function testDamagedFileIsRefused(): void
    {
        $cipher = new BackupCipher(BackupCipher::newKey());
        $sealed = $cipher->encrypt('data');
        $this->expectException(RuntimeException::class);
        $cipher->decrypt(substr($sealed, 0, -1) . 'x');
    }

    public function testMissingKeyIsRefused(): void
    {
        $this->expectException(InvalidArgumentException::class);
        new BackupCipher('');
    }
}
