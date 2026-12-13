# FECHS Complaint Workflow Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn SukoonDesk into a FECHS-branded single-society portal with admin-moderated complaints, block-based supervisor routing, two-step closure with 24 h auto-close, rich media evidence, supervisor reports and dashboard UI fixes.

**Architecture:** Server rules (transitions, visibility, media limits, routing, notifications) move into small focused classes under `src/SukoonDesk.Api/Complaints/`, called by the existing minimal-API endpoint files, so they can be unit-tested. A hosted service handles auto-close and suspension expiry. The React app gets a single-society config, a shared click-outside hook, and rebuilt complaint pages.

**Tech Stack:** ASP.NET Core 10 minimal API, EF Core 10 (SQLite dev via `EnsureCreated` + `SchemaUpgrade`; Postgres prod via migrations), xUnit + EF Core SQLite in-memory for tests, React 19 + TypeScript + Vite + TanStack Query.

**Spec:** `docs/superpowers/specs/2026-12-09-fechs-complaint-workflow-design.md`

## Global Constraints

- Do **not** deploy and do **not** run anything against production. Work on `shoaib-dev` only.
- Enum values are stored as integers: never reorder `ComplaintStatus`; append `Approved = 10` only.
- Every schema change needs both a `SchemaUpgrade.ApplyAsync` step (dev SQLite) and an EF migration (`dotnet ef migrations add FechsComplaintWorkflow --project src/SukoonDesk.Api --output-dir Infrastructure/Migrations` with `Database__Provider=Postgres`).
- New mutating endpoints keep CSRF (no `DisableAntiforgery` except multipart uploads, as today) and the existing rate limiters.
- Status labels shown to users: Submitted → "Submitted – awaiting approval", Approved → "Approved", Resolved → "Completed", Rejected → "Declined".
- Limits: 3 images (≤8 MB, jpeg/png/webp), 1 audio (≤3 MB, ≤60 s client-side), 1 video (≤25 MB, ≤30 s client-side). Auto-close default 24 h (`complaints.autoCloseHours`). Suspension 7 days. Completed note ≥10 chars or ≥1 image.
- Times shown in emails/messages in `Asia/Karachi`.
- All new UI strings go through the existing i18n provider with Urdu entries; layouts must work in RTL.
- Frontend checks: `npm run typecheck --prefix apps/web` and `npm run lint --prefix apps/web` must pass at the end of every frontend task.

## Review Focus

- Supervisor or manager opening `/app/complaints/{id}` or `/api/files/{id}` of a Submitted complaint by guessing the id → must get 404, not the content. (Task 3 test `Staff_without_approve_cannot_see_submitted`; Task 6 test `File_of_submitted_complaint_hidden_from_supervisor`.)
- Resident uploading a 4th image or a 2nd video through the API directly, bypassing the UI → 400. (Task 6 tests.)
- A complaint approved for a block with no supervisor → status Approved, admins notified, nothing crashes. (Task 4 test `Approve_without_block_supervisor_sets_Approved`.)
- Auto-close run while the server was asleep for days → closes each overdue Completed complaint once, with one status event. (Task 5 test `AutoClose_is_idempotent`.)
- Suspended resident trying to submit a complaint or comment from an old browser session → 403 with the suspension message. (Task 5 test `Suspended_resident_cannot_create_complaint`.)

---

### Task 1: Test project, data model and schema

**Files:**
- Create: `tests/SukoonDesk.Api.Tests/SukoonDesk.Api.Tests.csproj` (xUnit, references the API project, `Microsoft.EntityFrameworkCore.Sqlite`), `tests/SukoonDesk.Api.Tests/TestDb.cs`, `tests/SukoonDesk.Api.Tests/SchemaTests.cs`
- Modify: `SukoonDesk.slnx` (add test project), `src/SukoonDesk.Api/Domain/Entities.cs`, `src/SukoonDesk.Api/Infrastructure/AppDbContext.cs`, `src/SukoonDesk.Api/Infrastructure/SchemaUpgrade.cs`, `src/SukoonDesk.Api/Security/PermissionAuthorization.cs`, `src/SukoonDesk.Api/Infrastructure/SeedData.cs`
- Create: EF migration `FechsComplaintWorkflow` under `src/SukoonDesk.Api/Infrastructure/Migrations/`

