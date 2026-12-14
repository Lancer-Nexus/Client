# Social manager list icons — NAP runtime smoke (2026-10-30)

Patch 2659's three dedicated list icons were rendered in the current Debug client snapshot `Data/NAP/QA/social-icons-2688-20261030/application` with authenticated guild/alliance data.

## Runtime result

- The active Client NAP manifest passed `nexus-pack verify-active`; `social-icons-2659.nap` separately passed `nexus-pack verify` with exactly the guild, alliance and invitation list PNGs.
- The Gateway advertised `guild_alliance_management_v1`. Two separate QA credentials files authenticated in separate client sessions; Gateway login automatically selected `PilotAlpha` and `PilotBeta` respectively.
- Both rendered Social Manager captures show the guild, alliance and invitation icons. The UI runs produced no Lua exception.
- The test used the isolated two-client QA database and NAP-only Client and GameServer snapshots. No production database was migrated.
- The captures are sequential individual sessions, not evidence of a simultaneous two-player session.

## Captures and run details

- [Alpha Social Manager](../../../../Data/NAP/QA/social-icons-2688-20261030/social-manager-icons-alpha.png)
- [Beta Social Manager](../../../../Data/NAP/QA/social-icons-2688-20261030/social-manager-icons-beta.png)
- [NAP provenance and runtime report](../../../../Data/NAP/QA/social-icons-2688-20261030/README.md)
