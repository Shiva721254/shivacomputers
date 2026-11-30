<?php

declare(strict_types=1);

namespace ScBms\Tests\Integration;

use ScBms\Security\Totp;

final class AuthApiTest extends ApiTestCase
{
    public function testFirstLoginRequiresTwoFactorSetup(): void
    {
        $this->createUser('owner@shivacomputers.nl');
        $response = $this->call('POST', '/api/auth/login', ['email' => 'owner@shivacomputers.nl', 'password' => self::PASSWORD]);
        self::assertSame('totp_setup', $response->body['next']);
        self::assertStringStartsWith('otpauth://totp/', $response->body['otpauthUri']);
    }

    public function testPasswordAloneDoesNotGiveAccess(): void
    {
        $this->createUser('owner@shivacomputers.nl');
        $this->call('POST', '/api/auth/login', ['email' => 'owner@shivacomputers.nl', 'password' => self::PASSWORD]);
        self::assertSame(401, $this->call('GET', '/api/companies')->status);
    }

    public function testSecondLoginAsksForCodeOnly(): void
    {
        $this->createUser('owner@shivacomputers.nl');
        $secret = $this->loginWithNewTwoFactor('owner@shivacomputers.nl');
        $this->call('POST', '/api/auth/logout');
        $response = $this->call('POST', '/api/auth/login', ['email' => 'owner@shivacomputers.nl', 'password' => self::PASSWORD]);
        self::assertSame('totp', $response->body['next']);
        $verified = $this->call('POST', '/api/auth/totp', ['code' => (new Totp())->codeAt($secret, time())]);
        self::assertSame(200, $verified->status);
    }

    public function testWrongCodeIsRefused(): void
    {
        $this->createUser('owner@shivacomputers.nl');
        $this->call('POST', '/api/auth/login', ['email' => 'owner@shivacomputers.nl', 'password' => self::PASSWORD]);
        self::assertSame(401, $this->call('POST', '/api/auth/totp', ['code' => '000000'])->status);
    }

    public function testLockoutAfterFiveWrongPasswords(): void
    {
        $this->createUser('owner@shivacomputers.nl');
        for ($i = 0; $i < 5; $i++) {
            $this->call('POST', '/api/auth/login', ['email' => 'owner@shivacomputers.nl', 'password' => 'wrong']);
        }
        $response = $this->call('POST', '/api/auth/login', ['email' => 'owner@shivacomputers.nl', 'password' => self::PASSWORD]);
        self::assertSame(429, $response->status);
    }

    public function testChangeWithoutCsrfTokenIsRefused(): void
    {
        $this->createUser('owner@shivacomputers.nl');
        $this->loginWithNewTwoFactor('owner@shivacomputers.nl');
        $this->csrf = '';
        self::assertSame(419, $this->call('POST', '/api/companies', ['name' => 'X'])->status);
    }
}
