<?php

declare(strict_types=1);

namespace ShivaAssist\Tests;

use PHPUnit\Framework\Attributes\DataProvider;
use PHPUnit\Framework\TestCase;
use ShivaAssist\Releases\InvalidReleaseData;
use ShivaAssist\Releases\JsonReleaseRepository;
use ShivaAssist\Releases\Release;

final class ReleaseTest extends TestCase
{
    use TestSupport;

    private const HOSTS = ['assist.shivacomputers.nl'];

    /** @return array<string, mixed> */
    private static function valid(): array
    {
        return [
            'version' => '1.0.0', 'channel' => 'stable', 'published' => '2027-03-01', 'minimumWindows' => '10.0.19045',
            'architectures' => ['x64'], 'downloadUrl' => 'https://assist.shivacomputers.nl/files/setup.exe',
            'sha256' => str_repeat('A', 64), 'sizeBytes' => 1048576, 'notes' => ['en' => 'First'],
        ];
    }

    public function testValidReleaseIsAccepted(): void
    {
        $release = Release::fromArray(self::valid(), self::HOSTS);

        self::assertSame('1.0.0', $release->version);
        self::assertSame(str_repeat('a', 64), $release->sha256, 'Checksum is normalised to lower case');
        self::assertSame('1.0 MB', $release->sizeLabel());
        self::assertSame('First', $release->notes('en'));
        self::assertNull($release->notes('nl'));
    }

    /** @return array<string, array{string, mixed}> */
    public static function invalidFields(): array
    {
        return [
            'version not semantic' => ['version', '1.0'],
            'unknown channel' => ['channel', 'beta'],
            'bad date' => ['published', '01-03-2027'],
            'plain http' => ['downloadUrl', 'http://assist.shivacomputers.nl/setup.exe'],
            'foreign host' => ['downloadUrl', 'https://evil.example.com/setup.exe'],
            'look-alike host' => ['downloadUrl', 'https://assist.shivacomputers.nl.evil.com/setup.exe'],
            'short checksum' => ['sha256', 'abc'],
            'non-hex checksum' => ['sha256', str_repeat('g', 64)],
            'zero size' => ['sizeBytes', 0],
            'size as string' => ['sizeBytes', '100'],
            'unknown architecture' => ['architectures', ['x86']],
            'no architecture' => ['architectures', []],
            'empty minimum Windows' => ['minimumWindows', ' '],
            'impossible date' => ['published', '2027-02-30'],
            'credentials in URL' => ['downloadUrl', 'https://user:pass@assist.shivacomputers.nl/setup.exe'],
            'duplicate architecture' => ['architectures', ['x64', 'x64']],
            'architecture as map' => ['architectures', ['a' => 'x64']],
            'nested architecture' => ['architectures', [['x64']]],
            'note language not a code' => ['notes', ['english' => 'First']],
            'empty note' => ['notes', ['en' => ' ']],
        ];
    }

    #[DataProvider('invalidFields')]
    public function testInvalidFieldsAreRejected(string $field, mixed $value): void
    {
        $data = self::valid();
        $data[$field] = $value;

        $this->expectException(InvalidReleaseData::class);
        Release::fromArray($data, self::HOSTS);
    }

    public function testRepositoryReturnsTheNewestVersionPerChannel(): void
    {
        $repository = new JsonReleaseRepository(self::fixture('releases-valid'), self::HOSTS);

        self::assertSame('1.2.0', $repository->latest('stable')?->version);
        self::assertSame('1.10.0-preview.1', $repository->latest('preview')?->version);
    }

    public function testApiRepresentationCarriesEveryContractField(): void
    {
        $data = Release::fromArray(self::valid(), self::HOSTS)->toArray();

        self::assertSame(
            ['version', 'channel', 'published', 'minimumWindows', 'architectures', 'downloadUrl', 'sha256', 'sizeBytes', 'notes'],
            array_keys($data),
        );
        self::assertSame('2027-03-01', $data['published']);
    }

    public function testEmptyManifestHasNoRelease(): void
    {
        self::assertNull((new JsonReleaseRepository(self::fixture('releases-empty'), self::HOSTS))->latest('stable'));
    }

    /** @return array<string, array{string}> */
    public static function badManifests(): array
    {
        return ['broken JSON' => ['releases-broken'], 'disallowed host' => ['releases-bad-host'], 'missing file' => ['does-not-exist']];
    }

    #[DataProvider('badManifests')]
    public function testBadManifestsFailLoudly(string $name): void
    {
        $this->expectException(InvalidReleaseData::class);
        (new JsonReleaseRepository(self::fixture($name), self::HOSTS))->latest('stable');
    }

    public function testShippedManifestIsValid(): void
    {
        $config = require dirname(__DIR__) . '/config/app.php';
        $repository = new JsonReleaseRepository(dirname(__DIR__) . '/data/releases.json', $config['download_hosts']);

        foreach (Release::CHANNELS as $channel) {
            $repository->latest($channel);
        }
        self::assertTrue(true);
    }

    public function testDownloadPageShowsComingSoonWithoutARelease(): void
    {
        $body = self::request('GET', '/en/download')->body;

        self::assertStringContainsString('Not available yet', $body);
        self::assertStringNotContainsString('.exe"', $body);
    }

    public function testDownloadPageOffersTheLatestStableRelease(): void
    {
        $body = self::request('GET', '/nl/download', ['releases_file' => self::fixture('releases-valid')])->body;

        self::assertStringContainsString('href="https://assist.shivacomputers.nl/files/ShivaAssistSetup-1.2.0.exe"', $body);
        self::assertStringContainsString('Download versie 1.2.0', $body);
        self::assertStringContainsString(str_repeat('a', 64), $body);
        self::assertStringContainsString('Sneller scannen.', $body);
        self::assertStringContainsString('1.10.0-preview.1', $body);
        self::assertStringNotContainsString('Nog niet beschikbaar', $body);
    }
}
