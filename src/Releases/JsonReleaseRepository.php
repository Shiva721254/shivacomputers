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

    /** @return list<Release> */
    private function all(): array
    {
        if ($this->releases !== null) {
            return $this->releases;
        }

        if (!is_file($this->file)) {
            throw new InvalidReleaseData('Release manifest not found: ' . basename($this->file));
        }

        try {
            $data = json_decode((string) file_get_contents($this->file), true, 16, JSON_THROW_ON_ERROR);
        } catch (\JsonException $e) {
            throw new InvalidReleaseData('Release manifest is not valid JSON: ' . $e->getMessage(), 0, $e);
        }

        if (!is_array($data) || ($data['schema'] ?? null) !== self::SCHEMA || !is_array($data['releases'] ?? null)) {
            throw new InvalidReleaseData('Release manifest must declare schema ' . self::SCHEMA . ' and a releases list');
        }

        $releases = [];
        foreach ($data['releases'] as $i => $entry) {
            if (!is_array($entry)) {
                throw new InvalidReleaseData(sprintf('Release #%d is not an object', $i));
            }
            try {
                $releases[] = Release::fromArray($entry, $this->allowedHosts);
            } catch (InvalidReleaseData $e) {
                throw new InvalidReleaseData(sprintf('Release #%d: %s', $i, $e->getMessage()), 0, $e);
            }
        }

        return $this->releases = $releases;
    }
}
