<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Compliance\UrencriteriumTracker;
use ScBms\Framework\HttpException;
use ScBms\Framework\Input;
use ScBms\Repositories\Interfaces\IWorkHoursRepository;
use ScBms\Rules\TaxYearRules;

/** Registers hours worked and shows progress towards the urencriterium. */
final class WorkHoursService
{
    public function __construct(private readonly IWorkHoursRepository $hours)
    {
    }

    /** @param array<string, mixed> $data date, hours (e.g. "7.5" or "7,5"), description */
    public function add(int $companyId, array $data): int
    {
        $in = new Input($data);
        $date = $in->date('date', new DateTimeImmutable('today'));
        $description = $in->text('description', false);
        $minutes = (int) round((float) str_replace(',', '.', (string) ($data['hours'] ?? '')) * 60);
        if ($minutes <= 0 || $minutes > 24 * 60) {
            $in->addError('hours', 'invalid');
        }
        $in->throwIfInvalid();
        return $this->hours->add($companyId, $date, $minutes, $description);
    }

    public function delete(int $companyId, int $id): void
    {
        if (!$this->hours->delete($companyId, $id)) {
            throw new HttpException(404, 'not_found', 'Entry not found.');
        }
    }

    /** @return array<string, mixed> entries plus urencriterium progress */
    public function overview(int $companyId, int $year, DateTimeImmutable $today): array
    {
        $hours = $this->hours->totalMinutes($companyId, $year) / 60;
        $asOf = (int) $today->format('Y') === $year ? $today : new DateTimeImmutable("{$year}-12-31");
        return [
            'entries' => $this->hours->listForYear($companyId, $year),
            'progress' => (new UrencriteriumTracker())->progress($hours, $asOf, TaxYearRules::forYear($year)),
        ];
    }

    public function totalHours(int $companyId, int $year): int
    {
        return intdiv($this->hours->totalMinutes($companyId, $year), 60);
    }
}
