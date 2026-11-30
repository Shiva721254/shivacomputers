<?php

declare(strict_types=1);

namespace ScBms\Framework;

/** PHP's own session with hardened cookie settings. */
final class PhpSession implements ISession
{
    private const COOKIE_NAME = 'scbms_session';
    private const IDLE_SECONDS = 1800;

    public function __construct(bool $secureCookie)
    {
        session_name(self::COOKIE_NAME);
        session_set_cookie_params(['lifetime' => 0, 'path' => '/', 'secure' => $secureCookie, 'httponly' => true, 'samesite' => 'Strict']);
        session_start(['use_strict_mode' => true, 'gc_maxlifetime' => self::IDLE_SECONDS]);
        $this->expireWhenIdle();
    }

    public function get(string $key): mixed
    {
        return $_SESSION[$key] ?? null;
    }

    public function set(string $key, mixed $value): void
    {
        $_SESSION[$key] = $value;
    }

    public function regenerate(): void
    {
        $_SESSION = [];
        session_regenerate_id(true);
    }

    private function expireWhenIdle(): void
    {
        $last = $_SESSION['last_seen'] ?? time();
        if (time() - $last > self::IDLE_SECONDS) {
            $this->regenerate();
        }
        $_SESSION['last_seen'] = time();
    }
}
