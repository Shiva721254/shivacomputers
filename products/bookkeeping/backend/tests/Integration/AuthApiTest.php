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

    public function testRememberedComputerSkipsTheCodeForThirtyDays(): void
    {
        $this->createUser('owner@shivacomputers.nl');
        $secret = $this->loginWithNewTwoFactor('owner@shivacomputers.nl');
        $this->call('POST', '/api/auth/logout');
        $this->call('POST', '/api/auth/login', ['email' => 'owner@shivacomputers.nl', 'password' => self::PASSWORD]);
        $verified = $this->call('POST', '/api/auth/totp', ['code' => (new \ScBms\Security\Totp())->codeAt($secret, time()), 'remember' => true]);
        $cookie = $verified->headers['Set-Cookie'] ?? '';
        self::assertMatchesRegularExpression('/^scbms_trusted=[0-9a-f]{64}; Max-Age=2592000; Path=\/api\/auth; HttpOnly; SameSite=Strict/', $cookie);
        self::assertArrayNotHasKey('trustToken', $verified->body);
        $token = substr(explode(';', $cookie)[0], strlen('scbms_trusted='));

        $remembered = $this->loginWithTrustCookie($token);
        self::assertSame('done', $remembered['next']);
        self::assertNotEmpty($remembered['csrfToken']);
        self::assertSame('totp', $this->loginWithTrustCookie(str_repeat('a', 64))['next']);
    }

    /** @return array<string, mixed> */
    private function loginWithTrustCookie(string $token): array
    {
        $this->call('POST', '/api/auth/logout');
        $body = ['email' => 'owner@shivacomputers.nl', 'password' => self::PASSWORD];
        return $this->callWithHeaders('POST', '/api/auth/login', $body, ['cookie' => "scbms_trusted={$token}"])->body;
    }
}
