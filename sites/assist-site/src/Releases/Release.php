<?php

declare(strict_types=1);

namespace ShivaAssist\Releases;

/**
 * One published build of the Shiva Assist desktop application.
 * Constructed only through fromArray(), which validates every field, so an invalid
 * release can never reach the download page or the update API. Error messages never
 * repeat manifest values, so a mistyped URL with credentials cannot end up in a log.
 *
 * Contracts (see docs/RELEASE-DISTRIBUTION.md):
 *   catalogue entry  shiva.assist.releases/1.0  (data/releases.json, read by JsonReleaseRepository)
 *   public API body  shiva.assist.release/1.0   (API_SCHEMA, produced by toArray())
 */
final class Release
{
    public const CHANNELS = ['stable', 'preview'];
    public const ARCHITECTURES = ['x64', 'arm64'];
    public const API_SCHEMA = 'shiva.assist.release/1.0';

    /**
     * SemVer 2.0.0 (https://semver.org/#backusnaur-form-grammar-for-valid-semver-versions) without
     * build metadata: "+build" has no precedence, so it would make two entries indistinguishable.
     */
    private const SEMVER = '/^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)'
        . '(?:-(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*)?$/D';
    private const MAX_VERSION_LENGTH = 64;
    private const MAX_URL_LENGTH = 2048;

    /** Path segments of unreserved characters only: no percent-encoding, backslash, space or empty segment. */
    private const URL_PATH = '#^(?:/[A-Za-z0-9._~-]+)+$#D';
    private const DOT_SEGMENT = '#/\.\.?(?:/|$)#D';

    /** @param list<string> $architectures @param array<string, string> $notes */
    private function __construct(
        public readonly string $version,
        public readonly string $channel,
        public readonly \DateTimeImmutable $published,
        public readonly string $minimumWindows,
        public readonly array $architectures,
        public readonly string $downloadUrl,
        public readonly string $sha256,
        public readonly int $sizeBytes,
        public readonly array $notes,
    ) {
    }

    /**
     * @param array<string, mixed> $data
     * @param list<string> $allowedHosts exact, lower-case host names
     * @param list<string>|null $pathPrefixes allowed path prefixes, each ending in "/"; null = no path policy configured
     */
    public static function fromArray(array $data, array $allowedHosts, ?array $pathPrefixes = null): self
    {
        return new self(
            self::version($data),
            self::channel($data),
            self::published($data),
            self::text($data, 'minimumWindows'),
            self::architectures($data),
            self::downloadUrl($data, $allowedHosts, $pathPrefixes),
            self::sha256($data),
            self::sizeBytes($data),
            self::notesMap($data),
        );
    }

    /**
     * SemVer 2.0.0 precedence (section 11) of two versions that passed validation.
     * PHP's version_compare() orders pre-release words differently ("1.0.0-zeta" before "1.0.0-alpha").
     *
     * @return int<-1, 1>
     */
    public static function compareVersions(string $a, string $b): int
    {
        [$coreA, $preA] = array_pad(explode('-', $a, 2), 2, null);
        [$coreB, $preB] = array_pad(explode('-', $b, 2), 2, null);
        $core = self::compareIdentifiers(explode('.', (string) $coreA), explode('.', (string) $coreB));
        if ($core !== 0 || $preA === $preB) {
            return $core;
        }
        if ($preA === null || $preB === null) {
            return $preA === null ? 1 : -1;
        }

        return self::compareIdentifiers(explode('.', $preA), explode('.', $preB));
    }

    public function notes(string $lang): ?string
    {
        return $this->notes[$lang] ?? null;
    }

    public function sizeLabel(): string
    {
        return number_format($this->sizeBytes / 1048576, 1) . ' MB';
    }

    /** @return array<string, mixed> Public representation, used by the update API. */
    public function toArray(): array
    {
        return [
            'version' => $this->version,
            'channel' => $this->channel,
            'published' => $this->published->format('Y-m-d'),
            'minimumWindows' => $this->minimumWindows,
            'architectures' => $this->architectures,
            'downloadUrl' => $this->downloadUrl,
            'sha256' => $this->sha256,
            'sizeBytes' => $this->sizeBytes,
            'notes' => (object) $this->notes,
        ];
    }

    /** @param array<string, mixed> $data */
    private static function text(array $data, string $key): string
    {
        $value = $data[$key] ?? null;
        if (!is_string($value) || trim($value) === '') {
            throw new InvalidReleaseData(sprintf('Field "%s" must be a non-empty string', $key));
        }

        return $value;
    }

    /** @param array<string, mixed> $data */
    private static function version(array $data): string
    {
        $version = self::text($data, 'version');
        if (strlen($version) > self::MAX_VERSION_LENGTH || preg_match(self::SEMVER, $version) !== 1) {
            throw new InvalidReleaseData('Version must be SemVer 2.0.0 without build metadata, e.g. 1.2.3 or 1.2.3-preview.1');
        }

        return $version;
    }

    /** @param array<string, mixed> $data */
    private static function channel(array $data): string
    {
        $channel = self::text($data, 'channel');
        if (!in_array($channel, self::CHANNELS, true)) {
            throw new InvalidReleaseData('Channel must be one of: ' . implode(', ', self::CHANNELS));
        }

        return $channel;
    }