**Interfaces:**
- Produces:
  - `Block { Guid Id; Guid TenantId; Guid ProjectId; TenantProject Project; string Name; string Code; Guid? SupervisorMembershipId; TenantMembership? SupervisorMembership; bool IsActive = true; int SortOrder; DateTimeOffset CreatedAt }`, `DbSet<Block> Blocks`, unique index `(TenantId, ProjectId, Code)`.
  - `PublicMember.BlockId: Guid?`, `PublicMember.BlockRef: Block?`
  - `Complaint.BlockId: Guid?`, `Complaint.Block: Block?`, `ApprovedAt: DateTimeOffset?`, `ApprovedByMembershipId: Guid?`, `DeclineReason: string = ""`, `PolicyAcceptedAt: DateTimeOffset?`
  - `TenantMembership.SuspendedUntil: DateTimeOffset?`, `SuspensionReason: string = ""`
  - `ComplaintStatus.Approved = 10` (append; give existing members explicit values 0–9 to lock them)
  - `Permissions.ComplaintsApprove = "complaints.approve"`, seeded to "Society Administrator" only.
  - Settings seeded per tenant: `complaints.policy` (spec §9 default text, one rule per line), `complaints.autoCloseHours` = `24`.
  - `TestDb.Create(): (AppDbContext db, SqliteConnection conn)` — open in-memory SQLite, `EnsureCreated`, seeded with one tenant, roles (admin, supervisor, manager, resident) and memberships, exposed as `TestDb.Seed` record with their ids.

- [ ] **Step 1: Write failing test** `SchemaTests.Model_round_trips_new_fields`: create a `Block` with supervisor, a `Complaint` with `Status = ComplaintStatus.Approved`, `BlockId`, `ApprovedAt`; save, reload; assert `(int)ComplaintStatus.Approved == 10`, `(int)ComplaintStatus.Cancelled == 9`, fields equal.
- [ ] **Step 2: Run** `dotnet test tests/SukoonDesk.Api.Tests` → fails to compile (types missing).
- [ ] **Step 3: Implement** the entity, DbContext, permission and seed changes; add `EnsureColumnAsync`/create-table steps to `SchemaUpgrade` for every new column and the `Blocks` table; generate the Postgres migration.
- [ ] **Step 4: Run** `dotnet test tests/SukoonDesk.Api.Tests` → PASS; `dotnet build` → 0 errors.
- [ ] **Step 5: Commit** `feat: add blocks, moderation and suspension fields`

### Task 2: Local data reset command

**Files:**
- Create: `src/SukoonDesk.Api/Infrastructure/DataReset.cs`, `tests/SukoonDesk.Api.Tests/DataResetTests.cs`
- Modify: `src/SukoonDesk.Api/Program.cs` (before `app.Run`: if `args` contains `reset-data`, require `--confirm`, run, exit)

**Interfaces:**
- Produces: `DataReset.RunAsync(AppDbContext db, IFileStorage storage, ILogger logger, CancellationToken ct): Task<DataResetResult>` where `DataResetResult(int TenantsDeleted, int UsersDeleted)`. Keeps users with `IsPlatformAdmin`, the tenants/memberships/roles those users belong to, `Permissions`, global (`TenantId == null`) settings and Data Protection keys. Deletes everything else, including stored files under deleted tenants.

- [ ] **Step 1: Write failing test** `DataResetTests.Keeps_only_platform_admin`: seed a platform admin in tenant A and a resident + complaint in tenant B; run; assert tenant B, its users, complaints and notifications are gone, the platform admin user and tenant A remain, `Permissions` count unchanged.
- [ ] **Step 2: Run** → FAIL (type missing).
- [ ] **Step 3: Implement** `DataReset.RunAsync` (delete in FK-safe order in one transaction) and the `reset-data --confirm` CLI branch; without `--confirm` print what would be deleted and exit 1.
- [ ] **Step 4: Run** tests → PASS.
- [ ] **Step 5: Commit** `feat: add local reset-data command`

