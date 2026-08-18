#!/bin/sh
# Sets the role passwords after 01-roles.sql created the (password-less) roles. Passwords
# come from the environment, and psql's :'var' quoting applies them safely, so the structural
# role script stays secret-free and this script never interpolates a password into SQL text.
set -e

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
    -v owner_pw="$APP_OWNER_PASSWORD" -v analyst_pw="$ANALYST_PASSWORD" <<'SQL'
ALTER ROLE app_owner PASSWORD :'owner_pw';
ALTER ROLE analyst_ro PASSWORD :'analyst_pw';
SQL