    /** @param array<string, mixed> $data */
    private static function published(array $data): \DateTimeImmutable
    {
        $text = self::text($data, 'published');
        $published = \DateTimeImmutable::createFromFormat('!Y-m-d', $text);
        if ($published === false || $published->format('Y-m-d') !== $text) {
            throw new InvalidReleaseData('Published must be a real date in YYYY-MM-DD format');
        }

        return $published;
    }

    /**
     * @param array<string, mixed> $data
     * @param list<string> $allowedHosts
     * @param list<string>|null $pathPrefixes
     */
    private static function downloadUrl(array $data, array $allowedHosts, ?array $pathPrefixes): string
    {
        $url = self::text($data, 'downloadUrl');
        [$host, $path] = self::urlParts($url);
        if (!in_array($host, $allowedHosts, true)) {
            throw new InvalidReleaseData('Download URL host is not on the allowed list');
        }
        if (preg_match(self::URL_PATH, $path) !== 1 || preg_match(self::DOT_SEGMENT, $path) === 1) {
            throw new InvalidReleaseData('Download URL path must be canonical: plain segments, no encoding or dot segments');
        }
        if ($pathPrefixes !== null && !self::hasPrefix($path, $pathPrefixes)) {
            throw new InvalidReleaseData('Download URL path is outside the approved download folders');
        }

        return $url;
    }

    /**
     * Splits https://host/path and refuses everything else: the URL must equal its own
     * reassembly, so credentials, ports (even empty), queries and fragments cannot hide in it.
     *
     * @return array{string, string}
     */
    private static function urlParts(string $url): array
    {
        $parts = strlen($url) <= self::MAX_URL_LENGTH ? parse_url($url) : false;
        $host = is_array($parts) && is_string($parts['host'] ?? null) ? $parts['host'] : '';
        $path = is_array($parts) && is_string($parts['path'] ?? null) ? $parts['path'] : '';
        if ($host === '' || $url !== 'https://' . $host . $path) {
            throw new InvalidReleaseData('Download URL must be https://host/path without credentials, port, query or fragment');
        }

        return [$host, $path];
    }

    /** @param list<string> $prefixes */
    private static function hasPrefix(string $path, array $prefixes): bool
    {
        foreach ($prefixes as $prefix) {
            if (str_ends_with($prefix, '/') && str_starts_with($path, $prefix)) {
                return true;
            }
        }

        return false;
    }

    /** @param array<string, mixed> $data */
    private static function sha256(array $data): string
    {
        $sha256 = strtolower(self::text($data, 'sha256'));
        if (preg_match('/^[0-9a-f]{64}$/D', $sha256) !== 1) {
            throw new InvalidReleaseData('SHA-256 must be 64 hexadecimal characters');
        }

        return $sha256;
    }

    /** @param array<string, mixed> $data */
    private static function sizeBytes(array $data): int
    {
        $size = $data['sizeBytes'] ?? null;
        if (!is_int($size) || $size <= 0) {
            throw new InvalidReleaseData('sizeBytes must be a positive integer');
        }

        return $size;
    }

    /**
     * @param array<string, mixed> $data
     * @return list<string>
     */
    private static function architectures(array $data): array
    {
        $list = $data['architectures'] ?? null;
        if (!is_array($list) || $list === [] || !array_is_list($list)
            || count(array_filter($list, 'is_string')) !== count($list)
            || array_diff($list, self::ARCHITECTURES) !== [] || count(array_unique($list)) !== count($list)) {
            throw new InvalidReleaseData('architectures must list x64 and/or arm64, each at most once');
        }

        return $list;
    }

    /**
     * @param array<string, mixed> $data
     * @return array<string, string>
     */
    private static function notesMap(array $data): array
    {
        $notes = $data['notes'] ?? [];
        $invalid = static fn (mixed $text, int|string $lang): bool => !is_string($text) || trim($text) === ''
            || !is_string($lang) || preg_match('/^[a-z]{2}$/D', $lang) !== 1;
        if (!is_array($notes) || array_filter($notes, $invalid, ARRAY_FILTER_USE_BOTH) !== []) {
            throw new InvalidReleaseData('notes must map two-letter language codes to non-empty text');
        }

        return $notes;
    }

    /** @param list<string> $a @param list<string> $b */
    private static function compareIdentifiers(array $a, array $b): int
    {
        foreach ($a as $i => $left) {
            if (!isset($b[$i])) {
                return 1;
            }
            $result = self::compareIdentifier($left, $b[$i]);
            if ($result !== 0) {
                return $result;
            }
        }

        return count($a) <=> count($b);
    }

    /** Numeric identifiers compare as numbers (as strings, so no integer overflow) and rank below alphanumeric ones. */
    private static function compareIdentifier(string $a, string $b): int
    {
        $numericA = ctype_digit($a);
        $numericB = ctype_digit($b);
        if ($numericA && $numericB) {
            return (strlen($a) <=> strlen($b)) ?: (strcmp($a, $b) <=> 0);
        }
        if ($numericA !== $numericB) {
            return $numericA ? -1 : 1;
        }

        return strcmp($a, $b) <=> 0;
    }
}
