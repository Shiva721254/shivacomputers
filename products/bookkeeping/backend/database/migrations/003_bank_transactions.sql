-- Imported bank statement lines and how each was handled.

CREATE TABLE bank_transactions (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    company_id INT UNSIGNED NOT NULL,
    external_id VARCHAR(64) NOT NULL,
    booking_date DATE NOT NULL,
    amount_cents BIGINT NOT NULL,
    counterparty VARCHAR(140) NOT NULL DEFAULT '',
    iban VARCHAR(34) NOT NULL DEFAULT '',
    description VARCHAR(500) NOT NULL DEFAULT '',
    status ENUM('unmatched','matched','ignored') NOT NULL DEFAULT 'unmatched',
    invoice_id INT UNSIGNED NULL,
    journal_entry_number INT UNSIGNED NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY uq_bank_tx (company_id, external_id),
    INDEX (company_id, booking_date),
    FOREIGN KEY (company_id) REFERENCES companies (id),
    FOREIGN KEY (invoice_id) REFERENCES invoices (id)
) ENGINE=InnoDB;
