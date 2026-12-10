# WALeg collaboration proposal • deferred December 9, 2026

Decision: retain standalone use. No hosted database, accounts, deployment or subscription is enabled. These are planning estimates from December 2026. Recheck [pricing](https://supabase.com/pricing) and terms when revisiting.

## Pilot and production

Pilot on Supabase Free. Its PostgreSQL database, authentication and HTTPS data API would avoid running a separate server for basic sharing. The original estimate assumed 500 MB, 5 GB monthly egress and possible pausing after a low-activity week. Use independent database dumps and test restoration. For production, budget $25/month for one Pro project including 8 GB, 250 GB egress, seven days of daily backups and no inactivity pause. Configure an external SMTP provider for invitations and password resets. Resend's pilot allowance was 3,000 messages monthly with 100 per day. Firebase is a free-tier alternative with a different data model. Cloudflare Workers and D1 require extra authentication integration. Self-hosting shifts patching, uptime and recovery onto the operator.

For 10–50 volunteers, allow $60/year for a pilot with $5 monthly AI spending, or $435/year for Pro with $10 monthly AI and a $15 domain. Excludes labor and overages. These are budgets, not quotes.

## Architecture and data

Keep WPF, local SQLite search, archived legislative text, preferences and private notes on the user's machine. Keep standalone mode account-free. Cache shared records locally. Use managed authentication and enforce tenant isolation and roles in database policies. Never ship privileged credentials. Proxy shared AI requests through an authenticated service that enforces budgets and deduplicates by organization, biennium, bill, content hash, prompt, set, model and schema. Record usage, request IDs and approvals. Preserve historical assessments. At an illustrative $0.003 each, scoring 1,000 identical assessments once would cost $3 instead of $30 across ten researchers.

Use tables for profiles, organizations, memberships, bills, versions, search sets and terms, watch and ignore lists, human and AI reviews, notes, assignments, positions, discussion, notifications, audit history and usage. Users can belong to several organizations. Viewers read shared data and keep private notes. Researchers contribute and request AI analysis. Editors assign, approve positions and manage sets. Administrators invite users and manage permissions and spending. Support claim, release, second review, approval, discussion and automatic reconsideration after amendments. Use optimistic concurrency, versioned migrations, retries and explicit conflict resolution. Test cross-organization isolation, revoked access, offline changes and restores.

## Effort for an experienced developer

| Work | Hours |
|---|---:|
| Schema and migrations | 6–10 |
| Login | 6–10 |
| Invitations | 4–8 |
| Roles and organizations | 8–16 |
| Shared data access | 8–16 |
| Notes and lists | 6–12 |
| Shared AI | 6–12 |
| Review workflow | 8–16 |
| Offline synchronization | 16–32 |
| Administration | 8–16 |
| Recovery and audit | 6–12 |
| Security and testing | 16–32 |
| Deployment and documentation | 4–8 |
| Total | 102–200 |

Start by stabilizing local data paths, backups and profile identity. Add a storage abstraction, then an optional login and shared notes proof of concept (12–24 hours). Target 40–70 hours cumulative for an MVP, 102–200 for production. Consider a hosted browser client after proving team workflows.

[Supabase authentication](https://supabase.com/docs/guides/auth/auth-smtp) · [Backups](https://supabase.com/docs/guides/platform/backups) · [API security](https://supabase.com/docs/guides/api/securing-your-api) · [Resend](https://resend.com/pricing)
