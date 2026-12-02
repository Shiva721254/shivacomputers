-- The owner's reply address for invoice e-mails (iban already exists), and when an invoice was e-mailed.

ALTER TABLE companies
    ADD COLUMN email VARCHAR(190) NOT NULL DEFAULT '';

ALTER TABLE invoices
    ADD COLUMN sent_at DATETIME NULL;
