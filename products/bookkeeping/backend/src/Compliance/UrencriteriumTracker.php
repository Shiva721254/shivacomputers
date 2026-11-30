<?php

declare(strict_types=1);

namespace ScBms\Compliance;

use DateTimeImmutable;
use ScBms\Rules\TaxYearRules;

/** Progress towards the 1,225-hour urencriterium needed for the zelfstandigenaftrek. */
final class UrencriteriumTracker
{
    /** @return array{hours: float, required: int, percent: int, onTrack: bool} */
    public function progress(float $hoursSoFar, DateTimeImmutable $today, TaxYearRules $rules): array
    {
        $required = $rules->urencriteriumHours;
        $dayOfYear = (int) $today->format('z') + 1;
        $daysInYear = (int) $today->format('L') === 1 ? 366 : 365;
        $expectedByNow = $required * $dayOfYear / $daysInYear;
        return [
            'hours' => $hoursSoFar,
            'required' => $required,
            'percent' => (int) min(100, floor($hoursSoFar * 100 / $required)),
            'onTrack' => $hoursSoFar >= $expectedByNow,
        ];
    }
}
