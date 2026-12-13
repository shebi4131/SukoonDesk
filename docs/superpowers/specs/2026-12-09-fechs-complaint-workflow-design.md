# FECHS rollout: complaint moderation, block routing and dashboard fixes

Date: 2026-12-09 · Branch: `shoaib-dev`

## Intent

SukoonDesk is multi-tenant, but the first real deployment is a single housing society, FECHS. For now the product should feel like FECHS's own complaint portal: residents land, register (with their block) and complain, without searching for a society or requesting a new one.

Complaints must be moderated by an administrator before any staff member acts on them. Abusive or policy-violating complaints are declined and the resident is suspended for a week. Approved complaints route automatically to the supervisor of the resident's block. Closing becomes two-step: the supervisor marks the work **Completed** with proof, then the resident confirms, or the system closes it 24 hours later.

## Goals

1. Single-society (FECHS) presentation without removing multi-tenant code.
2. Redesigned main loading screen ("Preparing your workspace…").
3. Admin moderation of every complaint before it is visible to anyone else on staff.
4. Rich evidence on complaints: up to 3 images, 1 voice note (≤60 s), 1 video (≤30 s).
5. Blocks as managed data, each with one supervisor; automatic assignment and notification by block.
6. Two-way closure with a 24-hour auto-close.
7. Notifications that reach only the right people, plus emails at key moments.
8. A cleaner single-complaint page and per-supervisor reporting.
9. Dashboard UI fixes: language switcher placement, click-outside to close menus.

## Non-goals

- Removing multi-tenancy or the platform admin.
- Server-side media duration checks (no ffmpeg).
- WhatsApp delivery (remains disabled).
- Content filtering or AI moderation; moderation is a human admin decision.

## Anti-goals (failure even if it "works")

- Any non-admin staff member (supervisor, manager) can see, open, or download text or media of a complaint that is not yet approved.
- A media file URL can be opened without signing in, or by someone not allowed to see its complaint.
- Complaints already in the database change meaning after the upgrade.
- The language button still covers form buttons.

## Approaches considered (chosen in bold)

| Decision | Options | Chosen and why |
|---|---|---|
| FECHS look | **Config setting pinning one tenant** vs. hard-coding "FECHS" in the frontend | Config setting: reversible, keeps multi-tenant code, branding from tenant settings. |
| Media limits | **Client enforces duration; server enforces counts, types and sizes** vs. ffmpeg duration probing on the server | Client duration: avoids a heavy Docker dependency. Server size caps make abuse bounded anyway. |
| 24 h auto-close | **Background service every 15 min plus a check when a complaint is opened** vs. background service only | Both: Render free plan sleeps, so the read-path check keeps state correct. |
| Blocks | **Managed list per phase/project with one supervisor each** vs. free-text block matched by rules | Managed list: typos cannot route complaints nowhere. |

## Design

### 1. Single-society mode (FECHS)

- New config `SingleSociety:Slug` (env `SingleSociety__Slug`, e.g. `fechs`). Empty means current multi-tenant behaviour.
- `GET /api/public/config` (or the existing public settings endpoint) returns `{ singleSocietySlug, name, logo, colors }` for that tenant.
- When set:
  - The society sign-up form stays reachable by direct URL (`/sign-up`) but is no longer linked anywhere, so the FECHS society can be created once and approved by the platform admin. ("Hide the button for now".)
  - The landing page uses the tenant's name and branding (title, hero copy, footer), not "SukoonDesk". The "Request access" (society signup) button is hidden.
  - The society finder is skipped: register, sign-in and public complaint pages use the pinned slug directly, and the "Society URL" field is hidden.
  - Residents are the primary audience: landing page leads with **Register complaint** and **Track my complaint**; "Staff sign in" becomes a secondary link.
- Platform admin keeps working at its dedicated route.

### 2. Loading screen redesign

Replace `LoadingScreen` with a branded, centred screen: society logo or mark with a soft pulse, the society name, an indeterminate progress bar, and the "Preparing your workspace…" line (translated). Respects `prefers-reduced-motion`. No layout jump when content appears.

### 3. Resident registration: block required

- The registration form's "Block" becomes a required **dropdown**, filtered by the selected phase/project, fed by the managed block list (§6).
- `PublicMember` gets `BlockId` (FK to `Block`), required for new registrations. The existing `Block` string stays for display and backward compatibility.
- Server validates that the block belongs to the tenant and to the chosen project.
- Migration: for existing members, match the free-text block to a block of the same project by case-insensitive code/name; unmatched members keep `BlockId = null` and are prompted to choose a block on their next complaint or profile visit (block required before submitting a complaint).

### 4. Complaint lifecycle

Enums are stored as integers. To keep existing data meaning the same, existing values are **reused with new display labels**, and one value is appended:

