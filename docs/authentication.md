# Authentication and administrator bootstrap

The API uses opaque, server-side sessions delivered in an HttpOnly cookie. The
cookie contains only a random session identifier; the serialized authentication
ticket is stored in PostgreSQL. Passwords use ASP.NET Core Identity's
`PasswordHasher<AuthUser>` rather than reversible encryption or plaintext.
There is no self-registration. Administrators create and manage user accounts;
authenticated users can read and update their own profile.

## Endpoints

| Method | Route | Access | Purpose |
|---|---|---|---|
| `GET` | `/api/auth/csrf` | Anonymous | Issue the antiforgery cookie and request token. |
| `POST` | `/api/auth/login` | Anonymous + CSRF token | Authenticate by login and password. |
| `GET` | `/api/auth/session` | Authenticated | Return the current user's id, login, profile name, and role. |
| `POST` | `/api/auth/logout` | Authenticated + CSRF token | Delete the server session and expire the cookie. |
| `GET` | `/api/admin/session` | Administrator | Example route protected by the administrator policy. |
| `GET` | `/api/users/me` | Authenticated | Read the current user's profile. |
| `PUT` | `/api/users/me` | Authenticated | Update the current user's login, name, and email. |
| `POST` | `/api/users/me/password` | Authenticated + CSRF token | Change the current user's password after verifying the current password. |
| `GET` | `/api/admin/users` | Administrator | List user profiles. |
| `GET` | `/api/admin/users/{id}` | Administrator | Read a user profile. |
| `POST` | `/api/admin/users` | Administrator | Create a user and email their generated permanent password. |
| `PUT` | `/api/admin/users/{id}` | Administrator | Update a user's login, name, and email. |
| `POST` | `/api/admin/users/{id}/password` | Administrator + CSRF token | Generate and email a new password without requiring the old one. |
| `DELETE` | `/api/admin/users/{id}` | Administrator | Delete a non-administrator account and revoke its sessions. |

User login and email are separately stored, normalized case-insensitively, and
unique. New accounts always have the `User` role. The MVP has one
administrator, so role changes are not exposed; profile requests never accept
a role or password. A user can only access `/api/users/me`, not another
account's identifier. Changing a login revokes that user's existing sessions;
they must sign in with the new login.
Users can change their password by providing the current password and a new
password of 6–1024 characters; no other password complexity rules apply.
Changing or resetting a password revokes all of the account's sessions, so the
user must sign in again. An administrator can request a password reset for any
account; the service generates a cryptographically random password and emails
it to the account's saved email address. If SMTP is missing or delivery fails,
the password change is rolled back and the API returns `503
EMAIL_NOT_CONFIGURED` or `502 EMAIL_DELIVERY_FAILED`.
The migration preserves existing logins, copies them into the profile name,
and assigns a `{login}@invalid.local` placeholder email; update that email
before relying on account email delivery.

New-account credentials are delivered using SMTP settings from
`Email:Smtp:Host`, `Email:Smtp:Port`, `Email:Smtp:FromAddress`, optional
`Email:Smtp:FromName`, and optional paired `Email:Smtp:UserName` /
`Email:Smtp:Password`. SMTP STARTTLS is always required. Provide credentials
through a deployment secret manager or User Secrets, never tracked settings.
If SMTP is missing, creation returns `503 EMAIL_NOT_CONFIGURED`; if sending
fails, it returns `502 EMAIL_DELIVERY_FAILED`. In either case the user insert
is rolled back and no account is created. The generated permanent password is
a cryptographically random 8-character Base64Url string, is stored only as an
ASP.NET Core Identity password hash, and is never logged or returned by the
API. Administrator password resets use the same generated-password format,
email settings, and rollback behavior. Passwords are emailed as plaintext,
which remains a material
account-compromise risk; use a one-time password setup link instead when the
product requirement permits.
SMTP delivery and PostgreSQL commit cannot be one atomic operation: in the
rare case that the mail server accepts a message but the database commit then
fails, the recipient may receive credentials for an account that was not
created.

For login, first fetch `/api/auth/csrf`, then send its `data.requestToken` in
`X-CSRF-TOKEN` on the login request. After successful login, fetch a fresh CSRF
token for subsequent authenticated `POST`, `PUT`, `PATCH`, and `DELETE`
requests. The antiforgery cookie is HttpOnly; the request token is returned
once in the JSON response. Responses use the standard
`{ "success", "data", "error" }` envelope.

The browser must send cookies with same-origin requests. Cross-origin credential
sharing is not configured by this service.

## Cookie and session settings

- Session lifetime is 24 hours with sliding renewal; activity renews the session
  so it remains valid while the user is active.
- The session cookie is HttpOnly and `SameSite=Lax`.
- In Production, cookies use the `__Host-` prefix, `Secure=Always`, and `Path=/`
  (no `Domain` attribute). HTTPS is required.
- In Development, `Secure` follows the request scheme, allowing local HTTP
  development; prefer the HTTPS launch profile.
- The antiforgery cookie is HttpOnly, `SameSite=Strict`, and uses the same
  environment-specific secure policy.
- Session tickets are stored in the `auth_session` PostgreSQL table and removed
  on logout or expiry when accessed. Authentication users and their password
  hashes are in `auth_user`.
- In multi-instance deployments, persist and share the ASP.NET Core Data
  Protection key ring across instances and restarts; otherwise cookie
  validation can fail even though server-side sessions remain in PostgreSQL.

## Initial administrator

Start PostgreSQL and configure its development connection string in User
Secrets as described in the [backend runbook](../backend/README.md#run-locally).
Set the environment to Development before invoking EF so the startup project
loads User Secrets, then apply migrations before starting the API:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet ef database update `
  --project backend\KapeldinerService\src\KapeldinerService.Infrastructure.Postgres\KapeldinerService.Infrastructure.Postgres.csproj `
  --startup-project backend\KapeldinerService\src\KapeldinerService.Web\KapeldinerService.Web.csproj `
  --context KapeldinerServiceDbContext
```

The first administrator is inserted once from configuration. The username and
password are never shipped in tracked configuration files.

For local development, set ASP.NET Core User Secrets from the repository root:

```powershell
dotnet user-secrets set "Auth:Bootstrap:Admin:Login" "admin" --project backend\KapeldinerService\src\KapeldinerService.Web
dotnet user-secrets set "Auth:Bootstrap:Admin:Password" "<choose-a-local-password>" --project backend\KapeldinerService\src\KapeldinerService.Web
```

Local development has no default administrator credentials. If both settings
are omitted, no admin is created and the API can still start. Remove the
bootstrap secret after the account has been created.

Outside Development (including Production), provide both
`Auth__Bootstrap__Admin__Login` and
`Auth__Bootstrap__Admin__Password` using the deployment secret manager or
environment configuration when bootstrapping the first administrator. The
password must contain at least 12 characters.
If no administrator exists and either setting is missing, startup fails rather
than creating a known account. Once an administrator exists, the bootstrap
settings can be removed. Only one administrator role is allowed by a unique
database index.

The password field is passed directly to the password hasher and is never
logged. Bootstrap logs report only whether an administrator account was
created, not credentials.

The bootstrap administrator starts with the placeholder profile name
`Administrator` and email `administrator@invalid.local`; update those profile
fields from the authenticated account before relying on email delivery for
that account.
