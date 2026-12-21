# ServiceFlow — Access Control (RBAC and branch scope)

Revision: r85 (2026-12-18). Applies to the HTTP API under `/api/v1` and the application service layer (`OperationsService`).

## 1. Authentication and roles

All routes except `/api/v1/auth/login`, `/api/v1/auth/csrf`, health endpoints and `/openapi/*` require an authenticated cookie session. Write requests require the `X-CSRF-TOKEN` header obtained from `GET /api/v1/auth/csrf`.

Roles (RBAC at route level, `RequireAuthorization`):

| Role | Purpose |
|---|---|
| Administrator | Full access; branch scope is unrestricted |
| Dispatcher | Intake, triage, scheduling, work-order lifecycle, estimates (write) |
| Technician | Diagnostics, work logs, repair tasks (assigned technician only for start/complete) |
| WarehouseManager | Parts catalog view, reservations, releases |
| Manager | Cancellation, audit view, analytics |
| Customer | Customer portal: own requests, own estimates (decision) |

Service-level checks complement route roles: a user must both pass the route role check AND the branch/customer scope check.

## 2. Branch scope

- `Administrator` — all branches (`scope = null`, no restriction).
- Non-admin staff (`Dispatcher`, `Technician`, `WarehouseManager`, `Manager`) — accessible branches are the union of the home branch (`users.branch_id`) and `user_branch_access.branch_id` rows for the user. If no branch is assigned, the scope is empty: every branch-scoped read or write is denied.
- `Customer` (customer-only accounts) — staff branch scope does not apply. Access is limited to the customer account(s) the user is a member of (`customer_user_accounts`) through `CustomerAccessPolicy` and the estimate/request membership checks.

Denials throw `ForbiddenOperationException` and are returned by the HTTP API as `403 Forbidden` with the standard `ApiErrorResponse` body.

### 2.1. List and read scope

Lists are filtered in `OperationsRepository` using the accessible branch ids (`branchIds` argument):

| Route | Filter |
|---|---|
| `GET /api/v1/customers` | `customers.branch_id` |
| `GET /api/v1/assets` | `customers.branch_id` of the asset's customer |
| `GET /api/v1/requests` | `service_requests.branch_id` |
| `GET /api/v1/work-orders` | `service_requests.branch_id` of the work order |
| `GET /api/v1/technicians` | technician's branch or explicit `user_branch_access` row |
| `GET /api/v1/appointments`, `/appointments/{id}` | work order's branch |
| `GET /api/v1/work-logs/{id}`, `/work-orders/{id}/work-logs` | work order's branch |
| `GET /api/v1/repair-tasks/{id}`, `/work-orders/{id}/repair-tasks` | work order's branch |
| `GET /api/v1/reservations` | work order's branch |
| `GET /api/v1/dashboard` | customers, assets, requests, work orders of accessible branches |

Point reads verify the resource branch: `GET /customers/{id}`, `GET /customers/{id}/contacts`, `GET /assets/{id}`, `GET /work-orders/{id}/diagnostics`, `GET /diagnostics/{id}`, `GET /estimates/{id}`, `GET /work-orders/{id}/estimates`, `/estimates/latest`, `GET /work-orders/{id}/appointments`, `GET /appointments/{id}`, `GET /work-orders/{id}/work-logs`, `GET /work-logs/{id}`, `GET /work-orders/{id}/repair-tasks`, `GET /repair-tasks/{id}`.

Customer-only users reading estimates are checked by customer membership (`HasCustomerMembershipAsync`) instead of staff branch scope.

### 2.2. Write scope

Every mutating command verifies that the target resource belongs to the current user's branch scope:

- Customers and contacts: create uses the user's home branch; update, deactivate, reactivate, archive, contact create/primary/deactivate check `customer.branch_id`.
- Assets: create checks the customer branch; update, out-of-service, return-to-service, retire, archive check the asset's customer branch.
- Service requests: create checks the customer branch; triage, accept, reject, start, resolve, close, reopen check `service_requests.branch_id`.
- Work orders: create checks the customer branch; diagnosis start/complete, estimate approve/reject, schedule, start, complete, quality pass/fail, deliver check the service-request branch; complete-diagnosis-from-protocol and schedule-from-appointment check the work-order branch; cancel checks the service-request branch (SYSTEM actor is not branch-scoped); child commands (diagnostics, appointments, work logs, repair tasks, estimates, reservations, reservation release) check the work-order branch.
- Estimates: create draft, terms, add/remove item, submit, approve/reject version, decline repair check the work-order/service-request branch.
- Parts reservations: create reservation and release check the work-order branch before any inventory call.

### 2.3. Global (not branch-filtered) data

- Parts catalog (`GET /api/v1/parts`, `POST /api/v1/parts`) is shared across branches; creation is restricted to `Administrator`.
- Audit log (`GET /api/v1/audit`) is global and restricted to `Administrator` and `Manager`.
- Notifications (`GET /api/v1/notifications`, `POST /api/v1/notifications/{id}/read`) are scoped to the current recipient only.

