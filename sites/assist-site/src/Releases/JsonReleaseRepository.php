<?php

declare(strict_types=1);

namespace ShivaAssist\Releases;

/**
 * Reads data/releases.json (schema shiva.assist.releases/1.0).
 *
 *   { "schema": "shiva.assist.releases/1.0", "releases": [ { "version": "1.0.0", ... } ] }
 *
 * The whole file is validated on first use: one bad entry makes every lookup fail,
 * so a mistake is noticed immediately instead of serving a half-valid manifest.
 * A version may appear only once, so "latest" can never be ambiguous.
 * A valid empty list is the normal state before the first release; an empty file is an error.
 */
final class JsonReleaseRepository implements ReleaseRepository
{
    public const SCHEMA = 'shiva.assist.releases/1.0';

    /** Largest manifest that is read (1 MiB). A bigger file is refused before it is decoded. */
    public const MAX_BYTES = 1048576;

    private const MAX_DEPTH = 16;

    /** @var list<Release>|null */
    private ?array $releases = null;

    /**
     * @param list<string> $allowedHosts
     * @param list<string>|null $pathPrefixes null until a download path policy is approved (see docs/RELEASE-DISTRIBUTION.md)
     */
    public function __construct(
        private readonly string $file,
        private readonly array $allowedHosts,
        private readonly ?array $pathPrefixes = null,
    ) {
    }

    public function latest(string $channel): ?Release
    {
        $latest = null;
        foreach ($this->all() as $release) {
            if ($release->channel === $channel && ($latest === null || Release::compareVersions($release->version, $latest->version) > 0)) {
                $latest = $release;
            }
        }

        return $latest;
    }

    /** @return list<Release> Every release in the manifest, after full validation. */
    public function all(): array
    {
        return $this->releases ??= $this->parse(self::decode($this->read()));
    }

    private function read(): string
    {
        if (!is_file($this->file) || !is_readable($this->file)) {
            throw new InvalidReleaseData('Release manifest not found: ' . basename($this->file));
        }
        self::assertWithinLimit(filesize($this->file));
        $content = file_get_contents($this->file, false, null, 0, self::MAX_BYTES + 1);
        self::assertWithinLimit($content === false ? false : strlen($content));
        if (trim((string) $content) === '') {
            throw new InvalidReleaseData('Release manifest is empty');
        }

        return (string) $content;
    }

    /** Checked on the file size and again on the bytes actually read, in case the file grew in between. */
    private static function assertWithinLimit(int|false $bytes): void
    {
        if ($bytes === false || $bytes > self::MAX_BYTES) {
            throw new InvalidReleaseData(sprintf('Release manifest cannot be read or exceeds %d bytes', self::MAX_BYTES));
        }
    }

    /** @return list<mixed> */
    private static function decode(string $content): array
    {
        try {
            $data = json_decode($content, true, self::MAX_DEPTH, JSON_THROW_ON_ERROR);
        } catch (\JsonException $e) {
            throw new InvalidReleaseData('Release manifest is not valid JSON: ' . $e->getMessage(), 0, $e);
        }
        if (!self::isCatalogue($data)) {
            throw new InvalidReleaseData('Release manifest must be an object declaring schema ' . self::SCHEMA . ' and a releases list');
        }

        return $data['releases'];
    }

    private static function isCatalogue(mixed $data): bool
    {
        return is_array($data)
            && !array_is_list($data)
            && ($data['schema'] ?? null) === self::SCHEMA
            && is_array($data['releases'] ?? null)
            && array_is_list($data['releases']);
    }

    /**
     * @param list<mixed> $entries
     * @return list<Release>
     */
    private function parse(array $entries): array
    {
        $releases = [];
        foreach ($entries as $i => $entry) {
            $release = $this->entry($i, $entry);
            if (isset($releases[$release->version])) {
                throw new InvalidReleaseData(sprintf('Release #%d: this version is listed more than once', $i));
            }
            $releases[$release->version] = $release;
        }

        return array_values($releases);
    }

    private function entry(int $index, mixed $entry): Release
    {
        if (!is_array($entry) || array_is_list($entry)) {
            throw new InvalidReleaseData(sprintf('Release #%d is not an object', $index));
        }

        try {
            return Release::fromArray($entry, $this->allowedHosts, $this->pathPrefixes);
        } catch (InvalidReleaseData $e) {
            throw new InvalidReleaseData(sprintf('Release #%d: %s', $index, $e->getMessage()), 0, $e);
        }
    }
}
