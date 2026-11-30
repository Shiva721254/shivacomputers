<?php

declare(strict_types=1);

namespace ScBms\Services;

use ScBms\Framework\HttpException;
use ScBms\Framework\ISession;
use ScBms\Middleware\CsrfMiddleware;
use ScBms\Models\User;
use ScBms\Repositories\Interfaces\ILoginAttemptRepository;
use ScBms\Repositories\Interfaces\IUserRepository;
use ScBms\Security\Totp;

/**
 * Two-step login: password first, then a code from an authenticator app.
 * A user without 2FA must set it up before the first full login.
 */
final class AuthService
{
    public const SESSION_STAGE = 'auth_stage';
    public const STAGE_PASSWORD_OK = 'password_ok';
    public const STAGE_AUTHENTICATED = 'authenticated';
    private const MAX_FAILURES = 5;
    private const LOCKOUT_MINUTES = 15;
    private const ISSUER = 'SC-BMS Shiva Computers';

    public function __construct(
        private readonly IUserRepository $users,
        private readonly ILoginAttemptRepository $attempts,
        private readonly Totp $totp,
        private readonly \Closure $clock,
    ) {
    }

    /** @return array{next: string, otpauthUri?: string, secret?: string} */
    public function login(ISession $session, string $email, string $password): array
    {
        $this->assertNotLockedOut($email);
        $user = $this->users->findByEmail($email);
        if ($user === null || !password_verify($password, $user->passwordHash)) {
            $this->attempts->record($email, false);
            throw new HttpException(401, 'invalid_credentials', 'E-mail or password is wrong.');
        }
        $session->regenerate();
        $session->set('pending_user_id', $user->id);
        $session->set(self::SESSION_STAGE, self::STAGE_PASSWORD_OK);
        return $user->totpSecret === null ? $this->startTotpSetup($session, $user) : ['next' => 'totp'];
    }

    /** @return array{csrfToken: string} */
    public function verifyTotp(ISession $session, string $code): array
    {
        $user = $this->pendingUser($session);
        $secret = $user->totpSecret ?? (string) $session->get('pending_totp_secret');
        if ($secret === '' || !$this->totp->verify($secret, $code, ($this->clock)())) {
            $this->attempts->record($user->email, false);
            throw new HttpException(401, 'invalid_code', 'The code is not correct.');
        }
        if ($user->totpSecret === null) {
            $this->users->saveTotpSecret($user->id, $secret);
        }
        return $this->completeLogin($session, $user);
    }

    public function logout(ISession $session): void
    {
        $session->regenerate();
    }

    /** @return array{next: string, otpauthUri: string, secret: string} */
    private function startTotpSetup(ISession $session, User $user): array
    {
        $secret = $this->totp->generateSecret();
        $session->set('pending_totp_secret', $secret);
        $uri = $this->totp->provisioningUri($secret, $user->email, self::ISSUER);
        return ['next' => 'totp_setup', 'otpauthUri' => $uri, 'secret' => $secret];
    }

    /** @return array{csrfToken: string} */
    private function completeLogin(ISession $session, User $user): array
    {
        $this->attempts->record($user->email, true);
        $session->regenerate();
        $token = bin2hex(random_bytes(32));
        $session->set('user_id', $user->id);
        $session->set(self::SESSION_STAGE, self::STAGE_AUTHENTICATED);
        $session->set(CsrfMiddleware::SESSION_KEY, $token);
        return ['csrfToken' => $token];
    }

    private function pendingUser(ISession $session): User
    {
        $user = $session->get(self::SESSION_STAGE) === self::STAGE_PASSWORD_OK
            ? $this->users->findById((int) $session->get('pending_user_id'))
            : null;
        if ($user === null) {
            throw new HttpException(401, 'login_expired', 'Please log in again.');
        }
        return $user;
    }

    private function assertNotLockedOut(string $email): void
    {
        if ($this->attempts->recentFailures($email, self::LOCKOUT_MINUTES) >= self::MAX_FAILURES) {
            throw new HttpException(429, 'too_many_attempts', 'Too many attempts. Try again in 15 minutes.');
        }
    }
}
