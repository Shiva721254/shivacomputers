<?php

declare(strict_types=1);

namespace ScBms\Vat;

/**
 * Rubrieken of the Dutch btw-aangifte (omzetbelasting).
 */
enum VatRubriek: string
{
    case R1a = '1a'; // leveringen/diensten belast met hoog tarief
    case R1b = '1b'; // leveringen/diensten belast met laag tarief
    case R1c = '1c'; // overige tarieven, behalve 0%
    case R1d = '1d'; // privégebruik
    case R1e = '1e'; // belast met 0% of niet bij u belast
    case R2a = '2a'; // verleggingsregelingen: btw naar u verlegd
    case R3a = '3a'; // leveringen naar landen buiten de EU
    case R3b = '3b'; // leveringen naar / diensten in landen binnen de EU
    case R3c = '3c'; // installatie / afstandsverkopen binnen de EU
    case R4a = '4a'; // leveringen/diensten uit landen buiten de EU
    case R4b = '4b'; // leveringen/diensten uit landen binnen de EU
    case R5b = '5b'; // voorbelasting

    /** Rubrieken in which a VAT amount is owed (part of 5a). */
    public function vatIsOwed(): bool
    {
        return in_array($this, [self::R1a, self::R1b, self::R1c, self::R1d, self::R2a, self::R4a, self::R4b], true);
    }
}
