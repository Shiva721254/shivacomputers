<?php

declare(strict_types=1);

namespace ScBms\Middleware;

use ScBms\Framework\HttpException;
use ScBms\Framework\IMiddleware;
use ScBms\Framework\Request;
use ScBms\Framework\Response;

/** Every request that changes data must echo the session's CSRF token in X-CSRF-Token. */
final class CsrfMiddleware implements IMiddleware
{
    public const SESSION_KEY = 'csrf_token';
    private const SAFE_METHODS = ['GET', 'HEAD', 'OPTIONS'];

    public function handle(Request $request, callable $next): Response
    {
        if (in_array($request->method, self::SAFE_METHODS, true)) {
            return $next($request);
        }
        $expected = (string) $request->session->get(self::SESSION_KEY);
        if ($expected === '' || !hash_equals($expected, $request->header('X-CSRF-Token'))) {
            throw new HttpException(419, 'csrf_mismatch', 'Your session expired. Reload the page.');
        }
        return $next($request);
    }
}
