<?php

declare(strict_types=1);

namespace ScBms\Framework;

/** An incoming request: method, path, query, JSON body, headers, session and route parameters. */
final class Request
{
    /** @var array<string, string> */
    public array $routeParams = [];

    /**
     * @param array<string, string> $query
     * @param array<string, mixed> $body
     * @param array<string, string> $headers lower-case names
     */
    public function __construct(
        public readonly string $method,
        public readonly string $path,
        public readonly array $query,
        public readonly array $body,
        public readonly array $headers,
        public readonly ISession $session,
    ) {
    }

    public static function fromGlobals(ISession $session): self
    {
        $path = parse_url($_SERVER['REQUEST_URI'] ?? '/', PHP_URL_PATH) ?: '/';
        $body = json_decode((string) file_get_contents('php://input'), true);
        $headers = array_change_key_case(function_exists('getallheaders') ? getallheaders() : [], CASE_LOWER);
        return new self($_SERVER['REQUEST_METHOD'] ?? 'GET', $path, $_GET, is_array($body) ? $body : [], $headers, $session);
    }

    public function header(string $name): string
    {
        return $this->headers[strtolower($name)] ?? '';
    }

    /** One cookie from the Cookie header ('' when absent). */
    public function cookie(string $name): string
    {
        foreach (explode(';', $this->header('cookie')) as $pair) {
            [$key, $value] = array_pad(explode('=', trim($pair), 2), 2, '');
            if ($key === $name) {
                return urldecode($value);
            }
        }
        return '';
    }

    public function routeInt(string $name): int
    {
        return (int) ($this->routeParams[$name] ?? 0);
    }

    public function userId(): int
    {
        return (int) $this->session->get('user_id');
    }
}
