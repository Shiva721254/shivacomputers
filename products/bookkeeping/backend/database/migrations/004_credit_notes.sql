-- A credit note is stored as an invoice with negative amounts that points to the invoice it corrects.

ALTER TABLE invoices
    ADD COLUMN credits_invoice_id INT UNSIGNED NULL AFTER journal_entry_number,
    ADD CONSTRAINT fk_invoices_credits FOREIGN KEY (credits_invoice_id) REFERENCES invoices (id);
