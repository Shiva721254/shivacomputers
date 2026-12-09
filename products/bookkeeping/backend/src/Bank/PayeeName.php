<?php

declare(strict_types=1);

namespace ScBms\Bank;

/**
 * Turns the many spellings of one payee into a single grouping key.
 * "STRATO AG", "Strato AG " and "strato ag 12345" all become "strato ag".
 */
final class PayeeName
{
    private const LEGAL_SUFFIXES = ['bv', 'nv', 'vof', 'gmbh', 'ltd', 'inc', 'sarl', 'sa'];
    private const FALLBACK_WORDS = 3;

    public static function key(string $counterparty, string $iban, string $description): string
    {
        $name = self::normalise($counterparty);
        if ($name !== '') {
            return $name;
        }
        if (trim($iban) !== '') {
            return strtoupper(str_replace(' ', '', $iban));
        }
        $words = array_slice(explode(' ', self::normalise($description)), 0, self::FALLBACK_WORDS);
        return trim(implode(' ', $words));
    }

    private static function normalise(string $text): string
    {
        $plain = (string) preg_replace('/[^\p{L}]+/u', ' ', str_replace('.', '', mb_strtolower($text)));
        $words = array_values(array_filter(explode(' ', $plain), static fn (string $w): bool => $w !== ''));
        while (count($words) > 1 && in_array(end($words), self::LEGAL_SUFFIXES, true)) {
            array_pop($words);
        }
        return implode(' ', $words);
    }
}