| Stored value | New label | Meaning |
|---|---|---|
| `Submitted` | Submitted, waiting for approval | Created; visible to the resident and admins only |
| `Approved` (new, appended) | Approved | Approved, but no supervisor for the block yet |
| `Assigned` | Assigned | Approved and assigned to the block's supervisor |
| `InProgress` | In progress | Supervisor working on it |
| `WaitingOnResident` | Waiting on resident | Unchanged |
| `Resolved` | **Completed** | Supervisor finished the work; needs a note or photo |
| `Closed` | Closed | Resident confirmed, or auto-closed after 24 h |
| `Reopened` | Reopened | Resident says it isn't fixed; goes back to the supervisor |
| `Rejected` | **Declined** | Admin declined at moderation |
| `Acknowledged`, `Cancelled` | Unchanged | Not used in the new flow; kept for old data |

Allowed transitions (server-enforced):

- Submitted → Assigned (approve; block has supervisor) | Approved (approve; no supervisor) | Rejected (decline). **Admin only** (new permission `complaints.approve`, seeded to the Society Administrator role only).
- Approved → Assigned (assign).
- Assigned → InProgress | WaitingOnResident | Resolved.
- InProgress → WaitingOnResident | Resolved.
- WaitingOnResident → InProgress | Resolved.
- Resolved (Completed) → Closed (resident confirms, or auto after 24 h) | Reopened (resident says not fixed).
- Reopened → Assigned (back to the same supervisor automatically) | InProgress | Resolved.
- Closed → none for residents (closure is final). Admins may still reopen.

**Completed requires proof:** the move to `Resolved` needs either a note of at least 10 characters or at least one image attached in the same action. The note and image are stored as a public (non-internal) comment with attachments, so the resident sees them.

**Next-stage guidance:** every complaint shows a step tracker (Submitted → Approved → Assigned → In progress → Completed → Closed) with the current step highlighted and a one-line "what happens next" message for the viewer's role (e.g., resident on Completed: "Confirm the issue is fixed, or it will close automatically on <date time>").

**Auto-close:** a hosted `BackgroundService` runs every 15 minutes and closes complaints that have been `Resolved` for ≥24 h (`ResolvedAt + 24h <= now`), writing a status event "Automatically closed 24 hours after completion" and notifying the resident and supervisor. The same check runs when a complaint is opened through either API. Duration is a tenant setting `complaints.autoCloseHours` (default 24).

### 5. Moderation, decline and suspension

- **Visibility before approval:** while status is `Submitted` or `Rejected`, a complaint (list, detail, comments, attachments, dashboard counts) is visible only to its resident and to members with `complaints.approve`. The dashboard and queue filters for other roles exclude these statuses entirely.
- **Approval queue:** admins get an "Awaiting approval" tab, the default view for admins, with a count badge in the sidebar. The approval screen shows the full text, images, the playable voice note and the playable video, plus the complaint policy for reference.
- **Approve:** the admin may adjust category and priority. On approve: routing (§6) runs, then the status event, notifications and email (§7). SLA `DueAt` is reset from the approval time.
- **Decline:** the admin must pick a reason (policy violation, abusive language, duplicate, not a society matter, insufficient detail, other) and may add a note. Two decline options:
  - **Decline**: complaint is declined; the resident is notified with the reason.
  - **Decline and suspend 1 week**: also sets the resident's membership to `Suspended` with new `SuspendedUntil = now + 7 days` and `SuspensionReason`.
- **Suspension effects:** a suspended resident can sign in and view their history, but cannot create complaints or comments; the UI shows a banner with the end date and reason. The background service reactivates memberships when `SuspendedUntil` passes and notifies the resident. Admins can lift a suspension early from People.
- **File access:** `/api/files/{id}` stops being anonymous. It requires a signed-in user (staff or resident session) who is allowed to see the complaint under the rules above. Media is served with `Content-Disposition: inline` and supports HTTP range requests so audio and video can seek.

### 6. Blocks & routing (replaces "Categories & routing")

- New entity `Block { Id, TenantId, ProjectId, Name, Code, SupervisorMembershipId?, IsActive, SortOrder }`, unique `(TenantId, ProjectId, Code)`.
- The sidebar page "Categories & routing" becomes **"Blocks & routing"** with two tabs:
  - **Blocks:** CRUD for blocks per phase/project, each with a supervisor picker (members whose role `CanReceiveAssignments`). One supervisor per block; one supervisor may cover several blocks. Shows open-complaint count per block.
  - **Categories:** the existing category CRUD (name, colour, SLA hours, default priority, active). Categories no longer route.
