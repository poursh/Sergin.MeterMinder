# The demo server

MeterMinder runs as a demo at `https://meters.sergin-stack.ir`: one Docker Swarm node, managed with Portainer, behind the
nginx of another stack. It is for tests and demos. It runs in Development mode, with a simulated fleet of 1000 meters and 20
DCUs, and has no backups.

```text
merge to main -> GitHub Actions -> GHCR (private) -> Portainer, by hand -> Swarm
```

| Address | Service |
|---|---|
| `https://meters.sergin-stack.ir` | The app |
| `https://auth.sergin-stack.ir` | Keycloak. Its admin pages are at `/admin` |
| `https://monitoring.sergin-stack.ir` | The Aspire dashboard: logs, traces, metrics |
| `https://portainer.sergin-stack.ir` | Portainer |

Why it is built this way: [the design](../../docs/superpowers/specs/2026-12-29-swarm-demo-deployment-design.md).

> **Never make one of the GHCR packages public.** They hold code of the private repo `Sergin.Dlms`, and GitHub does not let a
> public package become private again.

## First setup

### 1. GitHub: tokens and empty packages

The workflow builds nothing until all of this is done, so an early merge does no harm.

1. In the settings of `Sergin.MeterMinder`, Actions, General: require approval for all external contributors.
2. Create a fine-grained personal access token. Repository access: only `poursh/Sergin.Dlms`. Permission: Contents, read-only.
   Save it as the Actions secret `SUBMODULES_TOKEN` of `Sergin.MeterMinder`.
3. Create a classic personal access token with only the scope `write:packages`, which also ticks
   `read:packages`. Untick `repo` if GitHub ticks it. Save it as the Actions
   secret `GHCR_TOKEN`.
4. Create the three packages with a harmless image, on any machine with Docker. The login asks for the token of step 3:

   ```bash
   docker login ghcr.io -u poursh
   docker pull busybox
   for name in hosts-all hosts-connector device-simulator; do
     docker tag busybox ghcr.io/poursh/sergin.meter-minder.$name:placeholder
     docker push ghcr.io/poursh/sergin.meter-minder.$name:placeholder
   done
   docker logout ghcr.io
   ```

5. Open each package on GitHub. It must be **private**, and it must not name a repository. Never choose "Connect repository",
   and add no repository under "Manage Actions access": people who can read this public repo could then read the package.

A merge to `main` now builds the images. You can also start the workflow "Images" by hand. When a token expires, the first
steps of the workflow fail: create a new token and replace the secret.

### 2. Server: swap

The memory limits of the stack take most of this server's memory. Swap is a reserve for short peaks.

```bash
fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
echo '/swapfile none swap sw 0 0' >> /etc/fstab
free -h
```

### 3. Portainer: the registry

1. In GitHub, create a classic personal access token with only the scope `read:packages`.
2. In Portainer, add a custom registry: address `ghcr.io`, with your GitHub user name and that token.
3. Give the environment access to the registry.

### 4. Portainer: the stack

Create a stack named `meterminder` from a Git repository:

- Repository `https://github.com/poursh/Sergin.MeterMinder`, reference `refs/heads/main`, path `deploy/swarm/stack.yml`.
- No automatic updates.
- These environment variables. Make each secret with `openssl rand -hex 24`. Use letters and digits only: other characters
  can break the connection string or the realm file.

| Variable | Value |
|---|---|
| `IMAGE_TAG` | The full commit SHA of a green "Images" run |
| `POSTGRES_PASSWORD` | Secret: the database superuser |
| `APP_DB_PASSWORD` | Secret: the database user of the app and the Connector |
| `KEYCLOAK_DB_PASSWORD` | Secret: the database user of Keycloak |
| `KEYCLOAK_ADMIN_PASSWORD` | Secret: Keycloak's first administrator, `admin` |
| `OIDC_CLIENT_SECRET` | Secret: shared by the app and Keycloak |
| `ADMIN_ROOT_PASSWORD` | Secret: `admin.root`, who may do everything in the app |
| `DEMO_USERS_PASSWORD` | Secret: the six other users, for visitors |
| `DASHBOARD_TOKEN` | Secret: the login of the Aspire dashboard |
| `EDGE_NETWORK` | Optional: nginx's network. Default `sergin-stack_sergin-network` |
| `TICKERQ_LICENSE_PATH` | Optional: see "Turn on saved schedules" |

