# Task completion

1. `dotnet build Sergin.MeterMinder.slnx`. This is also the lint, style and nullable check; there is no separate linter step.
2. Run the test projects that cover the change (commands in `mem:suggested_commands`). SharedKernel, Settings and Notifications have no tests of their own; `IntegrationTests.All` covers them and needs Docker running.
3. If `graphify-out/graph.json` exists: `graphify update .`, then `python .claude/skills/graphify/scripts/graphify_repair.py`.

## Live checks

- Only in Docker Compose with `up --build`. Never start a host or the simulator on Windows: the Connector listens on all interfaces and triggers a firewall prompt.
- Container names and ports are fixed. Check `docker ps` and ask before replacing a running stack.
- From a worktree set `-p <name>` and `DOCKER_REGISTRY=<name>/`.

## Git

- Submodule changes go through a PR in the submodule's repo, then a pointer bump here.
- Never add a `Co-Authored-By: Claude` trailer.
