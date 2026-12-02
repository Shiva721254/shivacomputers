<?php

declare(strict_types=1);

namespace ScBms\Documents;

use RuntimeException;

/**
 * Stores receipts outside the web root, under a name made from their SHA-256, so a file is
 * never served directly and identical uploads are stored once. Bewaarplicht: 7 years.
 */
final class DocumentStorage
{
    public const MAX_BYTES = 10 * 1024 * 1024;
    public const TYPES = ['application/pdf' => 'pdf', 'image/jpeg' => 'jpg', 'image/png' => 'png', 'image/webp' => 'webp'];

    public function __construct(private readonly string $root)
    {
    }

    /** @return array{path: string, sha256: string, mime: string} */
    public function store(int $companyId, string $bytes): array
    {
        $mime = (new \finfo(FILEINFO_MIME_TYPE))->buffer($bytes) ?: '';
        if (!isset(self::TYPES[$mime])) {
            throw new \InvalidArgumentException('unsupported_type');
        }
        $sha = hash('sha256', $bytes);
        $path = sprintf('%d/%s.%s', $companyId, $sha, self::TYPES[$mime]);
        $this->write($path, $bytes);
        return ['path' => $path, 'sha256' => $sha, 'mime' => $mime];
    }

    public function read(string $path): string
    {
        $bytes = @file_get_contents($this->root . '/' . $path);
        if ($bytes === false) {
            throw new RuntimeException("Document missing: {$path}");
        }
        return $bytes;
    }

    private function write(string $path, string $bytes): void
    {
        $full = $this->root . '/' . $path;
        if (!is_dir(dirname($full)) && !mkdir(dirname($full), 0700, true) && !is_dir(dirname($full))) {
            throw new RuntimeException('Cannot create the documents folder.');
        }
        if (!is_file($full) && file_put_contents($full, $bytes) === false) {
            throw new RuntimeException('Cannot write the document.');
        }
    }

    /** Production keeps documents in scbms/shared/documents so they survive every release. */
    public static function defaultRoot(string $appRoot): string
    {
        $shared = dirname($appRoot, 2) . '/shared';
        return getenv('DOCUMENTS_PATH') ?: (is_dir($shared) ? $shared . '/documents' : $appRoot . '/storage/documents');
    }
}
