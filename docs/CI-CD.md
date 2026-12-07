# CEPEM CI/CD and staging

This document describes the deployment pipeline for **CEPEM** and
**CEPEM-website**. Production and staging run side by side on one Linux
server under `/opt/cepem`.

> **First run:** until the GitHub Environments, secrets/variables and
> `/opt/cepem` are prepared (sections below), the CI jobs pass but the deploy
> jobs stop with explicit “secret/variable is not set” errors. That is
> intentional fail-closed behaviour, not a broken pipeline.

## Branch model

| Branch | Purpose | Pipeline |
| --- | --- | --- |
| `main` | Production | CI → build/push images → **manual approval** → deploy production |
| `development` | Managers' test version | CI → build/push images → automatic deploy staging |
| `refactor`, `ci-cd-creation`, feature branches | Development | CI only (plus manual deploy) |

`development` is created from the CI/CD branch once and is the branch that
testers see on `https://staging.<domain>`. After every merge to `main`, merge
`main` back into `development`; the `Development contains main` CI job blocks a
staging deploy when the branch is behind.

## What happens on a merge to `main`

1. `CI/CD` runs all existing checks (backend tests, AI tests, frontend
   tests/build, lint, E2E, Compose validation).
2. `EF Core migrations on a fresh MySQL` applies every migration to an empty
   MySQL 8 database and fails when the model has pending changes.
3. `Destructive migration review` fails a PR that adds `DropTable`,
   `DropColumn`, `RenameTable`, raw `DROP TABLE`/`DROP COLUMN`, etc. unless the
   PR has the `allow-destructive-migration` label.
4. Four images (healthcare-api, database-api, ai-service, frontend) are built
   from the exact commit, pushed to GHCR as `sha-<full-commit>`, and scanned
   by Trivy (CRITICAL/HIGH, fixed CVEs only).
5. The `production` GitHub Environment requires a reviewer. After approval,
   Ansible:
   - pulls the immutable tags,
   - creates a pre-deploy database backup,
   - runs `docker compose up --wait`,
   - runs local health checks and checks `build_number.txt`,
   - automatically rolls back to the previous tag if the containers or smoke
     test fail.
6. A public smoke test checks `https://<prod-domain>/`,
   `/health` and the deployed build number.

Staging follows the same flow from `development`, but deploys automatically
and does not require approval. It also runs on lower ports:

| Service | Production | Staging |
| --- | --- | --- |
| frontend | `127.0.0.1:3000` | `127.0.0.1:3100` |
| healthcare-api | `127.0.0.1:5000` | `127.0.0.1:5100` |
| database-api | `127.0.0.1:5001` | `127.0.0.1:5101` |
| website frontend | `127.0.0.1:3011` | `127.0.0.1:3111` |
| website backend | `127.0.0.1:8001` | `127.0.0.1:8101` |
| Mailpit (staging only) | — | `127.0.0.1:8025` |

## One-time server setup

### 1. DNS

Create A records for:

- `PROD_DOMAIN` (application, e.g. `cepem.example.com`)
- `STAGING_DOMAIN` (e.g. `staging.cepem.example.com`)
- `PROD_WEB_DOMAIN` (website, e.g. `www.cepem.example.com`)
- `STAGING_WEB_DOMAIN` (e.g. `staging-web.cepem.example.com`)

All four must resolve to the same server before `bootstrap.yml` runs, because
Certbot validates them over HTTP.

### 2. Server prerequisites

- Ubuntu/Debian with Docker Engine and Docker Compose v2.20+.
- `nginx`, `certbot` and `python3-certbot-nginx` (the Ansible nginx role
  installs them).
- A deploy user with passwordless `sudo` (Ansible uses `become`).
- Ports 80/443 open; application ports stay on loopback.
- `rsync`, `flock` (`util-linux`), `curl`, `gzip`, `gpg` (installed by Ansible).

### 3. GHCR read token

Create a GitHub fine-grained token with **read:packages** access and store it
on the server:

```bash
sudo install -d -m 0750 /opt/cepem
sudo install -m 0600 /dev/null /opt/cepem/.ghcr_token
sudo nano /opt/cepem/.ghcr_token   # paste the token, one line, no quotes
```

Ansible verifies the file and `deploy-env.sh` uses it for `docker login`.
The token is never stored in GitHub.

### 4. GitHub repository settings (CEPEM)

**Environments** → create:

- `production` — add required reviewers (this is the deploy gate).
- `staging` — no reviewers.

**Secrets**:

| Secret | Meaning |
| --- | --- |
| `DEPLOY_HOST` | Server hostname/IP |
| `SSH_PRIVATE_KEY` | Private key for the deploy user |
| `SSH_KNOWN_HOSTS` | `ssh-keyscan -H <host>` output |
| `VITE_SENTRY_DSN` | Optional frontend Sentry DSN |
| `WEBSITE_REPO_TOKEN` | Optional PAT to check out a private CEPEM-website |

