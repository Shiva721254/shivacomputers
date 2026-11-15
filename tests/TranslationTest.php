<?php

declare(strict_types=1);

namespace ShivaAssist\Tests;

use PHPUnit\Framework\TestCase;
use ShivaAssist\Pages;

final class TranslationTest extends TestCase
{
    /** @return array<string, mixed> */
    private static function load(string $lang): array
    {
        return require dirname(__DIR__) . '/translations/' . $lang . '.php';
    }

    /**
     * Flattens to "path => type", where lists keep their length, so a missing card or FAQ item is detected too.
     * @param array<mixed> $data
     * @return array<string, string>
     */
    private static function shape(array $data, string $prefix = ''): array
    {
        $shape = [];
        foreach ($data as $key => $value) {
            $path = $prefix . $key;
            if (is_array($value)) {
                $shape[$path] = 'array(' . count($value) . ')';
                $shape += self::shape($value, $path . '.');
            } else {
                $shape[$path] = get_debug_type($value);
            }
        }

        return $shape;
    }

    public function testDutchAndEnglishHaveExactlyTheSameStructure(): void
    {
        $nl = self::shape(self::load('nl'));
        $en = self::shape(self::load('en'));

        self::assertSame([], array_keys(array_diff_key($nl, $en)), 'Only in Dutch');
        self::assertSame([], array_keys(array_diff_key($en, $nl)), 'Only in English');
        foreach ($nl as $path => $type) {
            self::assertSame($type, $en[$path], 'Different type or list length at ' . $path);
        }
    }

    public function testNoEmptyOrPlaceholderTexts(): void
    {
        foreach (['nl', 'en'] as $lang) {
            $data = self::load($lang);
            array_walk_recursive($data, static function (mixed $value) use ($lang): void {
                if (is_string($value)) {
                    self::assertNotSame('', trim($value), 'Empty text in ' . $lang);
                    self::assertDoesNotMatchRegularExpression('/\b(TODO|lorem|xxx)\b/i', $value);
                }
            });
        }
    }

    public function testEveryPageHasMetadataAndHeader(): void
    {
        foreach (['nl', 'en'] as $lang) {
            $pages = self::load($lang)['pages'];
            foreach (Pages::ALL as $template) {
                self::assertArrayHasKey($template, $pages, $lang);
                self::assertArrayHasKey('meta_title', $pages[$template]);
                self::assertArrayHasKey('meta_description', $pages[$template]);
                self::assertTrue(mb_strlen($pages[$template]['meta_description']) <= 170, "Meta description too long: $lang/$template");
                if ($template !== 'home') {
                    foreach (['crumb', 'eyebrow', 'title', 'lead'] as $key) {
                        self::assertArrayHasKey($key, $pages[$template], "$lang/$template.$key");
                    }
                }
            }
        }
    }

    public function testDutchUsesTheFormalFormConsistently(): void
    {
        $text = json_encode(self::load('nl'), JSON_UNESCAPED_UNICODE);

        self::assertDoesNotMatchRegularExpression('/\b(je|jij|jouw)\b/iu', (string) $text, 'Use "u" and "uw" throughout');
    }
}
