<?php

// Dutch figures for tax year 2026. Sources checked 30 Nov 2026 (KVK, Rabobank, SRA, Moore DRV).
// Values marked 'verify' must be confirmed with the Belastingdienst or an adviser before go-live.
return [
    'year' => 2026,
    'vat_rates_bp' => ['high' => 2100, 'low' => 900, 'zero' => 0],
    'zelfstandigenaftrek_cents' => 120000,
    'startersaftrek_cents' => 212300,
    'mkb_winstvrijstelling_bp' => 1270,
    'urencriterium_hours' => 1225,
    'kor_threshold_cents' => 2000000,          // verify
    'suppletie_threshold_cents' => 100000,
    'suppletie_weeks' => 8,
    'bewaarplicht_years' => 7,                 // verify for special records
];
