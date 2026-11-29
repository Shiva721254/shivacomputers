-- Shiva DevOps Manager: isolated TEST database roles (synthetic data only; never production).
-- Run as a PostgreSQL superuser against the maintenance database. Passwords come from the environment:
--   SDM_TEST_DB (default sdm_test), SDM_MIGRATOR_PASSWORD, SDM_APP_PASSWORD, SDM_BACKUP_PASSWORD
-- psql 15+ is required for \getenv. Nothing here is a production credential.
\set ON_ERROR_STOP on
\getenv test_db SDM_TEST_DB
\if :{?test_db}
\else
\set test_db sdm_test
\endif
\getenv migrator_password SDM_MIGRATOR_PASSWORD
\getenv app_password SDM_APP_PASSWORD
\getenv backup_password SDM_BACKUP_PASSWORD
\if :{?migrator_password}
\else
\echo 'SDM_MIGRATOR_PASSWORD is required'
\quit 3
\endif
\if :{?app_password}
\else
\echo 'SDM_APP_PASSWORD is required'
\quit 3
\endif
\if :{?backup_password}
\else
\echo 'SDM_BACKUP_PASSWORD is required'
\quit 3
\endif

-- Schema owner: applies migrations only.
CREATE ROLE sdm_migrator LOGIN PASSWORD :'migrator_password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
-- Runtime: data access only; cannot create, alter or drop objects; cannot change audit history.
CREATE ROLE sdm_app LOGIN PASSWORD :'app_password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
-- Backup: read-only.
CREATE ROLE sdm_backup LOGIN PASSWORD :'backup_password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;

SELECT format('CREATE DATABASE %I OWNER sdm_migrator', :'test_db') \gexec
\connect :test_db

REVOKE ALL ON DATABASE :"test_db" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"test_db" TO sdm_migrator, sdm_app, sdm_backup;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;

CREATE SCHEMA sdm AUTHORIZATION sdm_migrator;
GRANT USAGE ON SCHEMA sdm TO sdm_app, sdm_backup;

-- Privileges for every object the migrator creates later.
ALTER DEFAULT PRIVILEGES FOR ROLE sdm_migrator IN SCHEMA sdm GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO sdm_app;
ALTER DEFAULT PRIVILEGES FOR ROLE sdm_migrator IN SCHEMA sdm GRANT USAGE, SELECT ON SEQUENCES TO sdm_app;
ALTER DEFAULT PRIVILEGES FOR ROLE sdm_migrator IN SCHEMA sdm GRANT SELECT ON TABLES TO sdm_backup;
ALTER DEFAULT PRIVILEGES FOR ROLE sdm_migrator IN SCHEMA sdm GRANT SELECT ON SEQUENCES TO sdm_backup;
