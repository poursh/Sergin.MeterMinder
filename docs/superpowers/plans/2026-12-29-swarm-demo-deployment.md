# Swarm demo deployment Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** MeterMinder runs as a demo at `https://meters.sergin-stack.ir`, from images that GitHub Actions builds and a person releases in Portainer.

**Architecture:** One workflow pushes three private images to GHCR. One Swarm stack file, deployed by Portainer from this repo, runs them with Postgres, Keycloak and the Aspire dashboard on nginx's existing network. A rehearsal in a throwaway Swarm on the developer's PC proves the files before the server sees them.

**Tech Stack:** GitHub Actions, GHCR, Docker Swarm, Portainer 2.45, nginx, Postgres 17, Keycloak 26.7.4, Aspire dashboard 13.5.2, bash.

**Spec:** `docs/superpowers/specs/2026-12-29-swarm-demo-deployment-design.md`

## Global Constraints

- No C# change. The Compose setup in `docker-compose/` does not change.
- No password, token or licence in Git, in an image or in a build log. No value from `docker-compose/` is used again.
- Never make a GHCR package public. GitHub does not allow the change back.
- Images: `ghcr.io/poursh/sergin.meter-minder.{hosts-all,hosts-connector,device-simulator}`. The server uses full commit SHA tags.
- No service publishes a port.
- Every password and token has letters and digits only.
- Work in the worktree `swarm-demo`. Commit and push only when the user asks. No `Co-Authored-By` trailer.
- Live checks run in Docker only, never as Windows programs. Stop with `down`, never `down -v`.

## Changes after the rehearsal and the review

These replace what the tasks below say. The spec and `deploy/swarm/README.md` hold the final form.

- The workflow pushes with a separate `GHCR_TOKEN`, without a source label and without `packages: write`. It stops before the build unless the package exists, is private and has no linked repo. The user creates the packages first.
- The workflow has no `concurrency` group: GitHub cancels waiting runs, which would leave commits without images.
- The dashboard does not read forwarded headers, and nginx corrects its redirects and its cookie.
- The database has the alias `meterminder-database`.
- Memory limits: `identity` 896 MB, `simulator` 192 MB.
- Passwords are changed in Keycloak's admin pages, not with `kcadm.sh`.

## Review Focus

- A stack variable is missing or empty: the deployment stops and names it. It must not start with an empty password (Task 2).
- Another stack on nginx's network also has a service called `identity`: the app still reaches its own Keycloak (Task 2).
- The database is not ready when the app starts: the app restarts until it works, with no help (Task 5).
- The reset script runs from a clone at another commit than the deployed one: it stops before it deletes anything (Task 4).
- nginx reloads or restarts while MeterMinder is down: nginx starts, and its other sites still work (Task 3).

## Decisions for all tasks

Stack name: `meterminder`. Portainer variables:

| Variable | Use |
|---|---|
| `IMAGE_TAG` | Full commit SHA of the three images |
| `EDGE_NETWORK` | nginx's network. Default `sergin-stack_sergin-network` |
| `POSTGRES_PASSWORD` | Superuser `postgres` |
| `APP_DB_PASSWORD` | Role `sergin_app`, owner of `Sergin_DB` |
| `KEYCLOAK_DB_PASSWORD` | Role `keycloak`, owner of `keycloak` |
| `KEYCLOAK_ADMIN_PASSWORD` | Keycloak administrator `admin` |
| `OIDC_CLIENT_SECRET` | Client `sergin-meterminder` |
| `ADMIN_ROOT_PASSWORD` | User `admin.root` |
| `DEMO_USERS_PASSWORD` | The other six users |
| `DASHBOARD_TOKEN` | Aspire dashboard login |
| `TICKERQ_LICENSE_PATH` | Optional, for example `/run/tickerq/<file>`. Default empty |

---

### Task 1: The image workflow

**Files:** Create `.github/workflows/images.yml`.

**Interfaces:** Produces the three images with the tags `<full SHA>` and `main`. Consumes the Actions secret `SUBMODULES_TOKEN`.

- [ ] **Step 1: Write the workflow** with these fixed choices:
  - Triggers: `push` to `main`, and `workflow_dispatch`. No `pull_request`. `concurrency: images`, without cancelling a running build.
  - Permissions: `contents: read`, `packages: write`. Runner `ubuntu-latest`, `timeout-minutes: 60`.
  - One matrix job for each image, with the Dockerfiles that `docker-compose.yml` names and the repo root as context.
  - `actions/checkout` v7.0.1 with `submodules: recursive`, `token: ${{ secrets.SUBMODULES_TOKEN }}` and `persist-credentials: false`.
  - `docker/login-action` v4.8.0, `docker/setup-buildx-action` v4.4.1, `docker/build-push-action` v7.4.0. Pin every action to its commit SHA, with the version in a comment.
  - Build: `platforms: linux/amd64`, `push: true`, `provenance: false`, no `cache-from` or `cache-to`, label `org.opencontainers.image.source=https://github.com/poursh/Sergin.MeterMinder`.
  - Job environment `DOCKER_BUILD_RECORD_UPLOAD: false` and `DOCKER_BUILD_SUMMARY: false`. Anyone with a GitHub account can download the artifacts of a public repo.
