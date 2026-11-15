<?php

declare(strict_types=1);

namespace ShivaAssist\Releases;

/**
 * One published build of the Shiva Assist desktop application.
 * Constructed only through fromArray(), which validates every field, so an invalid
 * release can never reach the download page or the update API.
 */
final class Release
{
    public const CHANNELS = ['stable', 'preview'];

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
        $string = static function (string $key) use ($data): string {
            $value = $data[$key] ?? null;
            if (!is_string($value) || trim($value) === '') {
                throw new InvalidReleaseData(sprintf('Field "%s" must be a non-empty string', $key));
            }

            return $value;
        };

        $version = $string('version');
        if (preg_match('/^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$/', $version) !== 1) {
            throw new InvalidReleaseData('Version must be semantic, e.g. 1.2.3 or 1.2.3-preview.1: ' . $version);
        }

        $channel = $string('channel');
        if (!in_array($channel, self::CHANNELS, true)) {
            throw new InvalidReleaseData('Unknown channel: ' . $channel);
        }

        $published = \DateTimeImmutable::createFromFormat('!Y-m-d', $string('published'));
        if ($published === false) {
            throw new InvalidReleaseData('Published must be a date in YYYY-MM-DD format');
        }

        $url = $string('downloadUrl');
        $host = parse_url($url, PHP_URL_HOST);
        if (parse_url($url, PHP_URL_SCHEME) !== 'https' || !is_string($host) || !in_array(strtolower($host), $allowedHosts, true)) {
            throw new InvalidReleaseData('Download URL must use HTTPS on an allowed host: ' . $url);
        }

        $sha256 = strtolower($string('sha256'));
        if (preg_match('/^[0-9a-f]{64}$/', $sha256) !== 1) {
            throw new InvalidReleaseData('SHA-256 must be 64 hexadecimal characters');
        }

        $size = $data['sizeBytes'] ?? null;
        if (!is_int($size) || $size <= 0) {
            throw new InvalidReleaseData('sizeBytes must be a positive integer');
        }

        $architectures = $data['architectures'] ?? null;
        if (!is_array($architectures) || $architectures === [] || array_diff($architectures, ['x64', 'arm64']) !== []) {
            throw new InvalidReleaseData('architectures must list x64 and/or arm64');
        }

        $notes = $data['notes'] ?? [];
        if (!is_array($notes) || array_filter($notes, static fn ($n, $k): bool => !is_string($n) || !is_string($k), ARRAY_FILTER_USE_BOTH) !== []) {
            throw new InvalidReleaseData('notes must map language codes to text');
        }

        return new self($version, $channel, $published, $string('minimumWindows'), array_values($architectures), $url, $sha256, $size, $notes);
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
}
