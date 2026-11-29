<?php

declare(strict_types=1);

namespace ShivaAssist\Http;

/**
 * Small pattern router. Patterns use {name} placeholders that match one path segment;
 * a placeholder may be restricted to a fixed set of values: {lang:nl|en}.
 *
 * The router only matches; it never builds responses, so routing rules stay testable on their own.
 */
final class Router
{
    /** @var list<array{methods: list<string>, regex: string, names: list<string>, handler: callable}> */
    private array $routes = [];

    /** @param list<string> $methods */
    public function add(array $methods, string $pattern, callable $handler): void
    {
        $names = [];
        $regex = preg_replace_callback(
            '/\{([a-z_]+)(?::([^}]+))?\}/',
            static function (array $m) use (&$names): string {
                $names[] = $m[1];
                $choices = $m[2] ?? null;

                return $choices === null
                    ? '([^/]+)'
                    : '(' . implode('|', array_map(static fn (string $c): string => preg_quote($c, '#'), explode('|', $choices))) . ')';
            },
            $pattern,
        );

        $this->routes[] = ['methods' => $methods, 'regex' => '#^' . $regex . '$#', 'names' => $names, 'handler' => $handler];
    }

    public function get(string $pattern, callable $handler): void
    {
        $this->add(['GET', 'HEAD'], $pattern, $handler);
    }

    /**
     * @return array{status: 'found', handler: callable, params: array<string, string>}
     *        |array{status: 'method_not_allowed', allowed: list<string>}
     *        |array{status: 'not_found'}
     */
    public function match(string $method, string $path): array
    {
        $allowed = [];
        foreach ($this->routes as $route) {
            if (preg_match($route['regex'], $path, $m) !== 1) {
                continue;
            }
            if (!in_array($method, $route['methods'], true)) {
                array_push($allowed, ...$route['methods']);
                continue;
            }
            $params = [];
            foreach ($route['names'] as $i => $name) {
                $params[$name] = $m[$i + 1];
            }

            return ['status' => 'found', 'handler' => $route['handler'], 'params' => $params];
        }

        return $allowed === []
            ? ['status' => 'not_found']
            : ['status' => 'method_not_allowed', 'allowed' => array_values(array_unique($allowed))];
    }
}
