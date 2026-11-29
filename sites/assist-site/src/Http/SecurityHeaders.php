<?php

declare(strict_types=1);

namespace ShivaAssist\Http;

/**
 * Adds security headers to every response. The site uses no JavaScript, no external resources
 * and no forms, so the Content Security Policy can deny almost everything.
 */
final class SecurityHeaders
{
    public function __construct(private readonly bool $hsts)
    {
    }

    public function apply(Response $response, Request $request): Response
    {
        $csp = $request->isApi()
            ? "default-src 'none'; frame-ancestors 'none'"
            : "default-src 'none'; style-src 'self'; img-src 'self'; font-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

        $headers = [
            'Content-Security-Policy' => $csp,
            'X-Content-Type-Options' => 'nosniff',
            'Referrer-Policy' => 'strict-origin-when-cross-origin',
            'Permissions-Policy' => 'camera=(), microphone=(), geolocation=(), usb=()',
            'Cross-Origin-Opener-Policy' => 'same-origin',
            'Cross-Origin-Resource-Policy' => 'same-origin',
        ];

        if ($this->hsts && $request->https) {
            $headers['Strict-Transport-Security'] = 'max-age=31536000; includeSubDomains';
        }

        foreach ($headers as $name => $value) {
            $response = $response->withHeader($name, $value);
        }

        return $response;
    }
}
