<?php

declare(strict_types=1);

namespace ScBms\Mail;

/** Sends with PHP mail(), which STRATO delivers for addresses on the own domain. */
final class NativeMailer implements IMailer
{
    public function send(OutgoingMail $mail): bool
    {
        $headers = [
            'MIME-Version' => '1.0',
            'Content-Type' => 'text/html; charset=UTF-8',
            'From' => sprintf('=?UTF-8?B?%s?= <%s>', base64_encode($mail->fromName), $mail->fromAddress),
            'Reply-To' => $mail->replyTo,
        ];
        if ($mail->bcc !== '') {
            $headers['Bcc'] = $mail->bcc;
        }
        $subject = '=?UTF-8?B?' . base64_encode($mail->subject) . '?=';
        return mail($mail->to, $subject, $mail->html, $headers, '-f' . $mail->fromAddress);
    }
}
