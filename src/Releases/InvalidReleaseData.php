<?php

declare(strict_types=1);

namespace ShivaAssist\Releases;

/** The release manifest is malformed. Fails loudly instead of offering a wrong download. */
final class InvalidReleaseData extends \RuntimeException
{
}
