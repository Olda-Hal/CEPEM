#!/usr/bin/env bash
# Emit a complete, non-secret .env for `docker compose config` validation in
# CI. Values are intentionally fake; nothing is started.

set -euo pipefail

cat <<'ENV'
# Production
DOMAIN_NAME=ci.example.com
FRONTEND_PUBLIC_URL=https://ci.example.com
MYSQL_ROOT_PASSWORD=ci-root
MYSQL_DATABASE=cepem_ci
MYSQL_USER=cepem_user
MYSQL_PASSWORD=ci-password
ADMIN_INITIAL_PASSWORD=CiAdmin123!
ADMIN_PASSWORD_CHANGE_REQUIRED=false
DATABASE_API_CONNECTION_STRING=Server=mysql;Database=cepem_ci;User=cepem_user;Password=ci-password;
JWT_SECRET_KEY=ci-jwt-secret-key-that-is-at-least-32-bytes-long
JWT_ISSUER=CI
JWT_AUDIENCE=CI
SERVICE_AUTH_KEY=ci-service-key
PUBLIC_SERVICE_KEY=ci-public-key
PHOTO_ENCRYPTION_KEY=0123456789abcdef0123456789abcdef
PHOTO_ENCRYPTION_IV=0123456789abcdef
DOCUMENT_ENCRYPTION_KEY=fedcba9876543210fedcba9876543210
DOCUMENT_ENCRYPTION_IV=fedcba9876543210
PHOTO_STORAGE_PATH=/app/patient-photos
DOCUMENT_STORAGE_PATH=/app/patient-documents
GF_SECURITY_ADMIN_USER=admin
GF_SECURITY_ADMIN_PASSWORD=ci-grafana-password
IMAGE_TAG=sha-ci
# Staging
STAGING_DOMAIN_NAME=staging.ci.example.com
ENV
