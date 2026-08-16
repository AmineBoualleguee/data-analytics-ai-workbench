-- Least-privilege roles for DataWorkbench.
--
-- This is the single source of truth for the database's privilege model. It is run
-- verbatim by the Postgres init container (Compose) and by the Testcontainers harness,
-- so the roles the tests exercise are exactly the roles production runs with.
--
-- It carries NO secrets: passwords are set separately by whoever runs it (the Compose
-- entrypoint from environment variables, the test fixture from generated values), so the
-- structural policy can live in source control unchanged.
--
-- Two roles, two jobs:
--   app_owner   owns application objects and per-session schemas, performs all DDL.
--   analyst_ro  the ONLY role the model-generated SQL ever runs as. Granted nothing by
--               default; handed USAGE + SELECT on exactly one session schema at query
--               time, inside a READ ONLY transaction, then that grant goes away with the
--               schema. This is security layer 1 from the brief and must hold even if the
--               SQL validator is bypassed entirely.

-- app_owner: deliberately NOT a superuser. It can create schemas and own objects, nothing
-- more.
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app_owner') THEN
        CREATE ROLE app_owner LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
    END IF;
END $$;

-- analyst_ro: the untrusted read path.
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'analyst_ro') THEN
        CREATE ROLE analyst_ro LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
    END IF;
END $$;

-- Server-enforced guard rails on the analyst, applied to every session it opens,
-- independent of anything the application code does. Belt to the application's braces.
ALTER ROLE analyst_ro SET default_transaction_read_only = on;
ALTER ROLE analyst_ro SET statement_timeout = '10s';
ALTER ROLE analyst_ro SET lock_timeout = '3s';
ALTER ROLE analyst_ro SET idle_in_transaction_session_timeout = '15s';

-- Strip the privileges Postgres hands to PUBLIC by default. Both roles then start from
-- nothing and are granted precisely what they need, when they need it.
REVOKE ALL ON SCHEMA public FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM analyst_ro;

-- Database-level grants, resolved against whatever database this runs in so the script
-- needs no variable substitution.
DO $$
DECLARE
    db text := current_database();
BEGIN
    EXECUTE format('REVOKE ALL ON DATABASE %I FROM PUBLIC', db);

    -- The owner may connect and create per-session schemas.
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO app_owner', db);
    EXECUTE format('GRANT CREATE ON DATABASE %I TO app_owner', db);

    -- The analyst may connect, and nothing else. It cannot see, let alone read, any
    -- schema until the owner grants it one per session.
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO analyst_ro', db);
END $$;
