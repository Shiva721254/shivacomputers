<?php

declare(strict_types=1);

namespace ScBms\Framework;

use FastRoute\Dispatcher;
use Throwable;

/** Front controller: route → middleware pipeline → controller action → JSON response. */
final class Application
{
    public function __construct(private readonly Dispatcher $dispatcher, private readonly Container $container)
    {
    }

    public function handle(Request $request): Response
    {
        try {
            return $this->dispatch($request);
        } catch (HttpException $e) {
            return Response::error($e);
        } catch (ValidationException $e) {
            return Response::error(new HttpException(422, 'validation_failed', $e->getMessage(), $e->errors));
        } catch (\DomainException $e) {
            return Response::error(new HttpException(409, 'rule_violation', $e->getMessage()));
        } catch (Throwable $e) {
            error_log('SC-BMS: ' . $e->getMessage());
            return Response::error(new HttpException(500, 'server_error', 'Something went wrong. Nothing was saved.'));
        }
    }

    private function dispatch(Request $request): Response
    {
        $match = $this->dispatcher->dispatch($request->method, $request->path);
        if ($match[0] === Dispatcher::NOT_FOUND) {
            throw new HttpException(404, 'not_found', 'Unknown endpoint.');
        }
        if ($match[0] === Dispatcher::METHOD_NOT_ALLOWED) {
            throw new HttpException(405, 'method_not_allowed', 'Method not allowed.');
        }
        $request->routeParams = $match[2];
        return $this->pipeline($match[1])($request);
    }

    /** @return callable(Request): Response */
    private function pipeline(Route $route): callable
    {
        $controller = $this->container->get($route->controller);
        $next = fn (Request $r): Response => $controller->{$route->action}($r);
        foreach (array_reverse($route->middleware) as $class) {
            $middleware = $this->container->get($class);
            $next = fn (Request $r): Response => $middleware->handle($r, $next);
        }
        return $next;
    }
}
