<?php

declare(strict_types=1);

namespace ScBms\Mail;

final readonly class OutgoingMail
{
    public function __construct(
        public string $to,
        public string $subject,
        public string $html,
        public string $fromAddress,
        public string $fromName,
        public string $replyTo,
        public string $bcc,
        public string $attachmentName = '',
        public string $attachment = '',
    ) {
    }
}
