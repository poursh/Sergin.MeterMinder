#!/usr/bin/env bash
# Deletes the demo database and fills a new one with the test data. It also makes the first data after the first deployment.
#
# Run it on the server, from a clone of this repo at the deployed commit. The submodules are not needed.
# Everything in Sergin_DB is lost. Keycloak keeps its users. README.md in this folder tells more.
#
#   reset-demo-data.sh [--force] [--stack meterminder] [--timeout 300]
#
# --force     does not ask for confirmation
# --stack     the name of the stack in Portainer
# --timeout   how many seconds to wait for each of the app and the Connector
set -euo pipefail

stack=meterminder
timeout=300
force=false

# What the seed and the settings of the Connector give together.
devices=1020
meters_behind_dcus=800
devices_expecting_firmware=364

folder=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
seed_folder=$folder/../../docker-compose/.files/seed
changing=false

fail() {
    echo "Reset failed: $*" >&2
    exit 1
}

on_exit() {
    local code=$?
    if [[ $code -ne 0 && $changing == true ]]; then
        echo "The demo is stopped or incomplete now. Solve the problem above, then run this script again." >&2
    fi
}
trap on_exit EXIT

while [[ $# -gt 0 ]]; do
    case $1 in
        --force) force=true; shift ;;
        --stack) stack=${2:?--stack needs a name}; shift 2 ;;
        --timeout) timeout=${2:?--timeout needs a number}; shift 2 ;;
        *) fail "unknown option $1." ;;
    esac
done
[[ $timeout =~ ^[1-9][0-9]*$ ]] || fail "--timeout needs a number of seconds."

# The running container of a service on this node. Empty when there is none.
container() {
    docker ps -q --filter "label=com.docker.swarm.service.name=${stack}_$1" | head -n 1
}

# wait_until <what> <command...>
wait_until() {
    local what=$1 end=$((SECONDS + timeout))
    shift
    until "$@"; do
        ((SECONDS < end)) || fail "gave up after $timeout s waiting for $what."
        sleep 2
    done
}

# Runs SQL over the local socket of the container, so no password is needed here.
query() {
    docker exec "$database" psql -U postgres -d "${2:-Sergin_DB}" -v ON_ERROR_STOP=1 -Atc "$1"
}

seed() {
    docker exec -i "$database" psql -q -U postgres -d Sergin_DB -v ON_ERROR_STOP=1 < "$seed_folder/$1"
}

scale() {
    docker service scale --detach "${stack}_$1=$2" > /dev/null
}

is_gone() { [[ -z $(container "$1") ]]; }

is_healthy() {
    local id
    id=$(container "$1")
    [[ -n $id && $(docker inspect --format '{{.State.Health.Status}}' "$id" 2> /dev/null) == healthy ]]
}

profiles_are_open() {
    [[ $(query 'SELECT count(*), count(gateway_physical_address) FROM cn.device_profile WHERE deleted_at_utc IS NULL') == "$devices|$meters_behind_dcus" ]]
}

# 1. The right stack and the right seed, before anything changes.
for service in app connector simulator database; do
    docker service inspect "${stack}_$service" > /dev/null 2>&1 \
        || fail "the service ${stack}_$service does not exist. Deploy the stack first, or name it with --stack."
done

database=$(container database)
[[ -n $database ]] || fail "the database does not run on this node."

image=$(docker service inspect --format '{{.Spec.TaskTemplate.ContainerSpec.Image}}' "${stack}_app")
image=${image%@*}
deployed=${image##*:}
here=$(git -C "$folder" rev-parse HEAD) || fail "this folder is not a Git clone."
[[ $here == "$deployed" ]] \
    || fail "this clone is at $here, but the server runs $deployed. Run: git fetch && git checkout $deployed"

echo "This deletes the database Sergin_DB of the stack $stack, with everything added by hand:"
echo "devices, users, roles, translations and messages. Keycloak users stay."
if [[ $force == false ]]; then
    answer=
    read -r -p "Type reset to go on: " answer || true
    if [[ $answer != reset ]]; then
        echo "Nothing was changed."
        exit 1
    fi
fi

# 2. A new, empty database.
echo "Stopping the simulator, the Connector and the app..."
changing=true
for service in simulator connector app; do scale "$service" 0; done
for service in simulator connector app; do wait_until "$service to stop" is_gone "$service"; done

echo "Recreating the database..."
query 'DROP DATABASE IF EXISTS "Sergin_DB" WITH (FORCE)' postgres > /dev/null
query 'CREATE DATABASE "Sergin_DB" OWNER sergin_app' postgres > /dev/null

# 3. The app is healthy only after its migrations.
echo "Starting the app, which applies the migrations..."
scale app 1
wait_until "the app. See: docker service logs ${stack}_app" is_healthy app

# 4. The data. The Connector is still stopped, because it opens profiles only for devices that exist.
echo "Seeding..."
seed dev-seed.sql > /dev/null
seed dev-seed-users.sql > /dev/null

# 5. The Connector opens a profile for each device, with the keys that SQL cannot write.
echo "Starting the Connector, which opens $devices device profiles..."
scale connector 1
wait_until "$devices device profiles. See: docker service logs ${stack}_connector" profiles_are_open

# Again: the expected firmware of the profiles, which exist only now.
counts=$(seed dev-seed.sql)

# 6. The two sides agree.
unmatched=$(query 'SELECT count(*) FROM (SELECT id FROM dm.device WHERE deleted_at_utc IS NULL) d
    FULL JOIN (SELECT device_id FROM cn.device_profile WHERE deleted_at_utc IS NULL) p ON p.device_id = d.id
    WHERE d.id IS NULL OR p.device_id IS NULL')
[[ $unmatched == 0 ]] || fail "$unmatched devices or device profiles have no counterpart."

expecting=$(query 'SELECT count(*) FROM cn.device_profile WHERE deleted_at_utc IS NULL AND expected_firmware_id IS NOT NULL')
[[ $expecting == "$devices_expecting_firmware" ]] \
    || fail "$expecting device profiles expect a firmware instead of $devices_expecting_firmware."

# 7. The fleet.
scale simulator 1
echo "$counts"
echo "Done. The devices connect in the next minutes."
