<?php

declare(strict_types=1);

namespace ScBms\Framework;

/** A route target: controller class, method and the middleware that guard it. */
final readonly class Route
{
    /** @param list<class-string<IMiddleware>> $middleware */
    public function __construct(public string $controller, public string $action, public array $middleware = [])
    {
    }
}
