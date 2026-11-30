<?php

declare(strict_types=1);

namespace ScBms\Security;

/**
 * Time-based one-time passwords (RFC 6238), as used by authenticator apps.
 * 6 digits, 30-second steps, SHA-1, one step of clock drift allowed.
 */
final class Totp
{
    private const ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
    private const STEP_SECONDS = 30;
    private const DIGITS = 6;
    private const ALLOWED_DRIFT_STEPS = 1;

    public function generateSecret(): string
    {
        $secret = '';
        foreach (str_split(random_bytes(32)) as $byte) {
            $secret .= self::ALPHABET[ord($byte) & 31];
        }
        return $secret;
    }

    public function provisioningUri(string $secret, string $accountName, string $issuer): string
    {
        $label = rawurlencode("{$issuer}:{$accountName}");
        return "otpauth://totp/{$label}?secret={$secret}&issuer=" . rawurlencode($issuer) . '&digits=6&period=30';
    }

    public function codeAt(string $secret, int $unixTime): string
    {
        $counter = pack('J', intdiv($unixTime, self::STEP_SECONDS));
        $hash = hash_hmac('sha1', $counter, $this->base32Decode($secret), true);
        $offset = ord($hash[19]) & 0x0F;
        $value = (unpack('N', substr($hash, $offset, 4))[1] & 0x7FFFFFFF) % (10 ** self::DIGITS);
        return str_pad((string) $value, self::DIGITS, '0', STR_PAD_LEFT);
    }

    public function verify(string $secret, string $code, int $unixTime): bool
    {
        if (preg_match('/^\d{6}$/', $code) !== 1) {
            return false;
        }
        for ($drift = -self::ALLOWED_DRIFT_STEPS; $drift <= self::ALLOWED_DRIFT_STEPS; $drift++) {
            if (hash_equals($this->codeAt($secret, $unixTime + $drift * self::STEP_SECONDS), $code)) {
                return true;
            }
        }
        return false;
    }

    private function base32Decode(string $secret): string
    {
        $bits = '';
        foreach (str_split(strtoupper(rtrim($secret, '='))) as $char) {
            $bits .= str_pad(decbin((int) strpos(self::ALPHABET, $char)), 5, '0', STR_PAD_LEFT);
        }
        $bytes = '';
        foreach (str_split($bits, 8) as $chunk) {
            $bytes .= strlen($chunk) === 8 ? chr((int) bindec($chunk)) : '';
        }
        return $bytes;
    }
}