## 3. Route role matrix (operations)

| Route | Allowed roles |
|---|---|
| `GET /dashboard` | StaffRoles |
| `GET /customers`, `GET /customers/{id}`, `GET /customers/{id}/contacts` | StaffRoles |
| `POST /customers` | DispatcherRoles |
| `PUT /customers/{id}`, contacts primary/deactivate, deactivate/reactivate | DispatcherRoles |
| `POST /customers/{id}/archive` | Administrator |
| `POST /customers/{id}/contacts` | DispatcherRoles |
| `GET /assets`, `GET /assets/{id}` | StaffRoles |
| `POST /assets`, `PUT /assets/{id}`, out-of-service, return-to-service, retire | DispatcherRoles |
| `POST /assets/{id}/archive` | Administrator |
| `GET /requests` | StaffRoles |
| `POST /requests`, `POST /service-requests` | RequestRoles (Administrator, Dispatcher, Customer; Customer membership enforced) |
| `POST /requests/{id}/triage`, `/accept`, `/reject`, `/close`, `/reopen` | DispatcherRoles |
| `POST /requests/{id}/start`, `/resolve` | TechnicianRoles |
| `GET /technicians`, `GET /work-orders` | StaffRoles |
| `POST /work-orders` | DispatcherRoles |
| `POST /work-orders/{id}/diagnosis/start`, `/diagnosis`, `/diagnosis/complete` | TechnicianRoles |
| `GET /appointments`, `/appointments/{id}` | StaffRoles |
| `POST /work-orders/{id}/appointments`, `PUT /appointments/{id}`, `POST /appointments/{id}/cancel` | DispatcherRoles |
| `GET /work-orders/{id}/work-logs`, `GET /work-logs/{id}` | StaffRoles |
| `POST /work-orders/{id}/work-logs/start`, `/stop` | TechnicianRoles |
| `GET /work-orders/{id}/repair-tasks`, `GET /repair-tasks/{id}` | StaffRoles |
| `POST /work-orders/{id}/repair-tasks`, `PUT /repair-tasks/{id}` | RepairTaskComposeRoles (Administrator, Dispatcher, Technician) |
| `POST /repair-tasks/{id}/start`, `/complete` | RepairTaskAssignRoles (Technician only, assigned) |
| `POST /repair-tasks/{id}/cancel` | RepairTaskCancelRoles (Administrator, Dispatcher, Manager) |
| `GET /work-orders/{id}/diagnostics`, `GET /diagnostics/{id}` | StaffRoles |
| `POST /work-orders/{id}/diagnostics`, `POST /diagnostics/{id}/finalize` | TechnicianRoles |
| `GET /work-orders/{id}/estimates`, `/estimates/latest`, `GET /estimates/{id}` | EstimateReadRoles (Administrator, Dispatcher, Technician, Manager, Customer) |
| `POST /work-orders/{id}/estimates`, `PUT /estimates/{id}/terms`, items add/remove, submit | EstimateWriteRoles (Administrator, Dispatcher, Technician) |
| `POST /estimates/{id}/approve`, `/reject`, `/decline` | EstimateDecisionRoles (Administrator, Customer; Customer membership enforced) |
| `POST /work-orders/{id}/estimate/approve`, `/estimate/reject` | DispatcherRoles |
| `POST /work-orders/{id}/schedule`, `/schedule/appointment` | DispatcherRoles |
| `POST /work-orders/{id}/start`, `/complete` | TechnicianRoles |
| `POST /work-orders/{id}/quality/pass`, `/quality/fail`, `/deliver` | DispatcherRoles |
| `POST /work-orders/{id}/cancel` | CancellationRoles (Administrator, Dispatcher, Manager) |
| `GET /parts`, `GET /reservations` | StaffRoles |
| `POST /parts` | Administrator |
| `POST /work-orders/{id}/reservations`, `POST /reservations/{id}/release` | StaffRoles |
| `GET /audit` | Administrator, Manager |
| `GET /notifications`, `POST /notifications/{id}/read` | Any authenticated user (own notifications) |

StaffRoles = Administrator, Dispatcher, Technician, WarehouseManager, Manager.
DispatcherRoles = Administrator, Dispatcher.
TechnicianRoles = Administrator, Dispatcher, Technician.

## 4. Tests

- `tests/ServiceFlow.IntegrationTests/Operations/BranchScopeWriteIntegrationTests.cs` — foreign-branch dispatcher denied on customer update/deactivate, asset and request creation, work-order diagnosis start, appointment, cancel, reservation, estimate read; same-branch dispatcher and explicitly granted branch succeed.
- `tests/ServiceFlow.IntegrationTests/Operations/RepairTaskConcurrencyIntegrationTests.cs`, `TechnicianAuthorizationIntegrationTests.cs` — direct-service identities seeded with `branch_id`.
- `tests/ServiceFlow.IntegrationTests/Idempotency/G5HomeBranchTests.cs`, `G5BranchProtocolTests.cs` — home branch invariants.
