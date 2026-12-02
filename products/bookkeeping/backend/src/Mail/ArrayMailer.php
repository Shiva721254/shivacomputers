<?php

declare(strict_types=1);

namespace ScBms\Mail;

/** Keeps messages in memory: for tests and local development. */
final class ArrayMailer implements IMailer
{
    /** @var list<OutgoingMail> */
    public array $sent = [];

    public function send(OutgoingMail $mail): bool
    {
        $this->sent[] = $mail;
        return true;
    }
}
