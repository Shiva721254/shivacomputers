<?php

declare(strict_types=1);

namespace ScBms\Services;

use ScBms\Framework\HttpException;
use ScBms\Framework\ISession;
use ScBms\Middleware\CsrfMiddleware;
use ScBms\Models\User;
use ScBms\Repositories\Interfaces\ILoginAttemptRepository;
use ScBms\Repositories\Interfaces\ITrustedDeviceRepository;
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
    public const TRUST_DAYS = 30;

    public function __construct(
        private readonly IUserRepository $users,
        private readonly ILoginAttemptRepository $attempts,
        private readonly Totp $totp,
        private readonly \Closure $clock,
        private readonly ITrustedDeviceRepository $devices,
    ) {
    }

    /**
     * @param string $trustToken the "remember this computer" cookie, if any
     * @return array{next: string, otpauthUri?: string, secret?: string, csrfToken?: string}
     */
    public function login(ISession $session, string $email, string $password, string $trustToken = ''): array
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
        if ($user->totpSecret === null) {
            return $this->startTotpSetup($session, $user);
        }
        return $this->isTrustedDevice($user, $trustToken) ? ['next' => 'done'] + $this->completeLogin($session, $user) : ['next' => 'totp'];
    }

    /** @return array{csrfToken: string, trustToken?: string} with trustToken only when $remember */
    public function verifyTotp(ISession $session, string $code, bool $remember = false): array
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
        return $this->completeLogin($session, $user) + ($remember ? ['trustToken' => $this->trustDevice($user)] : []);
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

    private function trustDevice(User $user): string
    {
        $token = bin2hex(random_bytes(32));
        $expires = (new \DateTimeImmutable('@' . ($this->clock)()))->modify('+' . self::TRUST_DAYS . ' days');
        $this->devices->add($user->id, hash('sha256', $token), $expires);
        return $token;
    }

    private function isTrustedDevice(User $user, string $token): bool
    {
        $now = new \DateTimeImmutable('@' . ($this->clock)());
        return preg_match('/^[0-9a-f]{64}$/', $token) === 1 && $this->devices->isTrusted($user->id, hash('sha256', $token), $now);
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