### Task 3: Complaint rules — transitions and visibility

**Files:**
- Create: `src/SukoonDesk.Api/Complaints/ComplaintRules.cs`, `tests/SukoonDesk.Api.Tests/ComplaintRulesTests.cs`
- Modify: `src/SukoonDesk.Api/Endpoints/ComplaintEndpoints.cs` (replace `AllowedTransitions`, `ListAsync`/`GetAsync`/upload/comment visibility checks), `src/SukoonDesk.Api/Endpoints/DashboardEndpoints.cs`, `src/SukoonDesk.Api/Endpoints/InsightEndpoints.cs` (exclude hidden statuses for non-approvers)

**Interfaces:**
- Produces:
  - `record ComplaintViewer(Guid MembershipId, bool CanApprove, bool CanViewAll, bool CanUpdateStatus, bool IsResidentOwner)`; `ComplaintViewerFactory.ForStaffAsync(AppDbContext db, Guid membershipId, Complaint c)`.
  - `ComplaintRules.IsVisible(Complaint c, ComplaintViewer v): bool` — owner always; `CanApprove` always; others only if status ∉ {Submitted, Rejected} and (`CanViewAll` or assigned to them).
  - `ComplaintRules.VisibleTo(IQueryable<Complaint> q, ComplaintViewer v): IQueryable<Complaint>` (same rule, translatable).
  - `ComplaintRules.CanTransition(Complaint c, ComplaintStatus to, ComplaintViewer v): bool` — table from spec §4 plus actor rules: Submitted→Assigned/Approved/Rejected only `CanApprove`; Assigned/InProgress/WaitingOnResident/Reopened moves by assigned supervisor or `CanUpdateStatus`; Resolved→Closed/Reopened only resident owner; Closed→Reopened only `CanApprove`.
  - `ComplaintRules.IsOverdue(Complaint c, DateTimeOffset now): bool` — false for Submitted, Resolved, Closed, Rejected, Cancelled.
  - `ComplaintRules.Label(ComplaintStatus s): string` (labels from Global Constraints).

