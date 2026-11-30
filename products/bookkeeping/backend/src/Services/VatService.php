<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Domain\FilingFrequency;
use ScBms\Domain\Money;
use ScBms\Domain\Period;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IJournalRepository;
use ScBms\Services\Interfaces\IJournalService;
use ScBms\Vat\VatReturn;
use ScBms\Vat\VatReturnCalculator;

/** Prepares the btw-aangifte for the company's own filing frequency and locks it once filed. */
final class VatService
{
    public function __construct(
        private readonly ICompanyRepository $companies,
        private readonly IJournalRepository $journal,
        private readonly IJournalService $journalService,
    ) {
    }

    /** @return array<string, mixed> */
    public function prepare(int $companyId, DateTimeImmutable $dateInPeriod): array
    {
        $frequency = $this->companies->findById($companyId)->filingFrequency;
        $period = $frequency->periodContaining($dateInPeriod);
        $return = (new VatReturnCalculator())->calculate($this->journal->findInPeriod($companyId, $period), $period);
        return $this->present($return, $frequency);
    }

    public function markFiled(int $companyId, int $userId, DateTimeImmutable $dateInPeriod): Period
    {
        $period = $this->companies->findById($companyId)->filingFrequency->periodContaining($dateInPeriod);
        $this->journalService->lockPeriod($companyId, $period, $userId);
        return $period;
    }

    /** @return array<string, mixed> */
    private function present(VatReturn $return, FilingFrequency $frequency): array
    {
        return [
            'period' => $return->period->label(),
            'frequency' => $frequency->value,
            'deadline' => $frequency->deadline($return->period)->format('Y-m-d'),
            'baseCents' => array_map(fn (Money $m) => $m->cents, $return->base),
            'vatCents' => array_map(fn (Money $m) => $m->cents, $return->vat),
            'owedCents' => $return->owed->cents,
            'reclaimableCents' => $return->reclaimable->cents,
            'balanceCents' => $return->balance()->cents,
            'form' => $return->formFigures(),
        ];
    }
}
