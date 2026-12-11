# Fakturio backend

> **WIP** — na aplikácii sa stále pracuje. API, schémy aj správanie sa môžu meniť.

ASP.NET Core API (JWT, SQLite) pre fakturáciu — páruje sa s Next.js frontendom.

## Spustenie

```bash
dotnet run
```

Predvolene počúva na [http://localhost:5148](http://localhost:5148). Swagger je dostupný v Development.

## Stack

- .NET 10 / ASP.NET Core
- EF Core + SQLite
- JWT auth, FluentValidation, Serilog
- QuestPDF (PDF), HybridCache

## Caching

HybridCache (L1 memory + optional Redis L2) tags entries **per company**:

- `reports:{companyId}` — report overview / aging / VAT / …
- `company:{companyId}` — company settings / summary / bank

Invoice, customer, and company writes invalidate only that tenant’s tags. Admin `POST /api/cache/invalidate` still flushes all known company tags plus legacy global `reports` / `company` tags.

| Setting | Default | Notes |
| --- | --- | --- |
| `Cache:Enabled` | `true` | Master switch |
| `Cache:ReportsSeconds` | `60` | Distributed TTL; L1 uses `min(ttl, 30s)` |
| `Cache:CompanySeconds` | `300` | Distributed TTL; L1 uses `min(ttl, 60s)` |
| `Cache:IntegrationsSeconds` | `3600` | Reserved for integration lookups |

## Rate limiting

Sliding-window policies (process-local; multi-instance fairness needs a later Redis limiter):

| Policy | Endpoints | Default | Partition |
| --- | --- | --- | --- |
| `auth` | login / register | 10 / 60s | IP |
| `api` | authenticated `/api/*` (via `ApiControllerBase`) | 120 / 60s | `user:{sub}` or IP |
| `public` | public invoice links | 60 / 60s | IP |
| `integrations` | registry / integrations | 30 / 60s | user or IP |
| `password` | `POST …/password-check` | 5 / 60s | IP |

Health (`/api/health`) is excluded. Configure via `RateLimiting:ApiPermitLimit`, `ApiWindowSeconds`, `PasswordPermitLimit`, etc. Allowed responses may include `X-RateLimit-Limit`; 429 responses include `Retry-After`, `code=rate_limited`, and `X-RateLimit-Remaining: 0`.

Set `RateLimiting:UseRedis=true` (same Redis as Cache/BullMQ) for multi-instance fairness — policies then use a Redis fixed window; otherwise in-memory sliding window (process-local).

### Jobs (health)

| Job | Host |
| --- | --- |
| Reminders | BullMQ when `BullMQ:Enabled`, else in-process |
| Recurring invoices | Always in-process (never BullMQ) |
| Overdue sync | Always in-process |

### Production checklist — Turnstile + email

Production **fails fast at startup** unless `Security:AllowInsecureProductionDefaults=true` (local compose only):

1. `TURNSTILE_ENABLED=true` + `TURNSTILE_SECRET` + `TURNSTILE_SITE_KEY` for the API.
2. Bake the **same** site key into the web image as `NEXT_PUBLIC_TURNSTILE_SITE_KEY`.
3. `Email__Provider` = `Smtp` or `Resend` with `FromAddress` + credentials.
4. Prefer `RateLimiting__UseRedis=true` with more than one API replica.

### Database

- Default: `Database:Provider=Sqlite` + `ConnectionStrings:Default=Data Source=…`.
- Postgres: set `Database:Provider=Postgres` and a Npgsql connection string. Optional compose profile: `docker compose --profile postgres up` (wire `ConnectionStrings__Default` to the postgres service).

### Multi-company

Membership table + JWT `company_id` + `GET /api/auth/companies` / `POST /api/auth/switch-company`. See `docs/MULTI_COMPANY.md`.

### E-invoice (MF / Peppol)

- **Feature flag:** `EInvoice:Enabled` (default `false`) — UI shows „coming later“, send/setup APIs return 501. ISDOC/UBL export stays on.
- **Development:** `Peppol:SandboxSendEnabled=true` (audit queue, no AS4). Ostrý AP: `Peppol__AccessPointBaseUrl` + `Peppol__ApiKey`.
- **Per company (UI):** Settings → E-faktúra — generate RSA pair, paste MF User ID, upload public key to MF `serviceAccountPublicKey`, set Peppol participant (`0245:DIČ`).
- Endpoints: `GET|PUT /api/company/einvoice`, `POST /api/company/einvoice/generate-key`, send via `/api/integrations/einvoice/send` and `/api/integrations/peppol/send`.
