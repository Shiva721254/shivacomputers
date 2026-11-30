<?php

declare(strict_types=1);

namespace ScBms\Tests;

use PHPUnit\Framework\TestCase;
use ScBms\Security\Totp;

final class TotpTest extends TestCase
{
    // RFC 6238 appendix B, SHA-1 secret "12345678901234567890" in base32.
    private const RFC_SECRET = 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ';

    public function testMatchesRfcVectors(): void
    {
        $totp = new Totp();
        self::assertSame('287082', $totp->codeAt(self::RFC_SECRET, 59));
        self::assertSame('081804', $totp->codeAt(self::RFC_SECRET, 1111111109));
        self::assertSame('050471', $totp->codeAt(self::RFC_SECRET, 1111111111));
    }

    public function testAllowsOneStepDriftOnly(): void
    {
        $totp = new Totp();
        $code = $totp->codeAt(self::RFC_SECRET, 1_000_000);
        self::assertTrue($totp->verify(self::RFC_SECRET, $code, 1_000_030));
        self::assertFalse($totp->verify(self::RFC_SECRET, $code, 1_000_090));
        self::assertFalse($totp->verify(self::RFC_SECRET, 'abc123', 1_000_000));
    }

    public function testGeneratedSecretIsBase32(): void
    {
        self::assertMatchesRegularExpression('/^[A-Z2-7]{32}$/', (new Totp())->generateSecret());
    }
}
