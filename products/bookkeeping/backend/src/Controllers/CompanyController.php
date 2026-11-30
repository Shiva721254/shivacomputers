<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Domain\FilingFrequency;
use ScBms\Framework\Input;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Models\Company;
use ScBms\Repositories\Interfaces\ICompanyUserRepository;
use ScBms\Services\Interfaces\ICompanyService;

final class CompanyController
{
    public function __construct(private readonly ICompanyService $companies, private readonly ICompanyUserRepository $members)
    {
    }

    public function listMine(Request $request): Response
    {
        return Response::json(['companies' => $this->members->companiesForUser($request->userId())]);
    }

    public function create(Request $request): Response
    {
        $in = new Input($request->body);
        $frequency = FilingFrequency::tryFrom((string) ($request->body['filingFrequency'] ?? ''));
        if ($frequency === null) {
            $in->addError('filingFrequency', 'invalid_choice');
        }
        $company = new Company(
            null, $in->text('name', maxLength: 160), $in->text('address', false), $in->text('kvkNumber', false, 8),
            $in->text('vatNumber', false, 14), $frequency ?? FilingFrequency::Quarterly, $in->date('bookkeepingStart'),
        );
        $in->throwIfInvalid();
        return Response::json(['id' => $this->companies->registerForUser($company, $request->userId())], 201);
    }
}
