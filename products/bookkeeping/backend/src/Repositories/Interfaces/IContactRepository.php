<?php

declare(strict_types=1);

namespace ScBms\Repositories\Interfaces;

use ScBms\Models\Contact;

interface IContactRepository
{
    public function create(Contact $contact): int;

    public function find(int $companyId, int $contactId): ?Contact;

    /** @return list<Contact> */
    public function listForCompany(int $companyId): array;
}
