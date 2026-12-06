<?php

declare(strict_types=1);

namespace ScBms\Backup;

use PDO;

/**
 * Writes the whole database as SQL (structure and rows) without needing mysqldump on the host.
 * Foreign key checks are off during import, so tables can be restored in any order.
 */
final class DatabaseDumper
{
    private const ROWS_PER_INSERT = 200;

    public function __construct(private readonly PDO $pdo)
    {
    }

    public function dump(): string
    {
        $sql = "-- SC-BMS backup " . gmdate('Y-m-d\TH:i:s\Z') . "\nSET NAMES utf8mb4;\nSET FOREIGN_KEY_CHECKS = 0;\n";
        foreach ($this->tables() as $table) {
            $sql .= $this->structure($table) . $this->rows($table);
        }
        return $sql . "SET FOREIGN_KEY_CHECKS = 1;\n";
    }

    /** @return list<string> */
    private function tables(): array
    {
        return $this->pdo->query("SHOW FULL TABLES WHERE Table_type = 'BASE TABLE'")->fetchAll(PDO::FETCH_COLUMN, 0);
    }

    private function structure(string $table): string
    {
        $create = $this->pdo->query('SHOW CREATE TABLE ' . $this->name($table))->fetch(PDO::FETCH_NUM)[1];
        return "\nDROP TABLE IF EXISTS {$this->name($table)};\n{$create};\n";
    }

    private function rows(string $table): string
    {
        $sql = '';
        $batch = [];
        foreach ($this->pdo->query('SELECT * FROM ' . $this->name($table), PDO::FETCH_NUM) as $row) {
            $batch[] = '(' . implode(', ', array_map(fn (mixed $v) => $this->value($v), $row)) . ')';
            if (count($batch) === self::ROWS_PER_INSERT) {
                $sql .= $this->insert($table, $batch);
                $batch = [];
            }
        }
        return $batch === [] ? $sql : $sql . $this->insert($table, $batch);
    }

    /** @param list<string> $values */
    private function insert(string $table, array $values): string
    {
        return "INSERT INTO {$this->name($table)} VALUES\n" . implode(",\n", $values) . ";\n";
    }

    private function value(mixed $value): string
    {
        return $value === null ? 'NULL' : (string) $this->pdo->quote((string) $value);
    }

    private function name(string $table): string
    {
        return '`' . str_replace('`', '``', $table) . '`';
    }
}
