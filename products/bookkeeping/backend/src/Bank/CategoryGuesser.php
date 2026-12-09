<?php

declare(strict_types=1);

namespace ScBms\Bank;

/**
 * A first guess of the category from well-known Dutch payee names, so the page is useful before
 * the owner sets anything. The owner's own choice (a rule) always wins over a guess.
 *
 * Matching is on whole words of the payee key: "ing bank" matches "ing", "booking" does not.
 */
final class CategoryGuesser
{
    private const KEYWORDS = [
        'software_hosting' => ['strato', 'transip', 'hostinger', 'github', 'jetbrains', 'adobe', 'microsoft', 'dropbox', 'openai', 'anthropic', 'cloudflare', 'mijndomein', 'versio'],
        'telecom_internet' => ['kpn', 'vodafone', 'odido', 't mobile', 'ziggo', 'tele', 'simyo', 'lebara', 'youfone', 'delta fiber'],
        'hardware' => ['coolblue', 'mediamarkt', 'alternate', 'azerty', 'megekko', 'informatique', 'centralpoint'],
        'office_supplies' => ['ikea', 'action', 'hema', 'staples', 'viking', 'office centre'],
        'vehicle_travel' => ['shell', 'bp', 'esso', 'tango', 'tinq', 'texaco', 'total', 'ns', 'gvb', 'ret', 'arriva', 'connexxion', 'q park', 'parkmobile', 'yellowbrick', 'anwb'],
        'insurance' => ['centraal beheer', 'interpolis', 'nationale nederlanden', 'ohra', 'unive', 'fbto', 'zilveren kruis', 'cz', 'menzis', 'vgz', 'ditzo', 'allianz', 'aegon', 'achmea', 'zekur'],
        'bank_fees' => ['ing', 'rabobank', 'abn amro', 'bunq', 'knab', 'triodos', 'sns', 'asn', 'regiobank'],
        'taxes' => ['belastingdienst', 'gemeente', 'waterschap', 'kvk', 'kamer van koophandel'],
        'food_groceries' => ['albert heijn', 'jumbo', 'lidl', 'aldi', 'plus', 'dirk', 'coop', 'spar', 'vomar', 'hoogvliet', 'thuisbezorgd'],
        'housing_utilities' => ['vattenfall', 'eneco', 'essent', 'greenchoice', 'budget energie', 'vitens', 'evides', 'pwn', 'brabant water'],
        'media_entertainment' => ['netflix', 'spotify', 'disney', 'videoland', 'youtube', 'hbo', 'viaplay'],
        'education' => ['udemy', 'coursera', 'inholland', 'pluralsight'],
    ];

    public function guess(string $payeeKey): ?SpendingCategory
    {
        $padded = " {$payeeKey} ";
        foreach (self::KEYWORDS as $category => $words) {
            if ($this->containsAnyWord($padded, $words)) {
                return SpendingCategory::from($category);
            }
        }
        return null;
    }

    /** @param list<string> $words */
    private function containsAnyWord(string $padded, array $words): bool
    {
        foreach ($words as $word) {
            if (str_contains($padded, " {$word} ")) {
                return true;
            }
        }
        return false;
    }
}
