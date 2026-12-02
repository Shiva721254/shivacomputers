-- "Remember this computer for 30 days": skips the 2FA code on a device that passed it before.
-- Only a SHA-256 of the random token is stored; the token itself lives in an HttpOnly cookie.

CREATE TABLE trusted_devices (
    id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
    user_id INT UNSIGNED NOT NULL,
    token_hash CHAR(64) NOT NULL,
    expires_at DATETIME NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY uq_trusted_token (token_hash),
    FOREIGN KEY (user_id) REFERENCES users (id)
) ENGINE=InnoDB;
