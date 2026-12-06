# HsumChaint_CSharp

## Admin web portal

The Next.js SSR admin portal is included in this repository at [HsumChaint.Admin](HsumChaint.Admin/README.md) and appears as a solution folder in `HsumChaint.slnx`. It runs as a separate Node.js application and calls the C# API from the server. The .NET solution and backend Docker image continue to build only the C# services.

Run the API with `dotnet run --project HsumChaint.API --launch-profile http`. In `HsumChaint.Admin`, run `npm ci`, configure `.env.local` from `.env.example` with a generated `SESSION_SECRET`, then run `npm run dev`. Open http://127.0.0.1:3000. See the portal README for workflow coverage, verification, and the opt-in real MySQL end-to-end suite.

Existing local databases should apply `HsumChaint.Database/Scripts/002_admin_donation_delete_permission.sql` once and sign in again to receive the `Donation.Delete` permission. This repair does not reseed user or donation records. Local environment files, test reports, build output, and `SECRETS.md` remain untracked.

## Dynamic RBAC

Users and monastery members now reference database roles by `RoleId`; login and refresh responses include `RoleId`, `RoleName`, and `Permissions`. Monastery responses include `CurrentUserRoleId` and `CurrentUserRoleName`. Invitations and member responses include `RoleId` and `RoleName`. The mobile app migration is deferred.

API policies require exact `permission` claims in JWTs. Admin has no authorization bypass: seed role 1 with all active permissions. The Admin role cannot be deleted, renamed, or have permissions removed through role management. Permission changes appear in new login or refresh tokens; existing JWT claims remain valid until token expiry. Monastery operations also enforce membership and owner/member-role permissions.

Role management endpoints are `/api/v1/roles`, `/api/v1/roles/{id}`, `/api/v1/roles/assign-permissions`, and `/api/v1/permissions`. Reading requires `Roles.View`, creating/updating/deleting roles requires `Roles.Manage`, and assigning permissions requires `Roles.Assign`. Public registration is split into `/api/v1/auth/register/monk` (`RoleId = 2`, requires monastery details) and `/api/v1/auth/register/donor` (`RoleId = 3`), with roles assigned server-side; administrator account creation across all roles uses `/api/v1/admin/users`. User updates require both `Users.Manage` and `Roles.Assign`. Registration returns the response envelope without echoing the password.

For a fresh local database, run `000_create_local_database.sql` followed by `001_seed_test_data.sql`. The seed Admin login is `09100000002` / `Passw0rd!`. Existing databases must have the role/permission schema, `User.role_id`, and `Monastery_Member.role_id`/`is_owner` columns before seeding; the bootstrap script does not migrate existing tables. `Invitation.role` stores a role ID.

## 1) Architecture overview (Phase 1)

The initial refactor moved internal code to a feature-oriented structure. The dynamic RBAC changes above update DTOs and authorization requirements.

### Current solution topology

- `HsumChaint.API`
- `HsumChaint.Domain`
- `HsumChaint.Database`
- `HsumChaint.Shared`

