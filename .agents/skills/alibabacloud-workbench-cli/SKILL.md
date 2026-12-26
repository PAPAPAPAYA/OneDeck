---
name: alibabacloud-workbench-cli
description: Use Alibaba Cloud Workbench CLI to operate ECS instances, including private-IP hosts. Covers credentials, exec, file transfer, and port forwarding.
license: Apache-2.0
metadata:
  domain: cloud-infrastructure
last_reviewed: 2026-12-20
allowed-tools: Bash
---

# Workbench CLI

Operate ECS instances through the `workbench` CLI. The CLI is a separate upstream product; this file covers the workflow and safety boundary, not its full manual. Check `workbench --help` for the installed version instead of trusting a copied flag table.

## Setup

Check `workbench version`. If absent, install from `https://workbench-cli.oss-cn-hangzhou.aliyuncs.com/install.sh` (Linux/macOS) or `install.ps1` (Windows, PowerShell), then configure a least-privilege RAM user.

Config lives at `~/.workbench/config.json` with owner-only permissions. Example profile:

```json
{"current":"default","profiles":{"default":{"mode":"AK","access_key_id":"<id>","access_key_secret":"<secret>"}}}
```

Supported modes: `AK`, `StsToken`, `RamRoleArn`, `CredentialsCmd`, `CredentialsURI`. Prefer short-lived credentials; never print secrets or embed them in reports. On Windows, verify the config ACL grants only the current user, not a POSIX `chmod 600`.

## Operate

```bash
workbench list ecs --region cn-hangzhou --output json
workbench exec --instance-id i-bp1xxxxx --command "df -h" --timeout 30
workbench upload ./app.jar /opt/app/app.jar --instance-id i-bp1xxxxx
workbench download /var/log/app.log ./ --instance-id i-bp1xxxxx
workbench session list
workbench daemon status
```

- `list ecs` needs a region (`--region` or an inferable instance-ID prefix); `exec`, `upload`, and `download` also accept `--region`.
- Each `exec` is a fresh, non-persistent session. Chain related operations in one command. A non-zero remote exit is returned as the command result; treat it as a failure and inspect output.
- Transfers use an OSS relay. Before `upload` in non-interactive runs, inspect the destination and obtain user approval if it will overwrite data.
- Before any destructive or service-affecting remote command, state the target instance, exact action, and impact and get explicit user approval.
- `exec` timeout is seconds (default 30). See `workbench exec --help` and `workbench <command> --help` for the installed version's flags.
- `--output json` is suitable for parsing. Exit codes distinguish runtime (1), arguments (2), unknown session (3), auth (4), network (5), daemon unreachable (6), and session busy (7).

## Safety and troubleshooting

- Credentials and sessions are scoped to one OS user. If the daemon/socket is unreachable, run `workbench daemon status`; do not hand-edit runtime sockets.
- `409`/session-busy: close the competing session only after confirming it is yours.
- Auth/RAM failure: verify the profile and attach the minimum Workbench policy (`ecs-workbench:LoginECSInstance`, `ecs-workbench:ChatMessages`, plus required `ecs:DescribeInstances` / `ecs:StartTerminalSession` and the Workbench service-linked role). Restrict resources to the target instance where possible.
- For port forwarding, use `workbench --help` to confirm the installed subcommand syntax; stop the forward when the task ends.
