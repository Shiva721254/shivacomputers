<?php

declare(strict_types=1);

namespace ShivaRescue\Tests;

use PHPUnit\Framework\TestCase;

/** Dutch and English must always have the same keys and the same list lengths. */
final class TranslationTest extends TestCase
{
    public function testLanguagesHaveIdenticalStructure(): void
    {
        $dir = dirname(__DIR__) . '/translations';
        $nl = require $dir . '/nl.php';
        $en = require $dir . '/en.php';

        self::assertSame($this->shape($nl), $this->shape($en));
    }

    public function testNoTranslationIsEmpty(): void
    {
        $dir = dirname(__DIR__) . '/translations';
        foreach (['nl', 'en'] as $lang) {
            $messages = require $dir . '/' . $lang . '.php';
            array_walk_recursive(
                $messages,
                static fn (mixed $value, int|string $key) => self::assertNotSame('', trim((string) $value), "Empty value for {$key} in {$lang}")
            );
        }
    }

    /** @return array<int|string, mixed> */
    private function shape(array $messages): array
    {
        $shape = [];
        foreach ($messages as $key => $value) {
            $shape[$key] = is_array($value) ? $this->shape($value) : 'string';
        }
        ksort($shape);

        return $shape;
    }
}
