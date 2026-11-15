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

    /** @return list<string> Every language with a translation file. */
    private static function languages(): array
    {
        return array_map(static fn (string $f): string => basename($f, '.php'), glob(dirname(__DIR__) . '/translations/*.php') ?: []);
    }

    public function testEveryLanguageHasExactlyTheSameStructureAsEnglish(): void
    {
        $reference = self::shape(self::load('en'));

        foreach (self::languages() as $lang) {
            $shape = self::shape(self::load($lang));
            self::assertSame([], array_keys(array_diff_key($reference, $shape)), 'Missing in ' . $lang);
            self::assertSame([], array_keys(array_diff_key($shape, $reference)), 'Extra in ' . $lang);
            foreach ($reference as $path => $type) {
                self::assertSame($type, $shape[$path], "Different type or list length at $path in $lang");
            }
        }
    }

    public function testConfiguredLanguagesAndTranslationFilesMatch(): void
    {
        $config = require dirname(__DIR__) . '/config/app.php';
        $files = self::languages();
        sort($files);
        $configured = $config['languages'];
        sort($configured);

        self::assertSame($files, $configured, 'Each configured language needs a translation file, and the reverse');
        self::assertTrue(in_array($config['default_language'], $config['languages'], true), 'Default language must be configured');
        self::assertSame('en', $config['default_language']);
    }

    public function testEachLanguageDescribesItself(): void
    {
        foreach (self::languages() as $lang) {
            $language = self::load($lang)['language'];
            self::assertTrue(preg_match('/^[a-z]{2}_[A-Z]{2}$/', $language['locale']) === 1, "Locale of $lang");
            self::assertNotSame('', $language['name']);
        }
    }

    public function testNoEmptyOrPlaceholderTexts(): void
    {
        foreach (self::languages() as $lang) {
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
        foreach (self::languages() as $lang) {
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