- Existing `AssignmentRule` routing is turned off: rules are no longer evaluated, and the routing-rules UI is removed. The table stays for now (no destructive migration).
- **Auto-assign on approval:** the complaint's block (from the resident's `BlockId`, copied to new `Complaint.BlockId` at creation) decides the supervisor. If the block has an active supervisor → `Assigned` and the supervisor is notified (in-app and email). Otherwise → `Approved`, and admins are notified "No supervisor for Block X".
- Changing a block's supervisor does not move existing complaints, but the admin can reassign manually.

### 7. Notifications and email

The rule: **a notification is sent only to people who may see the complaint at that moment.** Matrix:

| Event | Resident | Admins (`complaints.approve`) | Assigned supervisor | Email |
|---|---|---|---|---|
| Submitted | "Received, awaiting approval" | "New complaint awaiting approval" | — | Resident (receipt) |
| Approved and assigned | Detailed approval (below) | — | "New complaint assigned" | Resident and supervisor |
| Approved, no supervisor | Detailed approval | "No supervisor for block" | — | Resident |
| Declined | Reason (+ suspension end if any) | — | — | Resident |
| Status → InProgress / WaitingOnResident | Status update | — | — | Resident |
| Completed | "Please confirm" + auto-close time | "Completed" | — | Resident |
| Reopened by resident | — | "Reopened" | "Reopened" | Supervisor |
| Closed (confirm or auto) | "Closed" | "Closed" | "Closed" | Resident |
| Public comment by staff | Reply | — | — | — |
| Comment by resident | — | — | Reply | — |
| Suspension lifted | "Account active again" | — | — | Resident |

Internal comments never notify residents. The admin notification feed shows every admin-relevant event above, with the type icon, complaint number and link. The bell dropdown gains a "View all" link to a full notifications page with filters (unread, approvals, assignments).

**Detailed approval message** (in-app and email): complaint number and title, category, block and phase, assigned supervisor name and phone (if set), approved date and time (Asia/Karachi), current status, target resolution date (`DueAt`), and a link to track it.

**Audit:** every existing `AddNotification`/`NotifyAsync` call site is checked against this matrix and fixed. Role-agnostic broadcasts are removed.

### 8. Complaint media

- Residents' complaint form gets three evidence controls:
  - **Images:** up to 3, existing image validation (type, size, signature).
  - **Voice note:** record in the browser with `MediaRecorder` (start, stop, playback, re-record, delete). The recording stops automatically at 60 s with a visible countdown. Uploaded as `audio/webm` (or `audio/mp4` on Safari).
  - **Video:** pick or record one video. Duration is read in the browser through a hidden `<video>` element; anything over 30 s is rejected before upload.
