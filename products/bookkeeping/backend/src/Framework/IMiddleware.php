<?php

declare(strict_types=1);

namespace ScBms\Framework;

interface IMiddleware
{
    /** @param callable(Request): Response $next */
    public function handle(Request $request, callable $next): Response;
}
