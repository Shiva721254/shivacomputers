<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Input;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\AuthService;

final class AuthController
{
    public const TRUST_COOKIE = 'scbms_trusted';

    public function __construct(private readonly AuthService $auth)
    {
    }

    public function login(Request $request): Response
    {
        $in = new Input($request->body);
        $email = $in->text('email', maxLength: 190);
        $password = $in->text('password', maxLength: 200);
        $in->throwIfInvalid();
        return Response::json($this->auth->login($request->session, $email, $password, $request->cookie(self::TRUST_COOKIE)));
    }

    public function verifyTotp(Request $request): Response
    {
        $in = new Input($request->body);
        $code = $in->text('code', maxLength: 6);
        $in->throwIfInvalid();
        $result = $this->auth->verifyTotp($request->session, $code, ($request->body['remember'] ?? false) === true);
        if (!isset($result['trustToken'])) {
            return Response::json($result);
        }
        $cookie = $this->trustCookie($result['trustToken']);
        unset($result['trustToken']);
        return Response::json($result)->withHeader('Set-Cookie', $cookie);
    }

    /** HttpOnly, path-limited to the login endpoint, Secure outside local development. */
    private function trustCookie(string $token): string
    {
        $secure = getenv('APP_ENV') === 'development' ? '' : '; Secure';
        return sprintf('%s=%s; Max-Age=%d; Path=/api/auth; HttpOnly; SameSite=Strict%s', self::TRUST_COOKIE, $token, AuthService::TRUST_DAYS * 86400, $secure);
    }

    public function logout(Request $request): Response
    {
        $this->auth->logout($request->session);
        return Response::json(['ok' => true]);
    }
}