> [!NOTE]
> **Mobile Client Repository**: The legacy `HsumChaint.Mobile` subproject inside this repository is **deprecated and inactive**. All active and future Flutter mobile client development is maintained in the dedicated repository:
>
> - **GitHub**: [one-project-one-month/HsumChaint_Flutter](https://github.com/one-project-one-month/HsumChaint_Flutter)

### Feature slices (non-breaking)

- `HsumChaint.API/Features/{Auth,User,Notification}/...`
- `HsumChaint.Domain/Features/{Auth,User,Notification}/...`
- `HsumChaint.Database/Models/...`

### Donation management scope

HsumChaint is now shaped as a mobile-ready backend for monastery donation management:

- users can register, login, and refresh JWT tokens
- monastery owners can create monastery spaces and manage members
- owners/admins can invite existing users into monastery roles
- donors can submit donation requests
- monastery owners/admins can manually record donations and review requests
- owners/admins/editors can schedule pickup/dropoff and complete donations
- donation lifecycle changes create database notifications and optionally send Firebase push when a user has an FCM token

### Cross-layer boundaries

- API handles HTTP entry only and delegates to Domain services (`AuthController` communicates exclusively with `IAuthService` and `ILoginModeService`, with no direct `IOtpService` dependency).
- Domain handles feature orchestration, validation, auth/token flow, notification sending, and DTO-entity mapping.
- `OtpService` (`IOtpService`) is the sole owner of all OTP lifecycle operations (generation, hashing, cooldown enforcement, prior-code revocation, delivery dispatch, hash verification, failed-attempt tracking, attempt-limit revocation, single-use consumption, and post-registration user linkage). OTP delivery is abstracted behind `IOtpDeliveryStrategy` (`EmailOtpDeliveryStrategy` active; future SMS OTP channels plug in without modifying `AuthController`, `AuthService`, or `OtpService`).
- Public OTP request endpoints (`POST /api/v1/auth/register/request-otp` and `POST /api/v1/auth/forgot-password`) accept `PublicOtpRequestDto` (`destination` only) and do not expose internal `Channel` or `Purpose` routing fields.
- Database contains EF Core database-first `AppDbContext` and table models only.
- Shared stores cross-project configuration contracts and enums.

### Startup/Composition refactor

- `Program.cs` now focuses on host bootstrap + middleware + endpoint mapping.
- All registration is split into extension methods:
  - `HsumChaint.API/Extensions/DependencyInjectionExtensions.cs`
    - `AddApiServices`
    - `AddFirebaseConfiguration`
    - `AddJwtAuthentication`
  - `HsumChaint.Domain/Extensions/DependencyInjectionExtensions.cs`
  - `HsumChaint.Database/Extensions/DependencyInjectionExtensions.cs`
- Stage-aware config loading:
  - `HsumChaint.API/Extensions/StageConfigurationExtensions.cs`
  - `HsumChaint.API/Config/appsettings.json`
  - `HsumChaint.API/Config/custom-settings-{stage}.json` (for now: `custom-settings-development.json`)
  - `Program` calls `builder.AddStageConfig()` immediately after creation.

## 2) Feature flow diagram

```mermaid
flowchart LR
  Request["HTTP Request"] --> Controllers["API Feature Controller<br/>api/v1/Auth, api/User, api/Notifications"]
  Controllers --> Service["Domain Feature Service<br/>IAuthService / IUserService / INotificationService"]
  Service --> Db[(Database<br/>EF Core AppDbContext)]
  Db --> Models["Database-first table models"]
  Service --> Provider["Domain Notification Provider"]
  Service --> Mapper["Manual Mappings"]
  Service --> Response["Result / PagedResult / DTOs"]
  Response --> Controllers --> Result["HTTP Response"]
```

## 3) Migration / onboarding note

### What moved

- API controllers moved from `HsumChaint.API/Controllers/*` into:
  - `HsumChaint.API/Features/Auth/Controllers`
  - `HsumChaint.API/Features/User/Controllers`
  - `HsumChaint.API/Features/Notification/Controllers`
- Application service logic and DTOs moved under feature folders in `HsumChaint.Domain/Features/...`.
- Repository logic was folded into Domain services so feature services use `AppDbContext` directly.
- EF Core database-first context and table models moved to `HsumChaint.Database/Models/...`.
- Shared enums/options moved from `HsumChaint.Common` to `HsumChaint.Shared`.

### Where to add new features

- Add each feature under:
  - `HsumChaint.API/Features/<Feature>/Controllers`
  - `HsumChaint.Domain/Features/<Feature>/{DTOs,ServiceInterfaces,Services}`
  - `HsumChaint.Database/Models` only when EF database-first scaffolding adds or refreshes table models.
- Register new services and database wiring through extension methods in:
  - `HsumChaint.API/Extensions/DependencyInjectionExtensions.cs`
  - `HsumChaint.Domain/Extensions/DependencyInjectionExtensions.cs`
  - `HsumChaint.Database/Extensions/DependencyInjectionExtensions.cs`

### Shared config placement

- Default/shared values: `HsumChaint.API/Config/appsettings.json`
- Stage-specific override values: `HsumChaint.API/Config/custom-settings-<stage>.json`
- Environment values continue to work through standard .NET configuration providers.

### Database script

- Complete local database setup is captured in:
  - `HsumChaint.Database/Scripts/000_create_local_database.sql`
- One round of local test seed data is captured in:
  - `HsumChaint.Database/Scripts/001_seed_test_data.sql`
- Donation-management schema additions for an existing older database are captured in:
  - `HsumChaint.Database/Scripts/20260831_complete_donation_management.sql`
- Granular donation deletion permission (`Donation.Delete`) for existing databases is captured in:
  - `HsumChaint.Database/Scripts/20261023_add_donation_delete_permission.sql`
- This project continues to follow the database-first approach; run the complete SQL script against local MySQL before using the API, then run the seed script when you need sample users, monastery, members, donations, invitations, notifications, and settings.

## 4) Mobile API summary

### Auth

- `POST /api/v1/Auth/register/request-otp` (`PublicOtpRequestDto`: `{ "destination": "<email>" }`)
- `POST /api/v1/Auth/register/monk`
- `POST /api/v1/Auth/register/donor`
- `GET /api/v1/Auth/login-mode`
- `POST /api/v1/Auth/login`
- `POST /api/v1/Auth/refresh-token`
- `POST /api/v1/Auth/logout`
- `POST /api/v1/Auth/forgot-password` (`PublicOtpRequestDto`: `{ "destination": "<email>" }`)
- `POST /api/v1/Auth/reset-password`
- `POST /api/v1/Auth/change-password/request-otp`
- `POST /api/v1/Auth/change-password`

### Users & Profiles

- `GET /api/v1/user/{id}`
- `PUT /api/v1/user`
- `GET /api/v1/user/{id}/invitations`
- `GET /api/v1/user/{id}/invitations/feed` (Mobile cursor)
- `GET /api/v1/user/{id}/invited-by-list`
- `GET /api/v1/user/{id}/notification`
- `GET /api/v1/user/{id}/notification/feed` (Mobile cursor)
- `DELETE /api/v1/user/{id}/notification`
- `GET /api/v1/user/{id}/monk-profile`
- `PATCH /api/v1/user/{id}/monk-profile`
- `DELETE /api/v1/user/{id}/monk-profile`
- `GET /api/v1/user/{id}/settings`
- `PUT /api/v1/user/{id}/settings`

### Monasteries

- `GET /api/v1/monasteries` (Public discovery)
- `GET /api/v1/monasteries/feed` (Mobile cursor discovery)
- `GET /api/v1/monasteries/search` (Public search)
- `GET /api/v1/monasteries/search/feed` (Mobile cursor search)
- `POST /api/v1/monasteries`
- `GET /api/v1/monasteries/mine`
- `GET /api/v1/monasteries/mine/feed` (Mobile cursor my monasteries)
- `GET /api/v1/monasteries/{id}`
- `PATCH /api/v1/monasteries/{id}`
- `DELETE /api/v1/monasteries/{id}`
- `GET /api/v1/monasteries/{id}/permissions`
- `GET /api/v1/monasteries/{id}/roles`
- `POST /api/v1/monasteries/{id}/invitations`
- `POST /api/v1/monasteries/invitations/{invitationId}/respond`
- `GET /api/v1/monasteries/{id}/members`
- `PUT /api/v1/monasteries/{id}/members/{memberUserId}/role`
- `DELETE /api/v1/monasteries/{id}/members/{memberUserId}`

### Space Roles & Space Permissions

- `GET /api/v1/space-roles`
- `GET /api/v1/space-roles/{id}`
- `POST /api/v1/space-roles`
- `PUT /api/v1/space-roles/{id}`
- `DELETE /api/v1/space-roles/{id}`
- `POST /api/v1/space-roles/assign-permissions`
- `GET /api/v1/space-permissions`

### Donations

- `POST /api/v1/donations/request`
- `POST /api/v1/donations/manual`
- `POST /api/v1/donations/batch`
- `POST /api/v1/donations/recurring/request`
- `POST /api/v1/donations/recurring/manual`
- `GET /api/v1/donations`
- `GET /api/v1/donations/feed` (Mobile cursor)
- `GET /api/v1/donations/statuses` (Metadata)
- `GET /api/v1/donations/{id}`
- `PUT /api/v1/donations/{id}/status` (Status transition)
- `GET /api/v1/donations/calendar`
- `POST /api/v1/donations/{id}/review`
- `PUT /api/v1/donations/{id}/schedule`
- `POST /api/v1/donations/{id}/complete`
- `POST /api/v1/donations/{id}/cancel`
- `DELETE /api/v1/donations/{id}`

### Notifications

- `POST /api/v1/notifications/create`
- `PATCH /api/v1/notifications/read-noti`
- `DELETE /api/v1/notifications/delete`

## 5) Development commands

### Result responses and pagination

Services return the shared `Result` or `Result<T>` models for commands and individual records. Collection endpoints return `PagedResult<T>` with items in `data` and page metadata in `pagination`; the old `listData` field has been removed.

User, invitation, notification, monastery, member, donation, role, and permission list endpoints accept `pageNumber` (default `1`) and `pageSize` (default `10`). For example, `GET /api/v1/donations?pageNumber=2&pageSize=10` returns the second page of the current user's donations. Existing donation filters can be combined with page parameters. Counts reflect the filtered, authorized query before paging. Empty pages are successful responses with an empty `data` array.

```json
{
  "isSuccess": true,
  "message": "Donations retrieved successfully.",
  "isFailure": false,
  "data": [],
  "pagination": {
    "pageNumber": 1,
    "pageSize": 10,
    "totalCount": 0,
    "totalPages": 0,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

Page values must be positive and produce an offset within the supported integer range. Invalid pagination returns HTTP 400. The shared controller mapping returns HTTP 200 for success, 404 for missing records, 403 for denied access, and 400 for other service failures. Clients that previously consumed whole collections must request subsequent pages using the pagination metadata.

### Cursor-based keyset pagination (Mobile feed endpoints)

Mobile feed endpoints use cursor-based keyset pagination via `CursorPagedResult<T>` to provide O(1) seek performance for infinite-scrolling lists without offset skips or duplicates:

- `GET /api/v1/donations/feed`
- `GET /api/v1/monasteries/feed`
- `GET /api/v1/monasteries/search/feed`
- `GET /api/v1/monasteries/mine/feed`
- `GET /api/v1/user/{id}/notification/feed`
- `GET /api/v1/user/{id}/invitations/feed`

These endpoints accept `lastId` (integer, optional; omit on initial fetch) and `pageSize` (default `15`). Responses return `data` along with `pagination: { nextCursor, hasNextPage, pageSize }`:

```json
{
  "isSuccess": true,
  "message": "Feed retrieved successfully.",
  "data": [],
  "pagination": {
    "nextCursor": 15,
    "hasNextPage": true,
    "pageSize": 15
  }
}
```

- Build: `dotnet build HsumChaint.slnx`
- Tests: `dotnet test HsumChaint.Tests/HsumChaint.Tests.csproj`
- Run API: `dotnet run --project HsumChaint.API`

## 6) Legacy notes

- `dotnet ef dbcontext scaffold ...` command kept below for database scaffolding tasks.
- `docker compose up --build`
