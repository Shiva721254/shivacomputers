-- SC-BMS initial schema (MySQL 8 / MariaDB 10.6+). All money in integer cents.
-- Every business table carries company_id: one installation serves many companies.

CREATE TABLE companies (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(160) NOT NULL,
    address VARCHAR(255) NOT NULL DEFAULT '',
    kvk_number VARCHAR(8) NOT NULL DEFAULT '',
    vat_number VARCHAR(14) NOT NULL DEFAULT '',
    iban VARCHAR(34) NOT NULL DEFAULT '',
    filing_frequency ENUM('monthly','quarterly','yearly') NOT NULL DEFAULT 'quarterly',
    bookkeeping_start DATE NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
) ENGINE=InnoDB;

CREATE TABLE users (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    email VARCHAR(190) NOT NULL UNIQUE,
    password_hash VARCHAR(255) NOT NULL,
    totp_secret VARCHAR(64) NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
) ENGINE=InnoDB;

CREATE TABLE company_users (
    company_id INT UNSIGNED NOT NULL,
    user_id INT UNSIGNED NOT NULL,
    role ENUM('owner','bookkeeper','viewer') NOT NULL DEFAULT 'owner',
    PRIMARY KEY (company_id, user_id),
    FOREIGN KEY (company_id) REFERENCES companies (id),
    FOREIGN KEY (user_id) REFERENCES users (id)
) ENGINE=InnoDB;

CREATE TABLE accounts (
    company_id INT UNSIGNED NOT NULL,
    code VARCHAR(10) NOT NULL,
    name_nl VARCHAR(120) NOT NULL,
    name_en VARCHAR(120) NOT NULL,
    type ENUM('asset','liability','equity','revenue','expense') NOT NULL,
    PRIMARY KEY (company_id, code),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

CREATE TABLE contacts (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    company_id INT UNSIGNED NOT NULL,
    kind ENUM('customer','supplier','both') NOT NULL,
    name VARCHAR(160) NOT NULL,
    address VARCHAR(255) NOT NULL DEFAULT '',
    email VARCHAR(190) NOT NULL DEFAULT '',
    vat_number VARCHAR(20) NOT NULL DEFAULT '',
    kvk_number VARCHAR(8) NOT NULL DEFAULT '',
    country CHAR(2) NOT NULL DEFAULT 'NL',
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX (company_id, name),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

-- Gapless numbers per company, kind and year (journal entries, invoices).
CREATE TABLE number_sequences (
    company_id INT UNSIGNED NOT NULL,
    kind VARCHAR(20) NOT NULL,
    year SMALLINT UNSIGNED NOT NULL,
    next_value INT UNSIGNED NOT NULL DEFAULT 1,
    PRIMARY KEY (company_id, kind, year),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

CREATE TABLE journal_entries (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    company_id INT UNSIGNED NOT NULL,
    entry_number INT UNSIGNED NOT NULL,
    entry_date DATE NOT NULL,
    description VARCHAR(255) NOT NULL,
    reference VARCHAR(60) NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY uq_entry_number (company_id, entry_number),
    INDEX (company_id, entry_date),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

CREATE TABLE journal_lines (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    entry_id INT UNSIGNED NOT NULL,
    line_no SMALLINT UNSIGNED NOT NULL,
    account_code VARCHAR(10) NOT NULL,
    debit_cents BIGINT NOT NULL DEFAULT 0,
    credit_cents BIGINT NOT NULL DEFAULT 0,
    vat_code VARCHAR(30) NULL,
    vat_base_cents BIGINT NULL,
    UNIQUE KEY uq_line (entry_id, line_no),
    FOREIGN KEY (entry_id) REFERENCES journal_entries (id)
) ENGINE=InnoDB;

CREATE TABLE period_locks (
    company_id INT UNSIGNED NOT NULL,
    year SMALLINT UNSIGNED NOT NULL,
    first_month TINYINT UNSIGNED NOT NULL,
    last_month TINYINT UNSIGNED NOT NULL,
    locked_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (company_id, year, first_month),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

CREATE TABLE documents (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    company_id INT UNSIGNED NOT NULL,
    kind ENUM('receipt','invoice_pdf','bank_statement','other') NOT NULL,
    original_name VARCHAR(255) NOT NULL,
    storage_path VARCHAR(255) NOT NULL,
    sha256 CHAR(64) NOT NULL,
    size_bytes INT UNSIGNED NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

CREATE TABLE audit_log (
    id BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    company_id INT UNSIGNED NOT NULL,
    user_id INT UNSIGNED NULL,
    action VARCHAR(60) NOT NULL,
    subject_type VARCHAR(40) NOT NULL,
    subject_id VARCHAR(40) NOT NULL,
    details JSON NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX (company_id, created_at),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;