- [ ] **Step 2: Add two guard steps**
  - Before the build: fail if `.git/config` or any `config` file under `.git/modules` contains `x-access-token` or `AUTHORIZATION`.
  - After the push: `docker logout ghcr.io`, then `docker manifest inspect` of the pushed tag. Pass only if it fails with `denied` or `unauthorized`. Fail if it succeeds, with the message "PACKAGE IS PUBLIC", and also on any other error.
- [ ] **Step 3: Lint.** Run `docker run --rm -v "<worktree>:/repo" -w /repo rhysd/actionlint:latest`. Expected: no output, exit 0.

GitHub can run the workflow only after it is on `main`, so its real test is in Task 7.

### Task 2: The stack, the databases and the realm

**Files:** Create `deploy/swarm/stack.yml`, `deploy/swarm/init-databases.sh`, `deploy/swarm/sergin-realm.json`, `deploy/swarm/.gitattributes` (`*.sh text eol=lf`).

**Interfaces:** Produces the services `meterminder_{app,connector,simulator,database,identity,dashboard}`. On `edge` and `internal`: aliases `meterminder-app` (8080), `meterminder-identity` (8080), `meterminder-dashboard` (18888, OTLP 18889).

- [ ] **Step 1: Write `init-databases.sh`.** With `psql -v ON_ERROR_STOP=1` as `postgres`, create the roles `sergin_app` and `keycloak` (`LOGIN`, no superuser), then `"Sergin_DB"` and `keycloak`, each owned by its role. Passwords come from `APP_DB_PASSWORD` and `KEYCLOAK_DB_PASSWORD`.
- [ ] **Step 2: Write `sergin-realm.json`** from the development realm, with these differences:
  - `sslRequired: external`, `bruteForceProtected: true`.
  - Client secret `${OIDC_CLIENT_SECRET}`. `rootUrl` and `webOrigins` are `https://meters.sergin-stack.ir`, the only redirect address is `https://meters.sergin-stack.ir/signin-oidc`, and the logout address is `https://meters.sergin-stack.ir/*`.
  - No `dev` user. `admin.root` has `${ADMIN_ROOT_PASSWORD}`, the other six `${DEMO_USERS_PASSWORD}`.
- [ ] **Step 3: Write `stack.yml`** with `version: "3.8"`, which older `docker stack` parsers need.
  - Every variable without a default is written as `${NAME:?NAME is not set}`.
  - Every service: `replicas: 1`, `endpoint_mode: dnsrr`, `restart_policy` `any` with a delay of 10 s and no attempt limit, `update_config.order: stop-first`, and the memory limit from the spec.
  - Networks: `edge` (external, `name: ${EDGE_NETWORK:-sergin-stack_sergin-network}`) and `internal` (overlay).
  - The realm and the init script are Swarm configs named `meterminder_realm_v1` and `meterminder_init_databases_v1`. Swarm cannot change a config, so a comment says: raise the number with every change of the file.
  - Volumes: `database-data`, `simulator-state` (at `/var/simulator`), `tickerq` (at `/run/tickerq`, read-only).

| Service | Settings |
|---|---|
| `app` | The Development, forwarded-headers and `Sergin__Auth__*` values from the spec. `MetadataAddress` uses `meterminder-identity`. Connection string: host `database`, user `sergin_app`. `OTEL_EXPORTER_OTLP_ENDPOINT=http://meterminder-dashboard:18889`. `Sergin__Tasks__TickerQ__LicensePath=${TICKERQ_LICENSE_PATH:-}` |
| `connector` | `DOTNET_ENVIRONMENT=Development`, the same connection string and OTLP address |
| `simulator` | The values of the Compose service, with `Simulator__ConnectorHost=connector` |
| `database` | `POSTGRES_PASSWORD` and the two role passwords. Health check `pg_isready -U postgres` |
| `identity` | `start --import-realm`, the `KC_*` values from the spec, administrator `admin` through `KC_BOOTSTRAP_ADMIN_*`, the three realm secrets as environment variables, `KC_DB=postgres`, `KC_DB_URL=jdbc:postgresql://database:5432/keycloak`, `KC_HEALTH_ENABLED=true`, `JAVA_OPTS_KC_HEAP=-XX:MaxRAMPercentage=50 -XX:InitialRAMPercentage=20` (the default 70 leaves too little of 768 MB for the rest of Java). The health check of the Compose service with `start_period: 180s` |
| `dashboard` | `Dashboard__Frontend__AuthMode=BrowserToken`, `Dashboard__Frontend__BrowserToken`, `Dashboard__Otlp__AuthMode=Unsecured`, `ASPIRE_DASHBOARD_FORWARDEDHEADERS_ENABLED=true`, `Dashboard__TelemetryLimits__MaxLogCount` and `MaxTraceCount` 10000 |

  - The app's health check opens port 8080 with bash's `/dev/tcp`, with `start_period: 300s`. The app opens that port only after its migrations. The Connector has none, because a probe would look like a meter that dials in.
