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
 */
final class JsonReleaseRepository implements ReleaseRepository
{
    public const SCHEMA = 'shiva.assist.releases/1.0';

    /** @var list<Release>|null */
    private ?array $releases = null;

    /** @param list<string> $allowedHosts */
    public function __construct(private readonly string $file, private readonly array $allowedHosts)
    {
    }

    public function latest(string $channel): ?Release
    {
        $latest = null;
        foreach ($this->all() as $release) {
            if ($release->channel === $channel && ($latest === null || version_compare($release->version, $latest->version, '>'))) {
                $latest = $release;
            }
        }

        return $latest;
    }

    /** @return list<Release> Every release in the manifest, after full validation. */
    public function all(): array
    {
        return $this->releases ??= $this->parse($this->decode());
    }

    /** @return array<string, mixed> */
    private function decode(): array
    {
        if (!is_file($this->file)) {
            throw new InvalidReleaseData('Release manifest not found: ' . basename($this->file));
        }

        try {
            $data = json_decode((string) file_get_contents($this->file), true, 16, JSON_THROW_ON_ERROR);
        } catch (\JsonException $e) {
            throw new InvalidReleaseData('Release manifest is not valid JSON: ' . $e->getMessage(), 0, $e);
        }

        if (!is_array($data) || ($data['schema'] ?? null) !== self::SCHEMA || !is_array($data['releases'] ?? null)
            || !array_is_list($data['releases'])) {
            throw new InvalidReleaseData('Release manifest must declare schema ' . self::SCHEMA . ' and a releases list');
        }

        return $data;
    }

    /**
     * @param array<string, mixed> $data
     * @return list<Release>
     */
    private function parse(array $data): array
    {
        $releases = [];
        foreach ($data['releases'] as $i => $entry) {
            $release = $this->entry($i, $entry);
            if (isset($releases[$release->version])) {
                throw new InvalidReleaseData(sprintf('Release #%d: version %s is listed more than once', $i, $release->version));
            }
            $releases[$release->version] = $release;
        }

        return array_values($releases);
    }

    private function entry(int $index, mixed $entry): Release
    {
        if (!is_array($entry)) {
            throw new InvalidReleaseData(sprintf('Release #%d is not an object', $index));
        }

        try {
            return Release::fromArray($entry, $this->allowedHosts);
        } catch (InvalidReleaseData $e) {
            throw new InvalidReleaseData(sprintf('Release #%d: %s', $index, $e->getMessage()), 0, $e);
        }
    }
}
