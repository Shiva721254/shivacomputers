-- Invoices sent before the bookkeeping start and still unpaid on that day. They are part of the opening balance
-- (debit receivables, credit owner equity, reference OPENING) and have no lines: their VAT belongs to the old year.
-- Kept as invoices so a payment in the new year is matched by number and amount like any other invoice.

ALTER TABLE invoices
    ADD COLUMN is_opening TINYINT(1) NOT NULL DEFAULT 0;
