<?php

// Dutch figures for tax year 2027. Zelfstandigenaftrek EUR 900 announced (SRA).
// Other values carried over from 2026 until the Belastingplan 2027 is final: verify.
return [
    'year' => 2027,
    'vat_rates_bp' => ['high' => 2100, 'low' => 900, 'zero' => 0],
    'zelfstandigenaftrek_cents' => 90000,
    'startersaftrek_cents' => 212300,          // verify
    'mkb_winstvrijstelling_bp' => 1270,        // verify
    'urencriterium_hours' => 1225,
    'kor_threshold_cents' => 2000000,          // verify
    'suppletie_threshold_cents' => 100000,
    'suppletie_weeks' => 8,
    'bewaarplicht_years' => 7,
];
