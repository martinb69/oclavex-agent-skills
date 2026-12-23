# Oclavex agent skills

Two skills that help you and your AI coding agent work with Oclavex. They follow the open
[Agent Skills](https://agentskills.io) format: each skill is a folder with a `SKILL.md` and the files it reads on
demand, so any agent that supports the format can use them.

| Skill | For | What it does |
|---|---|---|
| `oclavex-app-integration` | The developer of the app you sell | Stores your tenant's values per environment, picks the activation flow, writes the licensing code into your app (activation, plans, metering, ratings and feedback, offline, YubiKey), runs it once against your sandbox tenant and releases the license. |
| `oclavex-portal-setup` | Whoever sets up what you sell | Guides you click by click through the Oclavex Provision Portal: products, plans, offers, entitlements, activation codes, trials, add-ons, quotas, rating campaigns, and the portal's refusals. |

```
skills/              the skills, in the Agent Skills format: works in any agent that supports it
.claude-plugin/      the Claude Code plugin and marketplace manifests, which wrap skills/ as the "oclavex" plugin
samples.json         which SDK commit each copy under skills/oclavex-app-integration/code/ comes from
scripts/             the sample sync and the release check
```

The skills cover every Oclavex SDK: .NET in full, C and C++ for the parts the C library has, and the REST API for
any other language. Each SDK has a page under `skills/oclavex-app-integration/languages/`.

## Install

### Claude Code

```
/plugin marketplace add martinb69/oclavex-agent-skills
/plugin install oclavex@oclavex
```

### Another agent

Copy both folders under `skills/` into the folder your agent reads skills from (see its documentation), keeping
each folder whole: `oclavex-app-integration` needs its `code/` and `languages/` subfolders.

Then ask, for example, "add Oclavex licensing to this app" or "where do I publish my plan set?".

## What the skills never do

- Put activation codes, client secrets or passwords into source code or the chat.
- Read signing keys from a file the user can edit: the keys are built into your code, one file per environment.
- Guess which environment a tenant is: you say whether it is Production, Sandbox or CI.
- Click in the portal or call the admin API for you.

## For maintainers

- Keep `skills/` free of anything agent-specific: only `name`, `description` and `license` in the frontmatter, links between
  files relative to the skill folder, no hooks or commands. Claude Code-only files belong in `.claude-plugin/`.
- `skills/oclavex-app-integration/code/` holds copies of the SDK samples' licensing files, so the skill works without
  network access. Don't edit them here: change the sample in its SDK repository, move that SDK's `commit` in
  `samples.json`, and run `pwsh scripts/sync-samples.ps1`. `-Check` fails when a copy differs from its file at the
  pinned commit; `pwsh tests/sync-samples.tests.ps1` proves that it does. A new SDK gets its own entry in
  `samples.json` and its own page under `languages/`.
- The plugin has its own version in `.claude-plugin/plugin.json`, apart from the SDKs' versions. To release, raise it,
  add the change to `CHANGELOG.md`, run `pwsh scripts/release-check.ps1 -Version <version>` and tag the commit
  `v<version>`. The tag runs the same check (`.github/workflows/release.yml`).