- [ ] **Step 1: Write failing tests:** `Staff_without_approve_cannot_see_submitted` (supervisor viewer, Submitted → `IsVisible` false; `VisibleTo` excludes it), `Admin_sees_submitted`, `Owner_sees_own_declined`, `Supervisor_cannot_approve` (`CanTransition(Submitted→Assigned)` false), `Only_owner_confirms_completed`, `Closed_reopen_requires_approve`, `Approved_counts_overdue_Resolved_does_not`.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement** `ComplaintRules` and swap all visibility/transition checks in the endpoint files to use it. Hidden complaints return 404 (not 403).
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: central complaint visibility and transition rules`

### Task 4: Moderation, block routing and notifications

**Files:**
- Create: `src/SukoonDesk.Api/Complaints/ComplaintModeration.cs`, `src/SukoonDesk.Api/Complaints/ComplaintNotifier.cs`, `src/SukoonDesk.Api/Complaints/BlockRouter.cs`, `tests/SukoonDesk.Api.Tests/ModerationTests.cs`, `tests/SukoonDesk.Api.Tests/NotifierTests.cs`
- Modify: `src/SukoonDesk.Api/Endpoints/ComplaintEndpoints.cs` (routes `POST /api/complaints/{id}/approve`, `POST /api/complaints/{id}/decline`, both requiring `complaints.approve`; `CreateAsync` for staff: requires `BlockId`, starts approved and routes), `src/SukoonDesk.Api/Endpoints/PublicEndpoints.cs` (`CreateComplaintAsync`: status Submitted, `BlockId` from member, no rule routing, `PolicyAccepted` required), `src/SukoonDesk.Api/Infrastructure/WhatsAppSender.cs` (`NotificationDispatcher`: accept optional HTML body for detailed emails; use tenant name instead of "SukoonDesk" in subject/header)

**Interfaces:**
- Consumes: `ComplaintRules` (Task 3), entities (Task 1).
- Produces:
  - `BlockRouter.ResolveSupervisorAsync(AppDbContext db, Complaint c, CancellationToken ct): Task<Guid?>` — active block's active supervisor membership.
  - `ComplaintModeration.ApproveAsync(Complaint c, Guid adminId, Guid? categoryId, ComplaintPriority? priority, CancellationToken ct)` → sets `ApprovedAt/By`, resets `DueAt = now + category.DefaultSlaHours`, status Assigned or Approved, adds status event, calls notifier.
  - `ComplaintModeration.DeclineAsync(Complaint c, Guid adminId, DeclineReason reason, string? note, bool suspend, CancellationToken ct)`; `enum DeclineReason { PolicyViolation, AbusiveLanguage, Duplicate, NotSocietyMatter, InsufficientDetail, Other }`; suspend sets resident membership `Status = Suspended`, `SuspendedUntil = now + 7 days`, `SuspensionReason`.
  - `ComplaintNotifier` with one method per matrix row in spec §7: `SubmittedAsync`, `ApprovedAsync`, `DeclinedAsync`, `StatusChangedAsync`, `CompletedAsync`, `ReopenedAsync`, `ClosedAsync`, `StaffReplyAsync`, `ResidentReplyAsync`, `SuspensionLiftedAsync`. Admin recipients = active memberships holding `complaints.approve`.
  - Request records: `ApproveRequest(Guid? CategoryId, ComplaintPriority? Priority)`, `DeclineRequest(DeclineReason Reason, string? Note, bool Suspend)`, `PublicComplaintRequest` gains `bool PolicyAccepted`, `CreateComplaintRequest` gains `Guid BlockId`.

- [ ] **Step 1: Write failing tests:** `Public_complaint_starts_submitted_and_notifies_admins_only` (resident + every admin get one notification, supervisor gets none), `Approve_with_block_supervisor_assigns_and_notifies` (status Assigned, supervisor notified, resident notification message contains number, supervisor name, block, "Approved", due date), `Approve_without_block_supervisor_sets_Approved` (admins get "No supervisor for block"), `Decline_and_suspend_sets_7_day_suspension`, `Decline_without_suspend_keeps_member_active`, `Staff_created_complaint_skips_moderation`, `Public_complaint_requires_policy_acceptance` (400).
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement** the three classes and wire the endpoints. Remove `AssignmentRule` evaluation from both create paths. Audit every existing `AddNotification`/`NotifyAsync` call (`grep -rn "AddNotification\|NotifyAsync" src/SukoonDesk.Api`) and route each through `ComplaintNotifier`.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: admin moderation with block routing and role-scoped notifications`

### Task 5: Completion, resident confirmation, auto-close and suspension expiry

**Files:**
- Create: `src/SukoonDesk.Api/Complaints/ComplaintLifecycle.cs`, `src/SukoonDesk.Api/Complaints/ComplaintMaintenanceService.cs` (`BackgroundService`), `tests/SukoonDesk.Api.Tests/LifecycleTests.cs`
- Modify: `src/SukoonDesk.Api/Endpoints/ComplaintEndpoints.cs` (`ChangeStatusAsync` uses `ComplaintLifecycle`; `GetAsync` calls `AutoCloseIfDueAsync`), `src/SukoonDesk.Api/Endpoints/PublicEndpoints.cs` (new `POST /api/public/complaints/{number}/confirm` and `/not-resolved`; suspended-with-`SuspendedUntil` members may sign in and read but `CreateComplaintAsync`, `AddCommentAsync` and uploads return 403 with "Your account is suspended until {date}: {reason}"; `CurrentMemberAsync` and `SignInCoreAsync` allow `Suspended` only when `SuspendedUntil` is set), `src/SukoonDesk.Api/Program.cs` (`AddHostedService<ComplaintMaintenanceService>()`)

