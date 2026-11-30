-- Sales invoices, purchases (receipts) and login protection.

CREATE TABLE invoices (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    company_id INT UNSIGNED NOT NULL,
    contact_id INT UNSIGNED NOT NULL,
    invoice_number VARCHAR(20) NOT NULL,
    invoice_date DATE NOT NULL,
    supply_date DATE NOT NULL,
    due_date DATE NOT NULL,
    notes VARCHAR(500) NOT NULL DEFAULT '',
    total_cents BIGINT NOT NULL,
    status ENUM('issued','paid','credited') NOT NULL DEFAULT 'issued',
    journal_entry_number INT UNSIGNED NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY uq_invoice_number (company_id, invoice_number),
    FOREIGN KEY (company_id) REFERENCES companies (id),
    FOREIGN KEY (contact_id) REFERENCES contacts (id)
) ENGINE=InnoDB;

CREATE TABLE invoice_lines (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    invoice_id INT UNSIGNED NOT NULL,
    line_no SMALLINT UNSIGNED NOT NULL,
    description VARCHAR(255) NOT NULL,
    net_cents BIGINT NOT NULL,
    vat_code VARCHAR(30) NOT NULL,
    vat_cents BIGINT NOT NULL,
    account_code VARCHAR(10) NOT NULL,
    UNIQUE KEY uq_invoice_line (invoice_id, line_no),
    FOREIGN KEY (invoice_id) REFERENCES invoices (id)
) ENGINE=InnoDB;

CREATE TABLE purchases (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    company_id INT UNSIGNED NOT NULL,
    contact_id INT UNSIGNED NULL,
    reference VARCHAR(60) NOT NULL,
    purchase_date DATE NOT NULL,
    total_cents BIGINT NOT NULL,
    paid_from_bank BOOLEAN NOT NULL DEFAULT FALSE,
    document_id INT UNSIGNED NULL,
    journal_entry_number INT UNSIGNED NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX (company_id, purchase_date),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

CREATE TABLE login_attempts (
    id BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    email_hash CHAR(64) NOT NULL,
    succeeded BOOLEAN NOT NULL,
    attempted_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX (email_hash, attempted_at)
) ENGINE=InnoDB;
