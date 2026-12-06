<?php

declare(strict_types=1);

namespace ScBms\Backup;

use InvalidArgumentException;
use RuntimeException;

/**
 * Encrypts backups with a secret key (libsodium secretbox), so a backup that leaves the server
 * by e-mail can only be read by someone who has the key. Format: "SCBMS1" + nonce + ciphertext.
 */
final class BackupCipher
{
    private const MAGIC = 'SCBMS1';

    private readonly string $key;

    public function __construct(string $base64Key)
    {
        $key = base64_decode($base64Key, true);
        if ($key === false || strlen($key) !== SODIUM_CRYPTO_SECRETBOX_KEYBYTES) {
            throw new InvalidArgumentException('BACKUP_KEY must be a base64 key of 32 bytes (php bin/console.php backup-key).');
        }
        $this->key = $key;
    }

    public static function newKey(): string
    {
        return base64_encode(sodium_crypto_secretbox_keygen());
    }

    public function encrypt(string $plain): string
    {
        $nonce = random_bytes(SODIUM_CRYPTO_SECRETBOX_NONCEBYTES);
        return self::MAGIC . $nonce . sodium_crypto_secretbox($plain, $nonce, $this->key);
    }

    public function decrypt(string $sealed): string
    {
        if (!str_starts_with($sealed, self::MAGIC)) {
            throw new RuntimeException('Not an SC-BMS backup file.');
        }
        $nonce = substr($sealed, strlen(self::MAGIC), SODIUM_CRYPTO_SECRETBOX_NONCEBYTES);
        $plain = sodium_crypto_secretbox_open(substr($sealed, strlen(self::MAGIC) + strlen($nonce)), $nonce, $this->key);
        return $plain === false ? throw new RuntimeException('Wrong key or damaged backup file.') : $plain;
    }
}