- Server limits per complaint (counts across the complaint's own attachments, not comment attachments): 3 images, 1 audio, 1 video. Allowed types: `image/jpeg|png|webp`, `audio/webm|ogg|mp4|mpeg`, `video/mp4|webm|quicktime`. Size caps: images use existing cap, audio 3 MB, video 25 MB. Signature checks for each type.
- Media can be added only while the complaint is `Submitted` (before approval), so the admin moderates everything. Supervisor proof photos are attached via the Completed action.

### 9. Complaint policy

- A clear bullet list shown on the complaint form above submit, with a required "I have read and agree to the complaint policy" checkbox (stored as `Complaint.PolicyAcceptedAt`). Also shown on a public `/complaint-policy` page and on the admin approval screen.
- Stored as tenant setting `complaints.policy` (one rule per line), editable in Settings; default text:
  - Complaints must relate to services, maintenance or facilities of the society.
  - Be respectful. Abusive, threatening, obscene or hateful language, images, audio or video are not allowed.
  - Do not name, shame or share personal information or images of other residents or staff.
  - Submit one issue per complaint, and do not submit duplicates of an open complaint.
  - Give accurate details; false or misleading complaints are not allowed.
  - Evidence: up to 3 photos, one voice note up to 1 minute, and one video up to 30 seconds.
  - Every complaint is reviewed by the society administration before it is assigned.
  - Complaints that break these rules will be declined, and the account may be suspended for 7 days.
  - After work is marked Completed, confirm within 24 hours or the complaint closes automatically.
- Both English and Urdu (Urdu defaults in the i18n dictionary; the setting overrides English only).

### 10. Single complaint page redesign

Layout (desktop: two columns; mobile: one):

- **Header:** number, title, status pill, priority, category chip, block and phase, created date.
- **Step tracker** with the next-step message (§4).
- **Role action bar:** only the actions the viewer can take now (Approve / Decline for admins on Submitted; Start / Waiting on resident / Mark completed for the supervisor; Confirm resolved / Not resolved for the resident on Completed).
- **Main column:** description; evidence gallery (image lightbox, audio player, video player); conversation thread with public and internal (staff-only, visually distinct) comments.
- **Side column:** people (resident, supervisor), dates (submitted, approved, due, completed, closed, auto-close countdown), feedback rating once closed.
- **Activity timeline:** the status history with who, when and the note.

Same visual language as the rest of the app (existing tokens), translated strings, and RTL-safe.

### 11. Supervisor reports

On **Reports** (and a compact card on the admin **Dashboard**), a per-supervisor table with a date-range filter:

- Assigned (in range), Open now, In progress, Completed, Closed, Reopened count, Overdue (past `DueAt` and not Completed/Closed)
- Average time to start (Assigned → first InProgress), average time to complete (Assigned → Resolved), average time to close
- Completion rate, and average resident rating
- Blocks covered

Times come from `ComplaintStatusEvent`. The table rows link to the complaint queue filtered by supervisor. Included in the existing PDF export.

### 12. Dashboard UI fixes

- **Language switcher:** moved from the fixed bottom-right floating button into the top header next to the notification bell (a compact flag + code button opening the same menu, positioned below). On public pages without the app header it goes into the page's nav bar. No fixed-position overlay remains.
- **Click outside closes menus:** the profile menu, notification menu and language menu close on a click or tap outside, on `Escape`, and on route change. Implemented once as a shared hook.

## Data changes (one EF migration, Postgres + SQLite)

- `Block` table.
- `PublicMember.BlockId` (nullable FK), `Complaint.BlockId` (nullable FK), `Complaint.ApprovedAt`, `Complaint.ApprovedByMembershipId`, `Complaint.DeclineReason`, `Complaint.PolicyAcceptedAt`.
- `TenantMembership.SuspendedUntil`, `TenantMembership.SuspensionReason`.
- `ComplaintStatus.Approved` appended (value 10).
- Permission `complaints.approve`, seeded to Society Administrator.
- Settings `complaints.policy`, `complaints.autoCloseHours`.
- **Fresh start, no backfill.** All existing data is wiped except the platform (super) admin, so there is no legacy complaint, member or block data to migrate (see "Data reset"). Old status values still keep their stored numbers.
- Data step (only relevant if data exists): no blocks are auto-created. The admin creates blocks; members are then linked by matching their free-text block to a block of the same project (case-insensitive code or name). Members with no match or no `ProjectId` stay `BlockId = null`, and the Blocks page lists them as "Residents without a block" for the admin to fix *(builder's call)*.

## Decisions settled after review (builder's calls, open to correction)

- **Staff-created complaints** (`POST /api/complaints`) skip moderation: they start as approved, the staff member picks the block, and block routing runs at creation.
- **Who moves a complaint forward:** the assigned supervisor, or anyone with `complaints.update_status` who can see the complaint (e.g. Manager). Reopening a Closed complaint needs `complaints.approve`.
- **Suspension:** only the timed one-week suspension (`SuspendedUntil` set) gives read-only access. Manual open-ended suspension from People keeps blocking sign-in as today. Suspension applies to the resident membership only.
- **Overdue:** `Approved` and every active status count toward SLA from `ApprovedAt`. `Resolved` (Completed), `Closed`, `Rejected` and `Cancelled` are not overdue.

## Data reset

User decision: remove all existing data except the platform (super) admin.

- A one-off command, `dotnet run --project src/SukoonDesk.Api -- reset-data --confirm`, deletes every tenant, membership, resident, role mapping, complaint (with comments, attachments, history, feedback), notification, block, category, rule and tenant setting, plus uploaded files. It keeps users flagged `IsPlatformAdmin`, their own administration tenant and membership, the permission catalogue, global settings and Data Protection keys.
- Run on the **local** database only, after copying `sukoondesk.db` to a timestamped backup.
- **Production is not touched and nothing is deployed** until the user says so. The same command is available for production at go-live, run only on the user's explicit instruction.
- After reset: create FECHS through `/sign-up`, approve it as platform admin, set `SingleSociety__Slug`, then add phases, blocks, supervisors and categories.

## Constraints

- .NET 10 minimal API, EF Core 10, SQLite locally, Postgres in production, migrations applied on startup.
- React 19 + TypeScript + Vite; existing design tokens; English and Urdu (RTL).
- Render free plan (sleeps when idle); R2 storage in production, local disk in development.
- CSRF and rate limits stay on all new mutating endpoints.
- No automated tests exist yet: new server logic (transitions, visibility, media limits, auto-close) gets tests in a new xUnit test project.

## Left to the builder

- Exact visual styling of the loading screen, complaint page and reports within the existing design language.
- Endpoint shapes and names, DTOs, and component splits.
- Whether the moderation screen is a tab of the complaint queue or its own page.
- Background-service interval details and logging.
- Default supervisor phone visibility (show if present on the member's profile).