- [ ] **Step 4: Check the file.** With dummy values, `docker stack config -c deploy/swarm/stack.yml` exits 0 and shows no `published`. Without `POSTGRES_PASSWORD` it fails with `POSTGRES_PASSWORD is not set`. Repeat for each variable without a default.

### Task 3: nginx

**Files:** Create `deploy/swarm/nginx/meterminder.conf`.

**Interfaces:** Consumes the three aliases of Task 2. The present `default.conf` stays and does the redirect to HTTPS.

- [ ] **Step 1: Write three `listen 443 ssl` blocks** for `meters`, `auth` and `monitoring` under `sergin-stack.ir`, with the certificate paths and protocols of `default.conf`.
  - `resolver 127.0.0.11 valid=10s;` and `proxy_pass` to a variable, so that nginx starts without the stack.
  - `map $http_upgrade $meterminder_connection_upgrade`: a name that no other file in `conf.d` will use.
  - `meters` and `monitoring`: HTTP/1.1, the upgrade headers, `proxy_read_timeout` and `proxy_send_timeout` of `1h`.
  - All: `Host $host`, `X-Forwarded-For $remote_addr`, `X-Forwarded-Proto https`, `X-Forwarded-Host $host`, `proxy_buffer_size 32k`, `proxy_buffers 8 32k`, `proxy_busy_buffers_size 64k`, `large_client_header_buffers 4 32k`.
  - `monitoring`: `/meter-minder` and `/meter-minder/` answer 302 to `/`.
- [ ] **Step 2: Check** in an `nginx:stable` container, with the server's present `default.conf` beside it and a self-signed certificate. No MeterMinder service runs. Expected: `nginx -t` is successful without a "conflicting server name" warning, nginx starts, `meters` gives 502, and another name such as `x.sergin-stack.ir` still gives the welcome page.

### Task 4: The reset script

**Files:** Create `deploy/swarm/reset-demo-data.sh`.

**Interfaces:** `reset-demo-data.sh [--force] [--stack meterminder] [--timeout 300]`. Exit 0 on success, 1 on any failure or refusal. Reads `docker-compose/.files/seed/dev-seed.sql` and `dev-seed-users.sql` from its own clone.

- [ ] **Step 1: Write the script** with `set -euo pipefail`, in the order of `reset-dev-data.ps1` and with its expected numbers: 1020 profiles, 800 behind DCUs, 364 that expect a firmware, 0 unmatched. The differences:
  - Before it deletes, it checks that the four services exist, that the database container runs on this node, and that `git rev-parse HEAD` is the tag of the app's image. If not, it prints the `git checkout <tag>` to run.
  - It finds a container by the label `com.docker.swarm.service.name=<stack>_<service>`.
  - Stop: scale to 0, then wait until no such container runs. Start: scale to 1 with `--detach`.
  - `CREATE DATABASE "Sergin_DB" OWNER sergin_app`. Seeds run as `postgres` through standard input.
  - The app is ready when its container is `healthy`.
  - It never touches the database `keycloak`.
  - A failure after the delete says that the data is incomplete and that the script must run again. It leaves the simulator stopped.
- [ ] **Step 2: Lint.** `docker run --rm -v "<worktree>/deploy/swarm:/mnt" koalaman/shellcheck:stable reset-demo-data.sh init-databases.sh`. Expected: no output.

The script runs for real in Task 5.

### Task 5: Rehearsal in a throwaway Swarm

**Files:** None in the repo. Rehearsal files go in the session's scratch folder.

**Needs first:** free space on Docker's disk on the PC. **The user decides how:** remove the build cache, or raise the disk limit in Docker Desktop. Do not prune without that decision. Also check `docker ps` first.

