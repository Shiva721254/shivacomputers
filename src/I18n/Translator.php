<?php

declare(strict_types=1);

namespace ShivaAssist\I18n;

/**
 * Looks up text by dotted key ("hero.title") in translations/{lang}.php.
 * Values may be strings or arrays (lists of cards, steps, questions).
 */
final class Translator
{
    /** @var array<string, mixed> */
    private array $messages;

    public function __construct(private readonly string $language, string $directory)
    {
        $file = rtrim($directory, '/') . '/' . $language . '.php';
        if (!is_file($file)) {
            throw new \InvalidArgumentException('No translations for language: ' . $language);
        }
        $this->messages = require $file;
    }

    public function language(): string
    {
        return $this->language;
    }

    public function get(string $key): mixed
    {
        $value = $this->messages;
        foreach (explode('.', $key) as $part) {
            if (!is_array($value) || !array_key_exists($part, $value)) {
                throw new \OutOfBoundsException(sprintf('Missing translation "%s" for "%s"', $key, $this->language));
            }
            $value = $value[$part];
        }

        return $value;
    }

    /** Returns a string translation; fails loudly when the key holds a list. */
    public function text(string $key): string
    {
        $value = $this->get($key);
        if (!is_string($value)) {
            throw new \UnexpectedValueException(sprintf('Translation "%s" is not a string', $key));
        }

        return $value;
    }
}
