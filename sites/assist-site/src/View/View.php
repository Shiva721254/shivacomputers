<?php

declare(strict_types=1);

namespace ShivaAssist\View;

/**
 * Renders views/pages/{page}.php inside views/layout.php.
 *
 * Every template receives these helpers:
 *   $e(string)            HTML-escape (use for all output)
 *   $icon(name)           inline SVG icon (views/partials/icon.php)
 *   $partial(name, data)  render views/partials/{name}.php with the shared data plus extra data
 */
final class View
{
    private ?\Closure $icon = null;

    public function __construct(private readonly string $directory)
    {
    }

    /** @param array<string, mixed> $data */
    public function page(string $page, array $data): string
    {
        $data = $this->withHelpers($data);
        $data['content'] = $this->capture('pages/' . $page, $data);

        return $this->capture('layout', $data);
    }

    /** @param array<string, mixed> $data */
    private function withHelpers(array $data): array
    {
        $data['e'] = static fn (string|int|float $value): string => htmlspecialchars((string) $value, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8');
        $data['icon'] = $this->icon ??= \Closure::fromCallable(require $this->directory . '/partials/icon.php');
        $data['partial'] = fn (string $name, array $extra = []): string => $this->capture('partials/' . $name, array_merge($data, $extra));

        return $data;
    }

    /**
     * Internal variables use a __ prefix so template data (e.g. $template) can never be shadowed by them.
     * @param array<string, mixed> $__data
     */
    private function capture(string $__template, array $__data): string
    {
        if (preg_match('#^[a-z0-9/-]+$#', $__template) !== 1) {
            throw new \InvalidArgumentException('Invalid template name: ' . $__template);
        }
        $__file = $this->directory . '/' . $__template . '.php';
        if (!is_file($__file)) {
            throw new \InvalidArgumentException('Unknown template: ' . $__template);
        }

        unset($__data['__file'], $__data['__data'], $__data['__template'], $__data['this']);
        extract($__data);
        ob_start();
        try {
            require $__file;
        } finally {
            $__output = (string) ob_get_clean();
        }

        return $__output;
    }
}
