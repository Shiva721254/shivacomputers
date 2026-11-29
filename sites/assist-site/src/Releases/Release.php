<?php

declare(strict_types=1);

namespace ShivaAssist\Releases;

/**
 * One published build of the Shiva Assist desktop application.
 * Constructed only through fromArray(), which validates every field, so an invalid
 * release can never reach the download page or the update API.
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
     * @param list<string> $allowedHosts
     */
    public static function fromArray(array $data, array $allowedHosts): self
    {
        return new self(
            self::version($data),
            self::channel($data),
            self::published($data),
            self::text($data, 'minimumWindows'),
            self::architectures($data),
            self::downloadUrl($data, $allowedHosts),
            self::sha256($data),
            self::sizeBytes($data),
            self::notesMap($data),
        );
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
        if (preg_match('/^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$/', $version) !== 1) {
            throw new InvalidReleaseData('Version must be semantic, e.g. 1.2.3 or 1.2.3-preview.1: ' . $version);
        }

        return $version;
    }

    /** @param array<string, mixed> $data */
    private static function channel(array $data): string
    {
        $channel = self::text($data, 'channel');
        if (!in_array($channel, self::CHANNELS, true)) {
            throw new InvalidReleaseData('Unknown channel: ' . $channel);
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
     */
    private static function downloadUrl(array $data, array $allowedHosts): string
    {
        $url = self::text($data, 'downloadUrl');
        $host = parse_url($url, PHP_URL_HOST);
        $hasCredentials = parse_url($url, PHP_URL_USER) !== null;
        if (parse_url($url, PHP_URL_SCHEME) !== 'https' || !is_string($host) || $hasCredentials
            || !in_array(strtolower($host), $allowedHosts, true)) {
            throw new InvalidReleaseData('Download URL must use HTTPS on an allowed host: ' . $url);
        }

        return $url;
    }

    /** @param array<string, mixed> $data */
    private static function sha256(array $data): string
    {
        $sha256 = strtolower(self::text($data, 'sha256'));
        if (preg_match('/^[0-9a-f]{64}$/', $sha256) !== 1) {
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
            || !is_string($lang) || preg_match('/^[a-z]{2}$/', $lang) !== 1;
        if (!is_array($notes) || array_filter($notes, $invalid, ARRAY_FILTER_USE_BOTH) !== []) {
            throw new InvalidReleaseData('notes must map two-letter language codes to non-empty text');
        }

        return $notes;
    }
}