**Variables**:

| Variable | Example |
| --- | --- |
| `PROD_DOMAIN` | `cepem.example.com` |
| `STAGING_DOMAIN` | `staging.cepem.example.com` |
| `PROD_WEB_DOMAIN` | `www.cepem.example.com` |
| `STAGING_WEB_DOMAIN` | `staging-web.cepem.example.com` |
| `ACME_EMAIL` | `admin@example.com` |
| `DEPLOY_USER` | `olda` |
| `VITE_GRAFANA_URL` | `https://cepem.example.com/grafana` (optional) |

**Branch protection** on `main`: require the `CI/CD` workflow; this is also
required for Dependabot auto-merge.

### 5. First migration to `/opt/cepem`

Run during a maintenance window. The playbook copies `.env` and `data/`, makes
a database backup, stops the legacy stack and starts the new pull-only stack.
Named Docker volumes are preserved.

```bash
cd deploy/ansible
export DEPLOY_HOST=... DEPLOY_USER=... DEPLOY_SSH_KEY=~/.ssh/id_ed25519

# Install directories, scripts, Docker networks and the cron job
ansible-playbook -i inventory/hosts.yml playbooks/bootstrap.yml --skip-tags nginx \
  -e cepem_domain=$PROD_DOMAIN -e staging_domain=$STAGING_DOMAIN \
  -e website_domain=$PROD_WEB_DOMAIN -e website_staging_domain=$STAGING_WEB_DOMAIN

# Move production + website and deploy the first image tags
ansible-playbook -i inventory/hosts.yml playbooks/migrate-to-opt.yml \
  -e image_tag=sha-<commit> \
  -e website_image_tag=sha-<commit> \
  -e website_src=/path/to/CEPEM-website
```

`image_tag` must exist in GHCR (push `main` once first). The playbook refuses
to stop production or the website without a replacement image tag.

After the migration:

- update any host `cron`/systemd timer that still points to
  `/home/olda/programovani/CEPEM/scripts/backup_daily.sh` so it uses
  `/opt/cepem/prod/scripts/backup_daily.sh`;
- disable the legacy nginx site once the new config validates;
- keep `/opt/cepem/backups/legacy/` until a restore test passes.

### 6. Staging environment files

Create the secrets once; Ansible never overwrites `.env`.

```bash
sudo cp /opt/cepem/staging/.env.staging.example /opt/cepem/staging/.env
sudo chmod 600 /opt/cepem/staging/.env
sudo nano /opt/cepem/staging/.env
```

Important values:

- `STAGING_DOMAIN_NAME` and `FRONTEND_PUBLIC_URL`
- `MYSQL_*` — use `MYSQL_USER=cepem_user` and a staging-only database name
- `PHOTO_ENCRYPTION_*` and `DOCUMENT_ENCRYPTION_*` — **copy the production
  values**; otherwise restored uploads cannot be decrypted
- `SERVICE_AUTH_KEY` and `PUBLIC_SERVICE_KEY` — staging-only values
- `SMTP_HOST=mailpit`, `SMS_PROVIDER=log`, reminders disabled

Website staging:

```bash
sudo install -d -m 0750 /opt/cepem/website-staging
sudo cp /path/to/CEPEM-website/.env.example /opt/cepem/website-staging/.env
sudo chmod 600 /opt/cepem/website-staging/.env
```

Set `DATABASE_API_BASE_URL=http://database-api:5001`,
`CEPEM_NETWORK=cepem_staging_network`,
`DATABASE_API_SERVICE_KEY` = staging `PUBLIC_SERVICE_KEY`,
`CORS_ALLOW_ORIGINS=https://<STAGING_WEB_DOMAIN>` and
`VITE_API_BASE_URL=https://<STAGING_WEB_DOMAIN>`.

The production website `.env` is copied from the legacy checkout by
`migrate-to-opt.yml`.

### 7. nginx and certificates

After DNS resolves:

```bash
ansible-playbook -i inventory/hosts.yml playbooks/bootstrap.yml \
  -e cepem_domain=$PROD_DOMAIN -e staging_domain=$STAGING_DOMAIN \
  -e website_domain=$PROD_WEB_DOMAIN -e website_staging_domain=$STAGING_WEB_DOMAIN \
  -e acme_email=$ACME_EMAIL
```

This obtains certificates with Certbot, installs four nginx sites
(`cepem-app`, `cepem-app-staging`, `cepem-website`,
`cepem-website-staging`), validates with `nginx -t` and reloads. Staging
responses carry `X-Robots-Tag: noindex, nofollow`.

If the legacy `sites-enabled/cepem` file still exists, disable it after the
new config validates:

