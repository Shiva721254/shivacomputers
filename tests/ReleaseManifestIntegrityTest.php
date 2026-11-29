<?php

declare(strict_types=1);

namespace ShivaAssist\Tests;

use PHPUnit\Framework\Attributes\DataProvider;
use PHPUnit\Framework\TestCase;
use ShivaAssist\Releases\InvalidReleaseData;
use ShivaAssist\Releases\JsonReleaseRepository;
use ShivaAssist\Releases\Release;

/**
 * Integrity of the shipped catalogue (data/releases.json, shiva.assist.releases/1.0)
 * and of manifest-level rules that a single release cannot check on its own.
 * See docs/RELEASE-DISTRIBUTION.md.
 */
final class ReleaseManifestIntegrityTest extends TestCase
{
    private const HOSTS = ['assist.shivacomputers.nl'];

    /** @var list<string> */
    private array $tempFiles = [];

    protected function tearDown(): void
    {
        foreach ($this->tempFiles as $file) {
            @unlink($file);
        }
    }

    public function testShippedManifestDeclaresTheCatalogueSchema(): void
    {
        $data = json_decode((string) file_get_contents(self::shippedManifest()), true, 16, JSON_THROW_ON_ERROR);

        self::assertSame(JsonReleaseRepository::SCHEMA, $data['schema']);
        self::assertIsList($data['releases']);
    }

    public function testEveryShippedReleaseIsValidForTheConfiguredHosts(): void
    {
        $config = require dirname(__DIR__) . '/config/app.php';
        $releases = (new JsonReleaseRepository(self::shippedManifest(), $config['download_hosts']))->all();

        foreach ($releases as $release) {
            self::assertContains($release->channel, Release::CHANNELS);
            self::assertMatchesRegularExpression('/^[0-9a-f]{64}$/', $release->sha256);
        }
        self::assertCount(count(self::shippedEntries()), $releases);
    }

    public function testShippedReleasesHaveEnglishAndDutchNotes(): void
    {
        $config = require dirname(__DIR__) . '/config/app.php';
        foreach ((new JsonReleaseRepository(self::shippedManifest(), $config['download_hosts']))->all() as $release) {
            self::assertNotNull($release->notes('en'), $release->version . ' needs English notes');
            self::assertNotNull($release->notes('nl'), $release->version . ' needs Dutch notes');
        }
        self::assertTrue(true);
    }

    public function testDuplicateVersionIsRejected(): void
    {
        $entry = self::entry('1.0.0');

        $this->expectException(InvalidReleaseData::class);
        $this->expectExceptionMessage('listed more than once');
        $this->repository(['schema' => JsonReleaseRepository::SCHEMA, 'releases' => [$entry, $entry]])->all();
    }

    /** @return array<string, array{array<string, mixed>}> */
    public static function badManifests(): array
    {
        return [
            'wrong schema' => [['schema' => 'shiva.assist.release/1.0', 'releases' => []]],
            'missing schema' => [['releases' => []]],
            'releases as map' => [['schema' => JsonReleaseRepository::SCHEMA, 'releases' => ['a' => self::entry('1.0.0')]]],
            'entry not an object' => [['schema' => JsonReleaseRepository::SCHEMA, 'releases' => ['1.0.0']]],
        ];
    }

    /** @param array<string, mixed> $manifest */
    #[DataProvider('badManifests')]
    public function testMalformedManifestIsRejected(array $manifest): void
    {
        $this->expectException(InvalidReleaseData::class);
        $this->repository($manifest)->all();
    }

    public function testDistinctVersionsAreAccepted(): void
    {
        $manifest = ['schema' => JsonReleaseRepository::SCHEMA, 'releases' => [self::entry('1.0.0'), self::entry('1.0.1')]];

        self::assertSame('1.0.1', $this->repository($manifest)->latest('stable')?->version);
    }

    private static function shippedManifest(): string
    {
        return dirname(__DIR__) . '/data/releases.json';
    }

    /** @return list<mixed> */
    private static function shippedEntries(): array
    {
        return json_decode((string) file_get_contents(self::shippedManifest()), true, 16, JSON_THROW_ON_ERROR)['releases'];
    }

    /** @return array<string, mixed> */
    private static function entry(string $version): array
    {
        return [
            'version' => $version, 'channel' => 'stable', 'published' => '2027-03-01', 'minimumWindows' => '10.0.19045',
            'architectures' => ['x64'], 'downloadUrl' => 'https://assist.shivacomputers.nl/files/ShivaAssistSetup-' . $version . '.exe',
            'sha256' => str_repeat('a', 64), 'sizeBytes' => 1048576, 'notes' => ['en' => 'Notes', 'nl' => 'Notities'],
        ];
    }

    /** @param array<string, mixed> $manifest */
    private function repository(array $manifest): JsonReleaseRepository
    {
        $file = (string) tempnam(sys_get_temp_dir(), 'sas-manifest-');
        $this->tempFiles[] = $file;
        file_put_contents($file, json_encode($manifest, JSON_THROW_ON_ERROR));

        return new JsonReleaseRepository($file, self::HOSTS);
    }
}
