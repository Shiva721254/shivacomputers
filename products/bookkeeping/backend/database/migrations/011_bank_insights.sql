-- Bank insights: the owner's category per payee, dismissed alerts and the closing balance of each imported
-- statement (start point of the cash-flow forecast). Nothing here is part of the bookkeeping itself.

CREATE TABLE bank_category_rules (
    company_id INT UNSIGNED NOT NULL,
    payee_key VARCHAR(140) NOT NULL,
    category VARCHAR(32) NOT NULL,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    PRIMARY KEY (company_id, payee_key),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

CREATE TABLE bank_alert_dismissals (
    company_id INT UNSIGNED NOT NULL,
    alert_key VARCHAR(190) NOT NULL,
    dismissed_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (company_id, alert_key),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;

CREATE TABLE bank_balances (
    company_id INT UNSIGNED NOT NULL,
    balance_date DATE NOT NULL,
    amount_cents BIGINT NOT NULL,
    PRIMARY KEY (company_id, balance_date),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;