**Interfaces:**
- Consumes: `ComplaintRules`, `ComplaintNotifier`.
- Produces:
  - `ComplaintLifecycle.CompleteAsync(Complaint c, Guid actorId, string? note, IReadOnlyList<IFormFile> photos, CancellationToken ct)` — 400 unless note ≥10 chars or ≥1 photo; writes a public comment with photos, sets `Resolved`, `ResolvedAt`.
  - `ComplaintLifecycle.ConfirmAsync(...)` → Closed; `NotResolvedAsync(..., string reason)` → Reopened then auto Assigned to the same supervisor.
  - `ComplaintLifecycle.AutoCloseDueAsync(AppDbContext db, DateTimeOffset now, CancellationToken ct): Task<int>` and `AutoCloseIfDueAsync(Complaint c, DateTimeOffset now, CancellationToken ct)`; note "Automatically closed 24 hours after completion".
  - `ComplaintLifecycle.LiftExpiredSuspensionsAsync(AppDbContext db, DateTimeOffset now, CancellationToken ct): Task<int>`.
  - Staff endpoint `POST /api/complaints/{id}/complete` (multipart: `note`, `photos[]`).
  - `ComplaintMaintenanceService` runs both every 15 minutes in a new scope.

- [ ] **Step 1: Write failing tests:** `Complete_requires_note_or_photo`, `Resident_confirm_closes`, `Not_resolved_reassigns_same_supervisor`, `AutoClose_closes_after_24h_only` (23 h → unchanged, 24 h → Closed), `AutoClose_is_idempotent` (run twice → one status event), `Suspended_resident_cannot_create_complaint`, `Expired_suspension_is_lifted_and_notified`, `Manual_suspension_still_blocks_sign_in`.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: completed stage with resident confirmation and auto-close`

### Task 6: Complaint media (images, voice, video) and protected file streaming

**Files:**
- Create: `src/SukoonDesk.Api/Complaints/MediaPolicy.cs`, `tests/SukoonDesk.Api.Tests/MediaPolicyTests.cs`
- Modify: `src/SukoonDesk.Api/Endpoints/PublicEndpoints.cs` (`SaveAttachmentAsync`, `DownloadAttachmentAsync`)

**Interfaces:**
- Produces:
  - `enum MediaKind { Image, Audio, Video }`; `MediaPolicy.Classify(string contentType): MediaKind?`; `MediaPolicy.MaxBytes(MediaKind)` (8 MB / 3 MB / 25 MB); `MediaPolicy.MaxCount(MediaKind)` (3 / 1 / 1); `MediaPolicy.HasValidSignatureAsync(Stream s, string contentType, CancellationToken ct): Task<bool>` (existing image checks + WebM/Matroska `1A 45 DF A3`, OGG `OggS`, MP4/MOV `ftyp` at offset 4, MP3 `ID3` or frame sync `FF Ex/Fx`).
  - `SaveAttachmentAsync` enforces kind/size/signature, and for complaint-level attachments (no comment) the per-complaint count and "only while Submitted" (staff completion photos go through Task 5 as comment attachments).
  - `DownloadAttachmentAsync` uses `ComplaintRules.IsVisible` for staff viewers, owner check for residents, returns 404 when hidden, and `Results.File(..., enableRangeProcessing: true)` with inline disposition.

- [ ] **Step 1: Write failing tests:** `Fourth_image_rejected`, `Second_video_rejected`, `Audio_over_3MB_rejected`, `Fake_mp4_signature_rejected`, `Media_after_approval_rejected`, `File_of_submitted_complaint_hidden_from_supervisor` (404), `Admin_can_stream_video_of_submitted`.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.** (If `S3FileStorage.ReadAsync` returns a non-seekable stream, buffer to a `MemoryStream` before returning so range requests work.)
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: voice and video evidence with protected streaming`

### Task 7: Blocks API, required block on registration, single-society config, policy

**Files:**
- Create: `src/SukoonDesk.Api/Endpoints/BlockEndpoints.cs`, `tests/SukoonDesk.Api.Tests/BlockTests.cs`
- Modify: `src/SukoonDesk.Api/Endpoints/PublicEndpoints.cs` (`RegisterAsync`/`RegisterDirectAsync` require `BlockId` in the chosen project; `SocietyAsync` returns blocks per project; `MemberPayload` includes block; resident `PUT /api/public/me/block` for members with `BlockId == null`), `src/SukoonDesk.Api/Endpoints/OperationsAdminEndpoints.cs` (remove assignment-rule routes), `src/SukoonDesk.Api/Endpoints/SettingEndpoints.cs` (`/api/settings/public` adds `singleSocietySlug`, `complaintPolicy` lines), `src/SukoonDesk.Api/Program.cs` (map block endpoints), `src/SukoonDesk.Api/appsettings.json` (`"SingleSociety": { "Slug": "" }`), `src/SukoonDesk.Api/appsettings.Development.json` (`"Slug": "fechs"`)

