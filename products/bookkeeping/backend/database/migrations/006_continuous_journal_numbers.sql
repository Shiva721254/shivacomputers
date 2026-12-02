-- Journal entry numbers become one continuous series per company (year 0).
-- Continue after the highest number already used, so existing entries keep their numbers.

INSERT INTO number_sequences (company_id, kind, year, next_value)
SELECT company_id, 'journal', 0, MAX(entry_number) + 1 FROM journal_entries GROUP BY company_id
ON DUPLICATE KEY UPDATE next_value = GREATEST(next_value, VALUES(next_value));
