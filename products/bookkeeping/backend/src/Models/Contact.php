<?php

declare(strict_types=1);

namespace ScBms\Models;

final readonly class Contact
{
    public function __construct(
        public ?int $id,
        public int $companyId,
        public string $kind,
        public string $name,
        public string $address,
        public string $email,
        public string $vatNumber,
        public string $country,
    ) {
    }

    /** @return array<string, mixed> */
    public function toArray(): array
    {
        return [
            'id' => $this->id, 'kind' => $this->kind, 'name' => $this->name, 'address' => $this->address,
            'email' => $this->email, 'vatNumber' => $this->vatNumber, 'country' => $this->country,
        ];
    }
}