**Interfaces:**
- Produces:
  - `GET/POST/PUT/DELETE /api/blocks` (`settings.manage`): `BlockRequest(Guid ProjectId, string Name, string Code, Guid? SupervisorMembershipId, bool IsActive, int SortOrder)`; list rows include `openComplaints`, `supervisor { id, displayName }`, `project { id, name, code }`.
  - `GET /api/blocks/unassigned-residents` → residents with `BlockId == null`.
  - Supervisor must hold a role with `CanReceiveAssignments`; deleting a block with complaints → 409, deactivate instead.
  - `PublicRegistrationRequest` gains `Guid? BlockId` (required).

- [ ] **Step 1: Write failing tests:** `Register_requires_block_in_project`, `Block_supervisor_must_receive_assignments`, `Delete_block_with_complaints_conflicts`, `Public_settings_expose_single_society_slug_and_policy`.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` → all PASS.
- [ ] **Step 5: Commit** `feat: blocks with supervisors and required resident block`

### Task 8: Supervisor reports

**Files:**
- Create: `src/SukoonDesk.Api/Complaints/SupervisorReport.cs`, `tests/SukoonDesk.Api.Tests/SupervisorReportTests.cs`
- Modify: `src/SukoonDesk.Api/Endpoints/InsightEndpoints.cs` (`GET /api/reports/supervisors?from&to`, `reports.view`; add a section to `export.pdf`), `src/SukoonDesk.Api/Infrastructure/ReportPdfBuilder.cs`, `src/SukoonDesk.Api/Endpoints/DashboardEndpoints.cs` (top 5 rows for admin dashboard)

**Interfaces:**
- Produces: `SupervisorReport.BuildAsync(AppDbContext db, Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct): Task<IReadOnlyList<SupervisorReportRow>>`; `SupervisorReportRow(Guid MembershipId, string Name, string[] Blocks, int Assigned, int Open, int InProgress, int Completed, int Closed, int Reopened, int Overdue, double? AvgHoursToStart, double? AvgHoursToComplete, double? AvgHoursToClose, double CompletionRate, double? AvgRating)`. Durations from `ComplaintStatusEvent` (first Assigned → first InProgress / first Resolved / Closed).

- [ ] **Step 1: Write failing test** `Report_counts_and_averages`: two supervisors, fixed event timestamps; assert counts, `AvgHoursToComplete == 30.0`, `CompletionRate == 0.5`, overdue uses `ComplaintRules.IsOverdue`.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat: per-supervisor performance report`

### Task 9: Frontend shell — single-society mode, landing, loading screen, language switcher, click-outside

**Files:**
- Create: `apps/web/src/lib/useDismiss.ts`, `apps/web/src/lib/society.ts`
- Modify: `apps/web/src/components/LoadingScreen.tsx`, `apps/web/src/pages/LandingPage.tsx`, `apps/web/src/components/AppShell.tsx`, `apps/web/src/i18n/LanguageSwitcher.tsx`, `apps/web/src/i18n/i18n.css`, `apps/web/src/main.tsx` or `App.tsx` (where the switcher is mounted), `apps/web/src/components/SocietyFinder.tsx`, `apps/web/src/pages/PublicComplaintPage.tsx`, `apps/web/src/pages/AuthPages.tsx`, `apps/web/src/index.css`, `apps/web/src/i18n/I18nProvider.tsx`

**Interfaces:**
- Produces:
  - `useDismiss(ref: RefObject<HTMLElement | null>, open: boolean, onClose: () => void): void` — closes on outside `pointerdown`, `Escape`, and route change.
  - `useSociety(): { singleSocietySlug: string | null; name: string; logoUrl?: string; policy: string[]; isLoading: boolean }` from `/api/settings/public`.
  - `<LanguageSwitcher variant="header" | "nav" />` — no fixed positioning; menu opens downward.

