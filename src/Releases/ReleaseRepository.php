<?php

declare(strict_types=1);

namespace ShivaAssist\Releases;

/**
 * Source of published releases. The JSON file is the first implementation; a database
 * implementation can replace it in stage 4 without changing controllers or views.
 */
interface ReleaseRepository
{
    /** Newest release in the channel, or null when nothing has been published there. */
    public function latest(string $channel): ?Release;
}
