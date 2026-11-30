<?php

declare(strict_types=1);

namespace ScBms\Framework;

/** Runs numbered .sql files once each, in order, and remembers which ran. */
final class Migrator
{
    public function __construct(private readonly Database $db, private readonly string $directory)
    {
    }

    /** @return list<string> names of the migrations that ran now */
    public function migrate(): array
    {
        $this->ensureTable();
        $done = $this->db->pdo()->query('SELECT name FROM schema_migrations')->fetchAll(\PDO::FETCH_COLUMN);
        $ran = [];
        foreach ($this->pendingFiles($done) as $file) {
            $this->runFile($file);
            $ran[] = basename($file);
        }
        return $ran;
    }

    private function ensureTable(): void
    {
        $this->db->pdo()->exec('CREATE TABLE IF NOT EXISTS schema_migrations (name VARCHAR(190) PRIMARY KEY, ran_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP) ENGINE=InnoDB');
    }

    /**
     * @param list<string> $done
     * @return list<string>
     */
    private function pendingFiles(array $done): array
    {
        $files = glob($this->directory . '/*.sql') ?: [];
        sort($files);
        return array_values(array_filter($files, fn (string $f) => !in_array(basename($f), $done, true)));
    }

    private function runFile(string $file): void
    {
        $pdo = $this->db->pdo();
        $pdo->exec((string) file_get_contents($file));
        $pdo->prepare('INSERT INTO schema_migrations (name) VALUES (?)')->execute([basename($file)]);
    }
}
