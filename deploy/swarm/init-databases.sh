#!/bin/bash
# Runs once, when the database volume is empty. Each application gets its own database and a role that owns only that.
set -euo pipefail

psql -v ON_ERROR_STOP=1 -U postgres -d postgres \
    -v app_password="$APP_DB_PASSWORD" -v keycloak_password="$KEYCLOAK_DB_PASSWORD" <<'SQL'
CREATE ROLE sergin_app LOGIN PASSWORD :'app_password';
CREATE DATABASE "Sergin_DB" OWNER sergin_app;
CREATE ROLE keycloak LOGIN PASSWORD :'keycloak_password';
CREATE DATABASE keycloak OWNER keycloak;
SQL