In the first minutes, services fail and restart until the ones they need are up. Portainer watches only the first seconds, so
it can report `deployment failed` for a deployment that is fine. Do not delete the stack: wait until all six services show
`1/1`. That takes about three minutes, plus the time to download the images.

A missing variable does stop the deployment, and the error names it. Add the variable to the stack that now exists, then
choose "Pull and redeploy".

### 5. Server: nginx

`default.conf` stays as it is. From a clone of this repo on the server:

```bash
git clone https://github.com/poursh/Sergin.MeterMinder.git && cd Sergin.MeterMinder
cp deploy/swarm/nginx/meterminder.conf /home/sergin-stack/nginx/
nginx=$(docker ps -q --filter label=com.docker.swarm.service.name=sergin-stack_nginx)
docker exec "$nginx" nginx -t && docker exec "$nginx" nginx -s reload
```

If `nginx -t` fails, nothing is reloaded. Remove the file, or the next restart of nginx fails.

### 6. Server: the data

Run [the reset](#reset-the-demo-data). It also makes the first data.

### 7. Keycloak: your own administrator

`admin` is a temporary administrator, and its login page is on the internet. At `https://auth.sergin-stack.ir/admin`, in the
realm `master`:

1. Create a user with a long password. Give it the realm role `admin` and the required action "Configure OTP".
2. Sign in as that user and set up the two-step login.
3. Delete the user `admin`.

### 8. Portainer: behind nginx

A default installation publishes Portainer on ports 8000, 9000 and 9443. Port 9000 is not encrypted, and Portainer controls
the whole server.

1. The output of this command must contain `"Target":"/data"`. Otherwise the next steps lose Portainer's settings:

   ```bash
   docker service inspect portainer_portainer --format '{{json .Spec.TaskTemplate.ContainerSpec.Mounts}}'
   ```

2. Connect Portainer to nginx's network. This restarts Portainer:

   ```bash
   docker service update --network-add sergin-stack_sergin-network portainer_portainer
   ```

3. Copy `nginx/portainer.conf` and reload nginx, as in step 5.
4. At `https://portainer.sergin-stack.ir`, sign in and open the logs and the console of a container.
5. Only when that works, close the ports. Keep 8000 if you use Edge agents:

   ```bash
   docker service update --publish-rm 8000 --publish-rm 9000 --publish-rm 9443 portainer_portainer
   ```

6. In the file that installed Portainer, remove the `ports:` of the service and add nginx's network as an external one.
   Otherwise the next deployment of that file opens the ports again.

If the address stops working, open a port again over SSH:
`docker service update --publish-add 9443:9443 portainer_portainer`.

### 9. Server: the firewall

Keep one SSH window open until the end. The timer turns the firewall off after five minutes, in case a rule locks you out. If
SSH does not use port 22, change that line.

```bash
systemd-run --on-active=5min --unit=ufw-undo "$(command -v ufw)" disable
ufw default deny incoming
ufw default allow outgoing
ufw allow 22/tcp
ufw allow 80/tcp
ufw allow 443/tcp
ufw enable
```

Open a second SSH window and check the sites. If all is well, stop the timer:

```bash
systemctl stop ufw-undo.timer
ufw status verbose
```

This closes the ports 2377, 7946 and 4789, which Swarm needs only for other nodes. `ufw` does not cover a port that a stack
publishes: Docker opens those itself.

## Release

1. Wait until the "Images" run of the merge is green.
2. In Portainer, set `IMAGE_TAG` to the full SHA of that commit, then choose "Pull and redeploy".

The site is away for up to a minute. The data, Keycloak's users and the logins stay. If the seed or the Connector's test
settings changed, also reset the demo data.

**Going back** is the same with the older SHA. That restores code only. If the newer version changed the tables, the older
one can fail on them: reset the demo data too.

If the release changed a file in `nginx/`, copy it and reload nginx again, as in step 5 of the setup.

## Reset the demo data

This deletes everything in the app: devices, users, roles, translations and messages, those added by hand included. Keycloak
keeps its users. On the server, in the clone, with the SHA from `IMAGE_TAG`:

```bash
git fetch && git checkout <IMAGE_TAG>
deploy/swarm/reset-demo-data.sh
```

It asks before it deletes, and takes about two minutes. It stops at once when the clone and the deployed version differ. The
submodules are not needed. If it fails half-way, the demo is stopped or incomplete: solve the error, then run it again.

## Change a password

A changed variable is not enough for any of these, because the first start stored the value.

| What | How |
|---|---|
| A user of the app | Keycloak's admin pages, realm `sergin`, Users, Credentials |
| `OIDC_CLIENT_SECRET` | Keycloak's admin pages, realm `sergin`, client `sergin-meterminder`, Credentials. Then the same value in Portainer |
| `APP_DB_PASSWORD`, `KEYCLOAK_DB_PASSWORD` | The command below for the role `sergin_app` or `keycloak`. Then the same value in Portainer |

```bash
db=$(docker ps -q --filter label=com.docker.swarm.service.name=meterminder_database)
docker exec -it "$db" psql -U postgres -c '\password sergin_app'
```

`DASHBOARD_TOKEN` needs only the change in Portainer.

## Turn on saved schedules

Without a TickerQ licence, "Run now" works, but saved schedules do not fire. With one, on the server:

```bash
docker run --rm -v meterminder_tickerq:/to -v "$PWD":/from:ro postgres:17-alpine install -m 644 /from/<licence file> /to/
```

Then set `TICKERQ_LICENSE_PATH` to `/run/tickerq/<licence file>` in Portainer and redeploy. Never commit the licence.

## The dashboard token

Type the token into the login page. Do not open a link that holds it: nginx writes addresses to its log.

## Faults

Start with `docker service ps --no-trunc meterminder_<service>` and `docker service logs meterminder_<service>`.

| What you see | Cause |
|---|---|
| `No such image`, or a service stays at `0/1` | The tag does not exist, or the `read:packages` token expired |
| Portainer: `deployment failed`, `task: non-zero exit` | Normal in the first minutes. See step 4 of the setup |
| The workflow stops at "Check that the package is ready and private" | Step 1 of the setup is not complete, or `GHCR_TOKEN` expired |
| 502 from nginx | The service is starting or down |
| Keycloak shows "Invalid parameter: redirect_uri" | The app does not know about HTTPS. Check `ASPNETCORE_FORWARDEDHEADERS_ENABLED` and nginx's `X-Forwarded-Proto` |
| The dashboard returns to its login page with the right token | `ASPIRE_DASHBOARD_FORWARDEDHEADERS_ENABLED` is set. Remove it |
| `task: non-zero exit (137)` | Out of memory. Check `docker stats`, then the limits in `stack.yml` |
| `only updates to Labels are allowed` | `sergin-realm.json` or `init-databases.sh` changed. Raise the number in its config name in `stack.yml` |
| A change in `sergin-realm.json` has no effect | Keycloak reads it only when the realm does not exist. Make the change in the admin pages too |

## Change these files

- Changes to `stack.yml` reach the server with "Pull and redeploy", because Portainer reads this folder from `main`.
- Ports 4056 and 4059 stay closed. The Connector's test keys are public, and a Goldcard DCU sends its password in clear.
