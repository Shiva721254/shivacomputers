<?php

declare(strict_types=1);

namespace ScBms\Middleware;

use ScBms\Framework\HttpException;
use ScBms\Framework\IMiddleware;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Repositories\Interfaces\ICompanyUserRepository;

/** Routes with {companyId}: the logged-in user must belong to that company. */
final class CompanyAccessMiddleware implements IMiddleware
{
    public function __construct(private readonly ICompanyUserRepository $members)
    {
    }

    public function handle(Request $request, callable $next): Response
    {
        $companyId = $request->routeInt('companyId');
        if ($companyId < 1 || !$this->members->hasAccess($companyId, $request->userId())) {
            throw new HttpException(404, 'company_not_found', 'Company not found.');
        }
        return $next($request);
    }
}
