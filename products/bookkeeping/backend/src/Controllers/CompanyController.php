<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Domain\FilingFrequency;
use ScBms\Framework\Input;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Models\Company;
use ScBms\Repositories\Interfaces\ICompanyRepository;
use ScBms\Repositories\Interfaces\ICompanyUserRepository;
use ScBms\Services\Interfaces\ICompanyService;

final class CompanyController
{
    public function __construct(
        private readonly ICompanyService $companies,
        private readonly ICompanyUserRepository $members,
        private readonly ICompanyRepository $companyRepo,
    ) {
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

    /** Body: {"iban": "...", "email": "..."}: payment details on invoices and the owner's reply address. */
    public function updateSettings(Request $request): Response
    {
        $in = new Input($request->body);
        $iban = strtoupper(str_replace(' ', '', $in->text('iban', false, 40)));
        $email = $in->text('email', false, 190);
        if ($iban !== '' && preg_match('/^[A-Z]{2}\d{2}[A-Z0-9]{10,30}$/', $iban) !== 1) {
            $in->addError('iban', 'invalid');
        }
        if ($email !== '' && !filter_var($email, FILTER_VALIDATE_EMAIL)) {
            $in->addError('email', 'invalid');
        }
        $in->throwIfInvalid();
        $this->companyRepo->updateSettings($request->routeInt('companyId'), $iban, $email);
        return Response::json(['ok' => true]);
    }

    public function show(Request $request): Response
    {
        $c = $this->companyRepo->findById($request->routeInt('companyId'));
        return Response::json(['name' => $c?->name, 'iban' => $c?->iban, 'email' => $c?->email]);
    }
}
