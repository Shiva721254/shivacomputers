<?php

declare(strict_types=1);

namespace ScBms\Services;

use ScBms\Framework\Input;
use ScBms\Models\Contact;
use ScBms\Repositories\Interfaces\IAuditLogRepository;
use ScBms\Repositories\Interfaces\IContactRepository;

final class ContactService
{
    private const KINDS = ['customer', 'supplier', 'both'];

    public function __construct(private readonly IContactRepository $contacts, private readonly IAuditLogRepository $audit)
    {
    }

    /** @param array<string, mixed> $data */
    public function create(int $companyId, int $userId, array $data): Contact
    {
        $in = new Input($data);
        $contact = new Contact(
            null, $companyId, $this->kind($in, (string) ($data['kind'] ?? '')), $in->text('name', maxLength: 160),
            $in->text('address', false), $in->text('email', false, 190),
            strtoupper(str_replace(' ', '', $in->text('vatNumber', false, 20))), strtoupper($in->text('country', false, 2) ?: 'NL'),
        );
        $in->throwIfInvalid();
        $id = $this->contacts->create($contact);
        $this->audit->record($companyId, $userId, 'contact.created', 'contact', (string) $id);
        return $this->contacts->find($companyId, $id);
    }

    private function kind(Input $in, string $kind): string
    {
        if (!in_array($kind, self::KINDS, true)) {
            $in->addError('kind', 'invalid_choice');
        }
        return $kind;
    }
}