```bash
sudo rm /etc/nginx/sites-enabled/cepem
sudo nginx -t && sudo systemctl reload nginx
```

## Staging database refresh

The staging database is a **clone of production**, rebuilt weekly on Sunday at
00:15 server time (configurable with `staging_refresh_*` variables). For a
nightly refresh set `staging_refresh_weekday: "*"` and
`staging_refresh_hour: "0"`.

`refresh-staging-db.sh`:

1. `mysqldump --single-transaction` from the production container (no
   production downtime).
2. Stops staging application containers.
3. Drops/recreates `cepem_healthcare_staging` and restores the dump.
4. `rsync --delete` production photos and documents into staging.
5. Starts staging `database-api` first; it applies the **development-branch
   EF Core migrations** on top of the production schema.
6. Starts the rest of staging and runs the staging smoke test.

If a development migration fails on production data, staging stays down and
the cron log contains the error. That is the intended safety gate. The next
successful refresh rebuilds it.

The database dump and the upload `rsync` are not one atomic snapshot. A test
record created exactly during the refresh window can reference a file that is
not in the copied set yet; the next refresh fixes it. This is acceptable for a
test clone and does not affect production.

Manual refresh: **Actions → Refresh staging database → Run workflow**.
Logs: `/opt/cepem/logs/staging-refresh.log`.

### No external e-mail or SMS from staging

- SMTP points to Mailpit. Messages are captured, not sent.
- Mailpit UI: `ssh -L 8025:127.0.0.1:8025 <user>@<host>` then
  <http://127.0.0.1:8025>.
- SMS uses the `log` provider with an empty endpoint.
- `INTAKE_REMINDER_ENABLED=false` and `SMS_REMINDER_ENABLED=false`, so a
  restored production clone cannot send a burst of reminders.

## Website pipeline

CEPEM-website has its own CI in its repository:

1. TypeScript check/build, Python import check, Docker build, Trivy scan.
2. On `main` / `development`, push two images to
   `ghcr.io/olda-hal/cepem-website/{frontend,backend}:sha-<commit>`.
3. Dispatch `Deploy CEPEM website` in this repository with the environment
   and image tag (requires the `CEPEM_DISPATCH_TOKEN` secret in the website
   repository, a fine-grained PAT with Actions: write on CEPEM).

The CEPEM workflow checks out the website repo (Compose files), runs the
Ansible `deploy-website.yml` playbook and smoke tests the public URL. The
website production deployment also waits for the `production` environment
approval.

## Operations

### Manual deploy of any branch

**Actions → Manual deploy** — builds images from the chosen branch and
deploys to staging or production (production still requires approval).

### Rollback

**Actions → Rollback** — choose `prod`, `staging`, `website-prod` or
`website-staging`. The deploy scripts also roll back automatically when
containers or local health checks fail.

A rollback only swaps images. It cannot undo migrations that were already
applied. If a destructive migration caused the failure, restore the pre-deploy
backup first:

```bash
ls -lh /opt/cepem/backups/pre-deploy/
```

### Destructive migrations

Add the `allow-destructive-migration` label to the PR. The label is reviewed by
a human; the automatic check then passes. On `main` the check is skipped
because the PR review already happened.

### Trivy findings

The build fails on fixable CRITICAL/HIGH CVEs. Add a narrowly scoped entry to
`.trivyignore` with a reason and expiry date, or update the base image.

### Image retention

- GHCR: weekly workflow keeps the 20 newest versions of each package.
- Server: every deploy prunes unused images older than 14 days. Running
  containers and recent rollback images are kept.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| `GHCR token file is missing` | `/opt/cepem/.ghcr_token`, mode 0600 |
| `target .env is missing` | `/opt/cepem/{prod,staging}/.env`; Ansible never creates secrets |
| Ansible SSH failure | `DEPLOY_HOST`, `SSH_PRIVATE_KEY`, `SSH_KNOWN_HOSTS` |
| Certbot fails | DNS A record for all four domains, port 80 reachable |
| Staging database-api unhealthy after refresh | `docker compose -p cepem-staging logs database-api`; a development migration failed |
| Public smoke fails but containers are healthy | nginx config, `nginx -t`, certificate, `STAGING_DOMAIN`/`PROD_DOMAIN` variables |
| Deploy rolled back automatically | `/opt/cepem/logs/deploy.log` and `docker compose logs` |

## Security notes

- Secrets live only on the server (`/opt/cepem/**/.env`, `.ghcr_token`) and in
  GitHub Environments; they are never committed.
- Staging contains real patient data because it is a production clone. It is
  protected by the normal application login, a separate hostname and
  `noindex`; do not share the URL publicly. Consider adding a VPN/IP allowlist
  if the test group grows.
- Mailpit contains password-reset links; it is bound to loopback only.
- Production deploys require a GitHub Environment approval. The approval is
  the human decision point for migrations and patient-data changes.
