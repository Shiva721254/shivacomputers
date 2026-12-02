<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use DateTimeImmutable;

interface IWorkHoursRepository
{
    public function add(int $companyId, DateTimeImmutable $date, int $minutes, string $description): int;

    public function delete(int $companyId, int $id): bool;

    /** @return list<array<string, mixed>> newest first */
    public function listForYear(int $companyId, int $year): array;

    public function totalMinutes(int $companyId, int $year): int;
}
