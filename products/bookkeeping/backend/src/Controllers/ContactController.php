<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Models\Contact;
use ScBms\Repositories\Interfaces\IContactRepository;
use ScBms\Services\ContactService;

final class ContactController
{
    public function __construct(private readonly ContactService $service, private readonly IContactRepository $contacts)
    {
    }

    public function index(Request $request): Response
    {
        $list = $this->contacts->listForCompany($request->routeInt('companyId'));
        return Response::json(['contacts' => array_map(fn (Contact $c) => $c->toArray(), $list)]);
    }

    public function create(Request $request): Response
    {
        $contact = $this->service->create($request->routeInt('companyId'), $request->userId(), $request->body);
        return Response::json($contact->toArray(), 201);
    }
}
