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
            'build metadata' => ['version', '1.0.0+build.5'],
            'leading zero in core' => ['version', '01.0.0'],
            'leading zero in numeric pre-release' => ['version', '1.0.0-01'],
            'empty pre-release identifier' => ['version', '1.0.0-alpha..1'],
            'version with trailing newline' => ['version', "1.0.0\n"],
            'overlong version' => ['version', '1.0.0-' . str_repeat('a', 64)],
            'checksum with trailing newline' => ['sha256', str_repeat('a', 64) . "\n"],
            'explicit port' => ['downloadUrl', 'https://assist.shivacomputers.nl:8443/setup.exe'],
            'empty port' => ['downloadUrl', 'https://assist.shivacomputers.nl:/setup.exe'],
            'query string' => ['downloadUrl', 'https://assist.shivacomputers.nl/setup.exe?v=1'],
            'fragment' => ['downloadUrl', 'https://assist.shivacomputers.nl/setup.exe#x'],
            'user without password' => ['downloadUrl', 'https://user@assist.shivacomputers.nl/setup.exe'],
            'upper-case host' => ['downloadUrl', 'https://ASSIST.shivacomputers.nl/setup.exe'],
            'percent-encoding' => ['downloadUrl', 'https://assist.shivacomputers.nl/files/set%75p.exe'],
            'dot-dot segment' => ['downloadUrl', 'https://assist.shivacomputers.nl/files/../setup.exe'],
            'dot segment' => ['downloadUrl', 'https://assist.shivacomputers.nl/./setup.exe'],
            'empty path segment' => ['downloadUrl', 'https://assist.shivacomputers.nl/files//setup.exe'],
            'backslash in path' => ['downloadUrl', 'https://assist.shivacomputers.nl/files\\setup.exe'],
            'no path' => ['downloadUrl', 'https://assist.shivacomputers.nl'],
            'overlong URL' => ['downloadUrl', 'https://assist.shivacomputers.nl/' . str_repeat('a', 2048)],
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

    public function testErrorMessagesDoNotRepeatManifestValues(): void
    {
        $data = self::valid();
        $data['downloadUrl'] = 'https://user:s3cret@assist.shivacomputers.nl/setup.exe';

        try {
            Release::fromArray($data, self::HOSTS);
            self::fail('Expected the URL to be rejected');
        } catch (InvalidReleaseData $e) {
            self::assertStringNotContainsString('s3cret', $e->getMessage());
        }
    }

    public function testPathPrefixRestrictsTheDownloadFolder(): void
    {
        self::assertSame('1.0.0', Release::fromArray(self::valid(), self::HOSTS, ['/files/'])->version);

        $this->expectException(InvalidReleaseData::class);
        Release::fromArray(self::valid(), self::HOSTS, ['/releases/']);
    }

    public function testPathPrefixWithoutTrailingSlashMatchesNothing(): void
    {
        $this->expectException(InvalidReleaseData::class);
        Release::fromArray(self::valid(), self::HOSTS, ['/files']);
    }

    /** @return array<string, array{string, string, int}> */
    public static function precedence(): array
    {
        return [
            'patch' => ['1.0.1', '1.0.0', 1],
            'numeric not textual' => ['1.10.0', '1.9.0', 1],
            'release above pre-release' => ['1.0.0', '1.0.0-rc.1', 1],
            'pre-release words' => ['1.0.0-zeta', '1.0.0-alpha', 1],
            'numeric identifiers' => ['1.0.0-alpha.10', '1.0.0-alpha.2', 1],
            'numeric below alphanumeric' => ['1.0.0-alpha.1', '1.0.0-alpha.beta', -1],
            'more identifiers win' => ['1.0.0-alpha.1', '1.0.0-alpha', 1],
            'equal' => ['2.0.0-rc.1', '2.0.0-rc.1', 0],
            'beyond integer range' => ['1.0.0-99999999999999999999', '1.0.0-9999999999999999999', 1],
        ];
    }

    #[DataProvider('precedence')]
    public function testVersionsFollowSemVerPrecedence(string $a, string $b, int $expected): void
    {
        self::assertSame($expected, Release::compareVersions($a, $b));
        self::assertSame(-$expected, Release::compareVersions($b, $a));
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

    public function testHomePageSaysNotYetAvailableWhileThereIsNoRelease(): void
    {
        $body = self::request('GET', '/en', ['releases_file' => self::fixture('releases-empty')])->body;

        self::assertStringContainsString('Technician tool · internal use', $body);
        self::assertStringContainsString('Shiva Assist is currently used internally by Shiva Computers technicians', $body);
    }

    public function testHomePageSwitchesToAvailableOnceAStableReleaseIsPublished(): void
    {
        $body = self::request('GET', '/nl', ['releases_file' => self::fixture('releases-valid')])->body;

        self::assertStringContainsString('Beschikbaar · nu downloaden', $body);
        self::assertStringContainsString('Ja. Download de gratis installatie via de downloadpagina.', $body);
        self::assertStringNotContainsString('Technicus-tool · intern gebruik', $body);
        self::assertStringNotContainsString('Shiva Assist wordt momenteel intern gebruikt', $body);
    }
}
