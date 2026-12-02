<?php

declare(strict_types=1);

namespace ScBms\Tests\Integration;

use ScBms\Framework\Application;
use ScBms\Framework\ArraySession;
use ScBms\Framework\Bootstrap;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Repositories\Pdo\PdoUserRepository;
use ScBms\Security\Totp;

/** Drives the real application (routes, middleware, controllers) with an in-memory session. */
abstract class ApiTestCase extends DatabaseTestCase
{
    protected const PASSWORD = 'correct horse battery';

    protected Application $app;
    protected ArraySession $session;
    protected string $csrf = '';

    protected function setUp(): void
    {
        parent::setUp();
        $this->app = Bootstrap::application($this->db);
        $this->session = new ArraySession();
    }

    /** @param array<string, mixed> $body */
    protected function call(string $method, string $path, array $body = [], array $query = []): Response
    {
        $headers = $this->csrf === '' ? [] : ['x-csrf-token' => $this->csrf];
        return $this->app->handle(new Request($method, $path, $query, $body, $headers, $this->session));
    }

    protected function createUser(string $email): void
    {
        (new PdoUserRepository($this->db))->create($email, password_hash(self::PASSWORD, PASSWORD_DEFAULT));
    }

    /** Full login including first-time 2FA setup; returns the TOTP secret. */
    /** @param array<string, string> $headers */
    protected function callWithHeaders(string $method, string $path, array $body, array $headers): Response
    {
        $headers += $this->csrf === '' ? [] : ['x-csrf-token' => $this->csrf];
        return $this->app->handle(new Request($method, $path, [], $body, $headers, $this->session));
    }

    protected function loginWithNewTwoFactor(string $email): string
    {
        $setup = $this->call('POST', '/api/auth/login', ['email' => $email, 'password' => self::PASSWORD])->body;
        $code = (new Totp())->codeAt($setup['secret'], time());
        $this->csrf = $this->call('POST', '/api/auth/totp', ['code' => $code])->body['csrfToken'];
        return $setup['secret'];
    }

    protected function createCompany(string $name, string $frequency = 'yearly'): int
    {
        return $this->call('POST', '/api/companies', [
            'name' => $name, 'address' => 'Fagotstraat 74, 1312 LC Almere', 'kvkNumber' => '74760378',
            'vatNumber' => 'NL002498444B35', 'filingFrequency' => $frequency, 'bookkeepingStart' => '2027-01-01',
        ])->body['id'];
    }

    protected function createCustomer(int $companyId, string $vatNumber = ''): int
    {
        return $this->call('POST', "/api/companies/{$companyId}/contacts", [
            'kind' => 'customer', 'name' => 'Klant BV', 'address' => 'Straat 1, Amsterdam', 'vatNumber' => $vatNumber,
        ])->body['id'];
    }
}