- [ ] **Step 1: Implement** `useDismiss` and apply to profile, notification and language menus in `AppShell`.
- [ ] **Step 2: Implement** `LanguageSwitcher` variants; remove the fixed-position CSS; mount it in the `AppShell` header and in public page nav bars.
- [ ] **Step 3: Implement** `useSociety`; when `singleSocietySlug` is set: hide "Request access" everywhere, skip `SocietyFinder`, hide the Society URL field, brand landing with the society name; landing primary CTAs "Register complaint" and "Track my complaint", "Staff sign in" secondary. `/sign-up` stays routable.
- [ ] **Step 4: Redesign** `LoadingScreen` per spec §2 (logo/mark pulse, society name, indeterminate bar, translated "Preparing your workspace…", `prefers-reduced-motion`).
- [ ] **Step 5: Verify** `npm run typecheck --prefix apps/web` and `npm run lint --prefix apps/web` pass; run the app and check in the browser pane: Save buttons on Settings and Roles are not covered; menus close on outside click and Escape; landing shows FECHS branding; RTL (Urdu) layout intact.
- [ ] **Step 6: Commit** `feat: FECHS single-society shell, header language switcher, dismissable menus`

### Task 10: Frontend — Blocks & routing, registration block, complaint form with media and policy

**Files:**
- Create: `apps/web/src/pages/BlocksRoutingPage.tsx`, `apps/web/src/components/VoiceRecorder.tsx`, `apps/web/src/components/EvidencePicker.tsx`, `apps/web/src/components/ComplaintPolicy.tsx`, `apps/web/src/pages/ComplaintPolicyPage.tsx`
- Modify: `apps/web/src/App.tsx` (route `categories` → `BlocksRoutingPage`, route `/complaint-policy`), `apps/web/src/pages/CategoriesPage.tsx` (becomes the Categories tab component, routing-rules UI removed), `apps/web/src/components/AppShell.tsx` (nav label "Blocks & routing"), `apps/web/src/pages/PublicComplaintPage.tsx`, `apps/web/src/lib/types.ts`, `apps/web/src/i18n/I18nProvider.tsx`

**Interfaces:**
- Consumes: Task 7 block endpoints; Task 4 `PolicyAccepted`; Task 6 upload rules.
- Produces:
  - `<VoiceRecorder maxSeconds={60} value={Blob | null} onChange={(b: Blob | null) => void} />` — MediaRecorder, countdown, auto-stop, playback, re-record, delete; picks `audio/webm` or `audio/mp4` via `MediaRecorder.isTypeSupported`.
  - `<EvidencePicker images={File[]} video={File | null} onChange=... maxImages={3} maxVideoSeconds={30} />` — reads video duration via a hidden `<video>`; rejects >30 s with a message.
  - `<ComplaintPolicy rules={string[]} />`.

- [ ] **Step 1: Implement** `BlocksRoutingPage` with Blocks tab (per-project CRUD, supervisor picker, open count, "Residents without a block" list) and Categories tab.
- [ ] **Step 2: Implement** required block dropdown in registration (filtered by selected project) and the "choose your block" prompt for members with no block before complaining.
- [ ] **Step 3: Implement** `VoiceRecorder`, `EvidencePicker`, policy list + required checkbox on the complaint form; upload sequence: create complaint → upload images, audio, video; show per-file errors from the server.
- [ ] **Step 4: Verify** typecheck + lint pass; in the browser pane: record a 65 s voice note (stops at 60 s), pick a 40 s video (rejected), add 4 images (4th blocked), submit without policy tick (blocked), submit valid complaint → appears as "Submitted – awaiting approval".
- [ ] **Step 5: Commit** `feat: blocks page and rich complaint form`

### Task 11: Frontend — complaint pages, approval queue, notifications page

