-- Creates the service's database and its user on the server shared with Lunair.Identity.
-- Run it with psql and the server's administrator. It asks for the user's password, and running it
-- again only changes that password.
\set ON_ERROR_STOP on

-- The limit keeps this service from using up the connections that Lunair.Identity needs.
SELECT 'CREATE ROLE lunair_cfdi LOGIN CONNECTION LIMIT 10'
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'lunair_cfdi') \gexec
\password lunair_cfdi

SELECT 'CREATE DATABASE lunair_cfdi'
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'lunair_cfdi') \gexec
REVOKE ALL ON DATABASE lunair_cfdi FROM PUBLIC;
GRANT CONNECT ON DATABASE lunair_cfdi TO lunair_cfdi;

\connect lunair_cfdi
-- The administrator runs the migrations. The service can use the tables but not change them.
ALTER DEFAULT PRIVILEGES IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO lunair_cfdi;