- [ ] **Step 1: Build.** Initialise the submodules in the worktree, then build the three images under their GHCR names, with a local commit's SHA as tag. Do not push.
- [ ] **Step 2: Start** a `docker:29-dind` container from a scratch Compose file, project `mmswarm`, with port 443 on `127.0.0.1` only and a memory limit of 3.8 GB. Inside it: `docker swarm init`, load the images, deploy a copy of the user's nginx stack as `sergin-stack` with a self-signed certificate, and deploy `stack.yml` as `meterminder`. Deploy everything at once, so that the app meets an unready database. On the nginx network, also run another container with the alias `identity`, which must not disturb the login.
- [ ] **Step 3: Run `reset-demo-data.sh`** inside, from a clone at the image's commit. Expected: exit 0 and the four numbers. Then from a clone at another commit: exit 1, and the device count is unchanged. Then answer something other than `reset`: exit 1, and nothing changed.
- [ ] **Step 4: Walk through it** in a headless browser that maps the three names to `127.0.0.1`:
  - `meters` leads to `https://auth.sergin-stack.ir/...` and back, signed in as `admin.root`. A page stays live for five minutes. Logout works.
  - `admin.root` / `admin.root` and `dev` / `dev` are refused.
  - Devices are online, and one meter read succeeds.
  - `https://auth.sergin-stack.ir/admin` opens and accepts the administrator.
  - `monitoring` refuses a visitor without the token, accepts it, and shows logs of both hosts. `/meter-minder` ends at `/`.
- [ ] **Step 5: Test a release.** Deploy again with a second tag of the same images. Expected: data and login stay, and `database` and `identity` do not restart.
- [ ] **Step 6: Measure.** Record `docker stats` for each service after 15 minutes with the full fleet, and check that no container was stopped for memory. Correct the limits in `stack.yml` and the spec. If the sum does not fit in 3.1 GB, make the fleet smaller through `Simulator__*__Count` in `stack.yml`, and tell the user.
- [ ] **Step 7: Stop** with `docker compose -p mmswarm down`. Fix what failed, and repeat the steps it touches.

### Task 6: The guide

**Files:** Create `deploy/swarm/README.md`. Modify `docs/architecture/hosts.md` (a link in "The two hosts").

- [ ] **Step 1: Write the README** for someone who knows Docker but not this repo, with exact commands:
  1. **First setup**, in the order of Task 7, with the variable table and `openssl rand -hex 24` for each secret.
  2. **Release** and **going back**. Going back over a table change also needs a reset.
  3. **Reset the demo data**, with the `git fetch` and `git checkout <IMAGE_TAG>` before it.
  4. **Change a password.** Keycloak users with `kcadm.sh`, because the realm is imported only once. Database roles with `ALTER ROLE` and the stack variable.
  5. **Turn on saved schedules** with a TickerQ licence. The licence never goes in Git.
  6. **Faults:** the image cannot be pulled, the login returns to `http://`, 502 from nginx, a container stopped for memory, "only updates to Labels are allowed" (raise the config's number).
  7. Warnings: never make a package public. Type the dashboard token into its page and do not open a link that holds it, because nginx logs addresses.
- [ ] **Step 2: Check** that every command in it was run in Task 5 or is marked as run on the server only, and that every link works.

### Task 7: Release

- [ ] **Step 1 (Claude, after the user says so):** commit, push `feature/swarm-demo-deployment`, and open the PR.
- [ ] **Step 2 (user), before the merge:** create a fine-grained token for `poursh/Sergin.Dlms` only, with Contents: Read-only. Save it as the Actions secret `SUBMODULES_TOKEN` of `Sergin.MeterMinder`.
- [ ] **Step 3 (user):** merge. **Claude** watches the run. Expected: three green jobs, and the "package is private" step passed in each.
- [ ] **Step 4 (user), on the server:** add 2 GB of swap.
- [ ] **Step 5 (user), in Portainer:** add the registry `ghcr.io` with a classic token that has only `read:packages`. Create the stack `meterminder` from the repo, reference `refs/heads/main`, path `deploy/swarm/stack.yml`, with the variables. No automatic updates.
- [ ] **Step 6 (user), on the server:** copy `meterminder.conf` to `/home/sergin-stack/nginx`, run `nginx -t` in the nginx container, and reload only if it is successful.
- [ ] **Step 7 (user), on the server:** clone the repo without submodules, check out the tag, and run `reset-demo-data.sh`.
- [ ] **Step 8 (user):** sign in to Keycloak's admin pages and turn on two-step login.
- [ ] **Step 9 (both):** go through "On the server" under "Checks" in the spec. Claude checks from outside: the login redirect, the refused development passwords, the dashboard login, and closed ports 4056, 4059, 5432 and 8080. The user checks the rest and sends `docker stats --no-stream`.
