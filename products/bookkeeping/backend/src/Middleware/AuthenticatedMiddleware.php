<?php

declare(strict_types=1);

namespace ScBms\Middleware;

use ScBms\Framework\HttpException;
use ScBms\Framework\IMiddleware;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\AuthService;

/** Lets a request through only after password AND two-factor code were verified. */
final class AuthenticatedMiddleware implements IMiddleware
{
    public function handle(Request $request, callable $next): Response
    {
        if ($request->session->get(AuthService::SESSION_STAGE) !== AuthService::STAGE_AUTHENTICATED) {
            throw new HttpException(401, 'not_authenticated', 'Please log in.');
        }
        return $next($request);
    }
}
