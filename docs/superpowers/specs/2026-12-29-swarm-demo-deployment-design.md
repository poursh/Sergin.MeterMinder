# Demo deployment to Docker Swarm

Status: approved, 2026-12-29. Size: a project (one workflow, one stack, server setup; no C# change).

## Intent

Run MeterMinder on an existing Ubuntu server at `https://meters.sergin-stack.ir`, for development tests and demos. The
server runs Docker Swarm, managed with Portainer. Another stack there holds nginx, the public reverse proxy.

Today the repo can only run on a developer machine: a Compose file with fixed container names, local builds, `localhost`
addresses and test passwords that are public in this repo.

## Goals

- A visitor signs in at the public address and sees the test fleet live: 1000 meters and 20 DCUs, played by the simulator.
- Each merge to `main` gives a set of images named after its commit. A person decides when the server runs them.
- Going back to older code takes one changed value in Portainer.
- One command on the server resets the demo data.
- No password, token or licence is in Git, in an image or in a build log.

## Non-goals

- Real meters or DCUs. Ports 4056 and 4059 stay closed.
- A production setup: backups, high availability, more than one copy of a service, monitoring.
- Running outside Development mode. Production migrations and a first administrator are separate work.
- Automatic deployment after a merge, and running the tests in GitHub Actions.

## What would make this a failure

- A login from the public repo works on the server.
- Compiled or source code of the private `Sergin.Dlms` becomes public.
- A merge changes the site during a demo.

## Known facts

Checked from outside on 2026-12-29:

- `meters.sergin-stack.ir` resolves, redirects HTTP to HTTPS, and shows the nginx welcome page.
- Its certificate is for `*.sergin-stack.ir`, so it also covers `auth.sergin-stack.ir`. It ends on 2027-03-29.

From the code:

- The app creates and updates its tables at start in Development only. The same holds for TickerQ's tables.
- `DevUser` mode has no login. The server must use `Keycloak` mode.
- The Connector's `DevSeed` (test keys, device profiles) runs in Development only.
- Data Protection keys are in the database (`cn.data_protection_keys`), so logins survive a new app container.

From the user, 2026-12-29:

- The server is x86_64 with one Swarm node. It has 3.8 GB memory, 3.1 GB of it available, and no swap.
- It reaches `ghcr.io` and `quay.io`. Portainer is 2.45.6.
- nginx (`nginx:stable`) reads `/home/sergin-stack/nginx` as `conf.d` and `/etc/letsencrypt`. It is on the overlay network
  `sergin-network` of its own stack.
- `auth` and `monitoring` under `sergin-stack.ir` already resolve to the server. There is no wildcard DNS record.

Tested on 2026-12-29: Aspire dashboard 13.5.2 does not work under a sub-path. With a path base or an `X-Forwarded-Prefix`
header it still answers 404, or links to `/`. Its documentation names no setting for this.

- The full name of nginx's network is `sergin-stack_sergin-network`. Its `conf.d` holds only `default.conf`: port 80 redirects
  `*.sergin-stack.ir` to HTTPS, and port 443 shows the welcome page for `*.sergin-stack.ir`. A block with an exact name wins
  over that wildcard, so `default.conf` does not change.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| A (chosen by the user) | GitHub Actions builds, GHCR stores, Portainer deploys. | Repeatable, easy to go back, no build load on the server. Needs three tokens. |
| B | A script on the developer's PC builds and pushes to GHCR. | Fastest start. Depends on that PC and on what is checked out there. |
| C | The server clones the repo and builds. | No registry. Uses the server's CPU, memory and disk, keeps a private-repo token there, and suits one node only. |

The user also approved the flow with a manual step in Portainer.

## Design

### Overview

```text
merge to main -> GitHub Actions -> GHCR (private) -> Portainer, by hand -> Swarm

browser -> nginx (TLS) -> app:8080        meters.sergin-stack.ir
                       -> identity:8080   auth.sergin-stack.ir
                       -> dashboard:18888 monitoring.sergin-stack.ir
app, identity, connector -> database
app, connector -> dashboard (logs, traces, metrics)
simulator -> connector (4056, 4059)       inside the stack only
```

### Files

| File | Content |
|---|---|
| `.github/workflows/images.yml` | Builds and pushes the three images |
| `deploy/swarm/stack.yml` | The stack |
| `deploy/swarm/sergin-realm.json` | The Keycloak realm, with placeholders for every secret |
| `deploy/swarm/init-databases.sh` | Creates the two databases and their owners |
| `deploy/swarm/nginx/meterminder.conf` | One HTTPS server block for each address, to copy into `/home/sergin-stack/nginx` |
| `deploy/swarm/reset-demo-data.sh` | Empties and fills the demo database |
| `deploy/swarm/README.md` | First setup, release, going back, reset, faults |

`docs/architecture/hosts.md` gets a link to the README. The Compose setup does not change.

### Images

- The workflow runs on a push to `main` and by hand. It never runs for a pull request.
- Images: `ghcr.io/poursh/sergin.meter-minder.hosts-all`, `...hosts-connector` and `...device-simulator`.
- Tags: the full commit SHA, and `main` for the newest. The server uses SHA tags only.
- A classic token with only `write:packages` pushes. It is the Actions secret `GHCR_TOKEN`. `GITHUB_TOKEN` and the label
  `org.opencontainers.image.source` are not used, because each links the package to this public repo. GitHub's documentation
  says that readers of a linked repo can read the package, and that forks of a public repo may get access too.
- A fine-grained token with read access to the contents of `Sergin.Dlms` fetches the submodules. It is the Actions secret
  `SUBMODULES_TOKEN`.
- Checkout uses `persist-credentials: false`. `.dockerignore` lets `.git/config` into the build, so a stored token would
  end up in a build layer.
- No GitHub Actions build cache. This repo is public, and a pull request from a fork can read the cache of `main`. The
  cached layers would hold the source of `Sergin.Dlms`.
- No uploaded build record or summary, for the same reason: anyone with a GitHub account can download the artifacts of a
  public repo.
- GitHub's documentation contradicts itself on whether a package that a workflow creates in a public repo is private. So the
  user creates the three packages by hand, with a harmless image. The workflow builds nothing until each one exists, is
  private and has no linked repo. **Never make a package public: GitHub does not allow the change back.**
- The build is for `linux/amd64`.

### Stack

Every service has one copy and restarts after a failure. An update stops the old container before it starts the new one.
`IMAGE_TAG` sets the same version for the three images: the Connector refuses to start when it is older than the app's data.

| Service | Image | Networks | Storage | Memory limit |
|---|---|---|---|---|
| `app` | `hosts-all` | `edge`, `internal` | none | 512 MB |
| `connector` | `hosts-connector` | `internal` | none | 320 MB |
| `simulator` | `device-simulator` | `internal` | volume for its frame counters | 192 MB |
| `database` | `postgres:17-alpine` | `internal` | volume for the data | 384 MB |
| `identity` | `keycloak:26.7.4` | `edge`, `internal` | in `database` | 896 MB |
| `dashboard` | `aspire-dashboard:13.5.2` | `edge`, `internal` | none | 256 MB |

The limits add up to 2.5 GB of the 3.1 GB available. In the rehearsal the containers used about 1.3 GB with the full fleet,
with a peak of 715 MB for Keycloak, and none ran out of memory. The server is measured again. The server gets 2 GB of swap as a
reserve. If the measured use is too high, the simulated fleet is made smaller first.

- `edge` is nginx's existing network, `sergin-network`. The nginx stack does not change. Its full name has the stack's name
  in front, so it is a stack variable. `internal` belongs to the stack. No service publishes a port.
- On `edge`, the services are named `meterminder-app`, `meterminder-identity` and `meterminder-dashboard`, so they cannot clash with other stacks.
  Swarm also puts the short service names on `edge`, so the app calls the other two by these long names.
- Every service uses `endpoint_mode: dnsrr`. Swarm's default virtual address drops a TCP connection that is idle for 15
  minutes, and meters keep theirs open.
- Swarm ignores the start order of Compose. A service that starts too early fails and restarts until its dependency is there.

### App and Connector settings

- `ASPNETCORE_ENVIRONMENT` and `DOTNET_ENVIRONMENT` are `Development`.
- `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` makes the app trust nginx about HTTPS. Without it the login sends Keycloak an
  `http://` return address and fails. This setting trusts any sender, which is safe because only nginx can reach the app.
- `Authority` is `https://auth.sergin-stack.ir/realms/sergin`. `MetadataAddress` is the internal
  `http://meterminder-identity:8080/realms/sergin/.well-known/openid-configuration`, with `RequireHttpsMetadata=false`.
- TickerQ starts without a licence, so saved schedules do not fire. The app mounts a volume at `/run/tickerq`: to turn
  schedules on, put the licence file there and set its path in Portainer.

### Keycloak

- It runs with `start`, not `start-dev`, on its own `keycloak` database.
- `KC_HOSTNAME=https://auth.sergin-stack.ir`, `KC_HOSTNAME_BACKCHANNEL_DYNAMIC=true`, `KC_HTTP_ENABLED=true`,
  `KC_PROXY_HEADERS=xforwarded`.
- The realm is imported at first start. Its placeholders take the client secret and the passwords from the environment. A
  later start skips an existing realm, so a password changed in Portainer later has no effect. Passwords are changed in the
  admin pages.
- The realm allows only the return addresses of `meters.sergin-stack.ir`, requires HTTPS for external callers, and blocks
  repeated wrong passwords.
- Users: the seven that match the seeded roles, from `admin.root` to `inactive.user`. The `dev` user is left out.
  `admin.root` has its own password. The other six share one, which can be given to demo visitors.
- The admin pages are open at `https://auth.sergin-stack.ir/admin`, as the user decided. The first administrator, `admin`, gets a
  long random password. Keycloak calls it temporary, so the setup replaces it with a personal one that has two-step login.

### Aspire dashboard

- It runs at the root of `monitoring.sergin-stack.ir`, as the user decided, because it cannot run under a sub-path.
  `monitoring.sergin-stack.ir/meter-minder` redirects to the root. Another monitoring tool later needs another address.
- The dev setup shows it without a login. Here it asks for a fixed token from the stack variables.
- It does not read forwarded headers. With them, 13.5.2 refuses its own login cookie behind an HTTPS proxy, as the rehearsal
  showed. nginx turns its redirects into `https://` and marks its cookie as `Secure`.
- App and Connector send their telemetry over `internal` only.
- It keeps at most 10,000 logs and 10,000 traces, in memory. A restart empties it.

### nginx

- `meters` and `monitoring` pass WebSocket upgrades and allow long idle connections, which Blazor Server needs.
- All blocks overwrite the `X-Forwarded-*` headers and use larger header buffers, since login cookies are large.
- They look the service names up at request time, so nginx also starts while the stack is down.

### Secrets

Portainer stack variables hold them: the database passwords (`postgres`, app, Keycloak), the Keycloak administrator, the
client secret, the two user passwords and the dashboard token. Anyone who manages Portainer or Docker on the server can read them, which is
accepted for a demo. Values use letters and digits only, so that they are safe in the connection string and in the realm.

### Demo data

`reset-demo-data.sh` does on the server what `reset-dev-data.ps1` does on a PC: stop simulator, Connector and app; make a
new database; start the app; seed; start the Connector; wait for 1020 device profiles; seed again; compare; start the
simulator. It asks before it deletes. It finds containers by their service name and must run on the node that holds the
database.

It also makes the first data, after the first deployment. It runs from a clone of this repo at the deployed commit, without
the submodules. Keycloak is not touched.

## Setup and release

Setup, once:

1. Add 2 GB of swap to the server.
2. Require approval for the workflows of all external contributors, add `SUBMODULES_TOKEN` and `GHCR_TOKEN`, and create the
   three private packages. Then run the workflow.
3. Add `ghcr.io` to Portainer, with a classic token that has only `read:packages`.
4. Create the stack in Portainer from this Git repository, with its variables.
5. Add the nginx file, test it with `nginx -t`, and reload nginx.
6. Run `reset-demo-data.sh`.

Release: wait for the green workflow, set `IMAGE_TAG` in Portainer, then "Pull and redeploy". The site is away for a short
time. Going back: the same, with the older tag. That restores code only. If the newer version changed the tables, reset the
demo data too.

The user does the steps in GitHub settings and Portainer, and on the server. Claude writes the files and has no access to the server.

## Accepted risks

- Development mode can show error details, including stack traces, to visitors.
- Keycloak's admin login is reachable from the internet.
- Demo visitors share a password and can change demo data. A reset repairs it.
- A lost server loses the demo data and the Keycloak users. Both can be made again.
- Build logs are public. A compiler error in `Sergin.Dlms` would show file names and identifiers, not whole files.
- Old images pile up in GHCR. They are removed by hand for now.

## Checks

Before the server:

- `docker stack config` accepts the stack file, and `nginx -t` accepts the blocks.
- The workflow is green, the packages are private, and the images hold no token.

On the server:

1. `https://meters.sergin-stack.ir` leads to the login and back. A page stays live for five minutes without a reload.
2. `admin.root` signs in with the new password. `admin.root` / `admin.root` and `dev` / `dev` fail.
3. After a reset, the online devices connect and a meter read succeeds.
4. The dashboard refuses a visitor without the token, and `/meter-minder` redirects to it. Ports 4056, 4059, 5432 and 8080 do not answer from outside.
5. A redeploy keeps the data and the logins. An older `IMAGE_TAG` starts.
6. Memory use with the full fleet is measured, and the limits are corrected from that. No container is stopped for memory.

## Left to the builder

Versions of the GitHub actions, health check timings, exact nginx buffer sizes and script structure.
