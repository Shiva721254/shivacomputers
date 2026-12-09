<?php

declare(strict_types=1);

namespace ScBms\Bank;

use InvalidArgumentException;

/** Valid XML, but no statement lines in it (wrong file type, or an empty period). */
final class CamtWithoutEntriesException extends InvalidArgumentException
{
}
