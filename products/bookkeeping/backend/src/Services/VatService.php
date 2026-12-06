<?php

declare(strict_types=1);

namespace ScBms\Services;

use DateTimeImmutable;
use ScBms\Compliance\KorMonitor;
use ScBms\Domain\FilingFrequency;
use ScBms\Domain\Money;
use ScBms\Domain\Period;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\IJournalRepository;
use ScBms\Repositories\Interfaces\IPeriodLockRepository;
use ScBms\Rules\TaxYearRules;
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
        private readonly IPeriodLockRepository $locks,
    ) {
    }

    /** @return array<string, mixed> */
    public function prepare(int $companyId, DateTimeImmutable $dateInPeriod): array
    {
        $frequency = $this->companies->findById($companyId)->filingFrequency;
        $period = $frequency->periodContaining($dateInPeriod);
        $return = (new VatReturnCalculator())->calculate($this->journal->findInPeriod($companyId, $period), $period);
        return $this->present($return, $frequency) + $this->context($companyId, $period);
    }

    /**
     * Navigation, filed status and the KOR check: domestic turnover (1a–1e) from 1 January up to the end of this
     * period against the year's KOR threshold.
     *
     * @return array<string, mixed>
     */
    private function context(int $companyId, Period $period): array
    {
        return [
            'filed' => $this->locks->isLocked($companyId, $period->start()),
            'previousDate' => $period->start()->modify('-1 day')->format('Y-m-d'),
            'nextDate' => $period->end()->modify('+1 day')->format('Y-m-d'),
            'kor' => $this->korCheck($companyId, $period),
        ];
    }

    /** @return array<string, mixed>|null null when no tax rules exist for that year yet */
    private function korCheck(int $companyId, Period $period): ?array
    {
        try {
            $rules = TaxYearRules::forYear($period->year);
        } catch (\InvalidArgumentException) {
            return null;
        }
        $ytd = Period::of($period->year, 1, $period->lastMonth);
        $base = (new VatReturnCalculator())->calculate($this->journal->findInPeriod($companyId, $ytd), $ytd)->base;
        $turnover = array_reduce(['1a', '1b', '1c', '1d', '1e'], fn (Money $sum, string $c) => isset($base[$c]) ? $sum->add($base[$c]) : $sum, Money::zero());
        return ['status' => (new KorMonitor())->status($turnover, $rules), 'turnoverCents' => $turnover->cents, 'thresholdCents' => $rules->korThreshold->cents];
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
