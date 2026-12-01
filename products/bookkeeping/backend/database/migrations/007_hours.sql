-- Hours worked in the business, for the urencriterium (1,225 hours for the zelfstandigenaftrek).

CREATE TABLE work_hours (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    company_id INT UNSIGNED NOT NULL,
    work_date DATE NOT NULL,
    minutes SMALLINT UNSIGNED NOT NULL,
    description VARCHAR(255) NOT NULL DEFAULT '',
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX (company_id, work_date),
    FOREIGN KEY (company_id) REFERENCES companies (id)
) ENGINE=InnoDB;