**Files:**
- Create: `apps/web/src/components/StatusTracker.tsx`, `apps/web/src/components/EvidenceGallery.tsx`, `apps/web/src/components/ComplaintActions.tsx`, `apps/web/src/pages/NotificationsPage.tsx`
- Modify: `apps/web/src/pages/ComplaintDetailPage.tsx`, `apps/web/src/pages/ComplaintsPage.tsx` ("Awaiting approval" tab, default for approvers, sidebar badge), `apps/web/src/pages/PublicComplaintPage.tsx` (resident detail uses the same tracker/gallery; Confirm resolved / Not resolved; suspension banner), `apps/web/src/components/AppShell.tsx` ("View all" in bell menu), `apps/web/src/App.tsx` (route `notifications`), `apps/web/src/lib/format.ts` (status labels), `apps/web/src/lib/types.ts`

**Interfaces:**
- Produces:
  - `<StatusTracker status={ComplaintStatus} role={'resident' | 'admin' | 'staff'} autoCloseAt={string | null} />` — steps Submitted → Approved → Assigned → In progress → Completed → Closed, Declined as a terminal red state; renders the "what happens next" line per spec §4.
  - `<EvidenceGallery attachments={Attachment[]} />` — image lightbox, `<audio controls>`, `<video controls>`.
  - `<ComplaintActions complaint={ComplaintDetail} viewer={Viewer} />` — only currently allowed actions: Approve (category/priority), Decline (reason select, note, "Decline and suspend 1 week"), Start, Waiting on resident, Mark completed (note + photos, validates ≥10 chars or ≥1 photo), Reopen (admin, Closed).
  - `statusLabel(status: ComplaintStatus): string` in `format.ts`.

- [ ] **Step 1: Implement** the three components and rebuild `ComplaintDetailPage` to spec §10 layout (header, tracker, action bar, main column, side column, activity timeline; responsive and RTL-safe).
- [ ] **Step 2: Implement** approval queue tab and sidebar badge; resident detail updates; notifications page with unread/approvals/assignments filters.
- [ ] **Step 3: Verify** typecheck + lint; browser walkthrough: resident submits → admin sees in queue with playable voice/video → supervisor account cannot open it (404 page) → admin approves → supervisor and resident notifications appear, resident email logged in dev pickup folder → supervisor marks completed with photo → resident confirms → Closed. Repeat with decline + suspend and confirm the resident banner.
- [ ] **Step 4: Commit** `feat: redesigned complaint page, approval queue and notifications page`

### Task 12: Frontend — supervisor reports

**Files:**
- Create: `apps/web/src/components/SupervisorTable.tsx`
- Modify: `apps/web/src/pages/ReportsPage.tsx`, `apps/web/src/pages/DashboardPage.tsx`, `apps/web/src/lib/types.ts`

**Interfaces:**
- Consumes: `GET /api/reports/supervisors` (Task 8).
- Produces: `<SupervisorTable rows={SupervisorReportRow[]} compact?: boolean />`; rows link to `/app/complaints?assignee={id}` (add `assignee` filter to `ComplaintsPage` and `ListAsync` query param `assigneeId`).

- [ ] **Step 1: Implement** table with date range on Reports, compact top-5 card on Dashboard for admins.
- [ ] **Step 2: Verify** typecheck + lint; numbers match the API response for seeded data; PDF export contains the section.
- [ ] **Step 3: Commit** `feat: supervisor reports in dashboard and reports`

### Task 13: Local reset and end-to-end check

- [ ] **Step 1:** Stop the API. Copy `src/SukoonDesk.Api/sukoondesk.db` to `src/SukoonDesk.Api/sukoondesk.backup-<yyyyMMdd-HHmm>.db`.
- [ ] **Step 2:** Run `dotnet run --project src/SukoonDesk.Api -- reset-data --confirm` (local SQLite only). Expected: printed counts; platform admin can still sign in at `/admin`.
- [ ] **Step 3:** Create FECHS via `/sign-up` with slug `fechs`, approve as platform admin, add phases, blocks, a supervisor per block and categories.
- [ ] **Step 4:** Run `dotnet test` and the web typecheck/lint/build; repeat the Task 11 walkthrough on the fresh data.
- [ ] **Step 5:** Update `README.md` (single-society setting, reset command, new workflow); ensure `*.backup-*.db` is git-ignored; commit `docs: FECHS workflow and reset command`. Do not push or deploy.
