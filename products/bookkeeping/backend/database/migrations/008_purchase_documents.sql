-- Link a receipt (photo or PDF) to a purchase. The documents table already exists.

ALTER TABLE purchases
    ADD CONSTRAINT fk_purchases_document FOREIGN KEY (document_id) REFERENCES documents (id);
