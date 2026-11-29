-- Booth app schema: SQLite, one file per install (%ProgramData%\Booth\booth.db).
-- Run at startup on every connection:  PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL;
-- IDs are UUID v4 strings made in the app. Times are UTC ISO-8601 text
-- ('2026-11-29T18:04:05.123Z'), shown in local time. Sizes are in inches at a stated dpi.
-- No users table: one operator, guarded by a PIN (app_settings). No money is stored.

create table app_settings (
  id              integer primary key check (id = 1),          -- singleton row
  pin_hash        text,                                        -- PBKDF2 hash; null = PIN not set yet
  pin_salt        text,
  camera_kind     text not null default 'webcam'
                    check (camera_kind in ('canon','webcam')),
  camera_id       text,                                        -- serial or webcam device path
  printer_name    text,                                        -- Windows printer name
  data_root       text not null,                               -- where event folders live
  updated_at      text not null
) strict;

create table events (
  id              text primary key,
  name            text not null check (length(name) between 1 and 200),  -- any characters
  folder_name     text not null unique,                        -- filesystem-safe slug, set once
  is_active       integer not null default 0 check (is_active in (0,1)),
  created_at      text not null,
  updated_at      text not null
) strict;
-- Only one event can be running on the booth at a time.
create unique index events_one_active on events (is_active) where is_active = 1;
create index events_created on events (created_at);

create table event_settings (                                  -- 1-1 with events
  event_id            text primary key references events(id) on delete cascade,
  countdown_first_s   integer not null default 5 check (countdown_first_s between 0 and 30),
  countdown_next_s    integer not null default 3 check (countdown_next_s between 0 and 30),
  review_s            integer not null default 2 check (review_s between 0 and 15),
  retakes_per_session integer not null default 1 check (retakes_per_session between 0 and 4),
  mirror_live_view    integer not null default 1 check (mirror_live_view in (0,1)),
  mirror_saved_photo  integer not null default 0 check (mirror_saved_photo in (0,1)),
  auto_print          integer not null default 1 check (auto_print in (0,1)),
  auto_print_copies   integer not null default 1 check (auto_print_copies between 1 and 10),
  guest_max_copies    integer not null default 2 check (guest_max_copies between 0 and 10),
  idle_timeout_s      integer not null default 45 check (idle_timeout_s between 10 and 600),
  end_screen_s        integer not null default 20 check (end_screen_s between 5 and 300),
  theme_json          text not null default '{}' check (json_valid(theme_json)),  -- screen editor
  updated_at          text not null
) strict;

create table layouts (
  id                text primary key,
  event_id          text not null references events(id) on delete cascade,
  name              text not null,
  width_in          real not null check (width_in between 2 and 10),
  height_in         real not null check (height_in between 2 and 10),
  dpi               integer not null default 300 check (dpi in (300, 600)),
  cut_mode          text not null default 'none'
                      check (cut_mode in ('none','strip_2x6')),   -- strip_2x6: two strips on 4x6 media
  background_color  text not null default '#FFFFFF' check (background_color glob '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]'),
  overlay_path      text,                                      -- PNG with transparent holes, inside the event folder
  sort_order        integer not null default 0,
  is_enabled        integer not null default 1 check (is_enabled in (0,1)),
  created_at        text not null,
  updated_at        text not null,
  check (cut_mode = 'none' or (width_in = 4 and height_in = 6) or (width_in = 6 and height_in = 4))
) strict;
create index layouts_event on layouts (event_id, sort_order);

create table placeholders (
  id            text primary key,
  layout_id     text not null references layouts(id) on delete cascade,
  slot          integer not null check (slot between 1 and 4),  -- shot number; max 4 per layout
  x_in          real not null,
  y_in          real not null,
  width_in      real not null check (width_in > 0),
  height_in     real not null check (height_in > 0),
  rotation_deg  real not null default 0 check (rotation_deg > -360 and rotation_deg < 360),
  z_index       integer not null default 0,
  unique (layout_id, slot)
) strict;
-- With cut_mode = strip_2x6 the editor draws one 2x6 strip and the compositor
-- duplicates it, so slots stay 1-4 per strip.

create table sessions (
  id            text primary key,
  event_id      text not null references events(id) on delete restrict,  -- never lose guest photos by deleting an event row by accident
  layout_id     text references layouts(id) on delete set null,
  status        text not null default 'capturing'
                  check (status in ('capturing','composing','ready','abandoned','failed')),
  shots_needed  integer not null check (shots_needed between 1 and 4),
  retakes_used  integer not null default 0 check (retakes_used >= 0),
  composite_path text,                                         -- set when status = ready
  started_at    text not null,
  finished_at   text,
  error         text,
  check (status <> 'ready' or composite_path is not null)
) strict;
create index sessions_event_started on sessions (event_id, started_at desc);
-- Only one session can be in progress on the booth at a time.
create unique index sessions_one_live on sessions ((1)) where status in ('capturing','composing');

create table photos (
  id            text primary key,
  session_id    text not null references sessions(id) on delete cascade,
  slot          integer not null check (slot between 1 and 4),
  take          integer not null default 1 check (take >= 1),  -- 2+ = a retake; old takes are kept on disk
  is_current    integer not null default 1 check (is_current in (0,1)),
  original_path text not null,
  width_px      integer not null,
  height_px     integer not null,
  captured_at   text not null,
  unique (session_id, slot, take)
) strict;
-- Exactly one current take per slot.
create unique index photos_current on photos (session_id, slot) where is_current = 1;

create table print_jobs (
  id            text primary key,
  session_id    text not null references sessions(id) on delete cascade,
  reason        text not null check (reason in ('auto','guest','reprint')),
  copies        integer not null check (copies between 1 and 10),
  printer_name  text not null,
  status        text not null default 'queued'
                  check (status in ('queued','spooled','done','error','cancelled')),
  windows_job_id integer,
  error         text,
  created_at    text not null,
  updated_at    text not null
) strict;
create index print_jobs_session on print_jobs (session_id);
create index print_jobs_status on print_jobs (status, created_at);
-- A session is auto-printed at most once, even if the end screen fires twice.
create unique index print_jobs_one_auto on print_jobs (session_id) where reason = 'auto';
