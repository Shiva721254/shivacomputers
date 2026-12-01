<?php

declare(strict_types=1);

namespace ScBms\Mail;

interface IMailer
{
    /** @return bool true when the mail server accepted the message */
    public function send(OutgoingMail $mail): bool;
}
