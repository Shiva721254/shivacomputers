<?php

declare(strict_types=1);

namespace ScBms\Mail;

/** Sends with PHP mail(), which STRATO delivers for addresses on the own domain. */
final class NativeMailer implements IMailer
{
    public function send(OutgoingMail $mail): bool
    {
        $boundary = 'scbms-' . bin2hex(random_bytes(12));
        $headers = $this->headers($mail) + ['Content-Type' => $this->contentType($mail, $boundary)];
        $subject = '=?UTF-8?B?' . base64_encode($mail->subject) . '?=';
        return mail($mail->to, $subject, $this->body($mail, $boundary), $headers, '-f' . $mail->fromAddress);
    }

    /** @return array<string, string> */
    private function headers(OutgoingMail $mail): array
    {
        $headers = [
            'MIME-Version' => '1.0',
            'From' => sprintf('=?UTF-8?B?%s?= <%s>', base64_encode($mail->fromName), $mail->fromAddress),
            'Reply-To' => $mail->replyTo,
        ];
        return $mail->bcc === '' ? $headers : $headers + ['Bcc' => $mail->bcc];
    }

    private function contentType(OutgoingMail $mail, string $boundary): string
    {
        return $mail->attachment === '' ? 'text/html; charset=UTF-8' : "multipart/mixed; boundary=\"{$boundary}\"";
    }

    /** A plain HTML body, or HTML plus one attachment as multipart/mixed. */
    private function body(OutgoingMail $mail, string $boundary): string
    {
        if ($mail->attachment === '') {
            return $mail->html;
        }
        $name = str_replace(['"', "\r", "\n"], '', $mail->attachmentName);
        return "--{$boundary}\r\nContent-Type: text/html; charset=UTF-8\r\n\r\n{$mail->html}\r\n"
            . "--{$boundary}\r\nContent-Type: application/octet-stream; name=\"{$name}\"\r\n"
            . "Content-Transfer-Encoding: base64\r\nContent-Disposition: attachment; filename=\"{$name}\"\r\n\r\n"
            . chunk_split(base64_encode($mail->attachment)) . "--{$boundary}--\r\n";
    }
}
