<?php

declare(strict_types=1);

namespace ScBms\Compliance;

/** One problem the app shows to the owner, with a stable code for translations. */
final readonly class Issue
{
    public function __construct(public string $code, public string $message)
    {
    }
}
