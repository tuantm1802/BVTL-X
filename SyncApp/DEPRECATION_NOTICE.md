# DEPRECATION NOTICE — SyncApp Scheduler

**Status:** DEPRECATED as of DAS-08

## Summary

The `SyncApp` (SyncBVTL.Push) Quartz.NET scheduler is no longer the active scheduler host.
**WebApp (IIS)** is now the sole authorized scheduler host for all auto-sync jobs.

## Why

- Running both `SyncApp` and `WebApp` schedulers simultaneously causes duplicate sync runs.
- DAS-08 introduced `sp_getapplock` per `Api_Code` and `GlobalAutoSyncEnabled` DB flag in `WebApp`.
- `SyncApp` lacks these governance controls and is not safe to run in parallel with `WebApp`.

## Opt-in Key (Emergency Use Only)

The `SyncApp` scheduler is **fail-closed by default** — it will NOT start unless you explicitly set:

```xml
<!-- SyncApp/appSettings.config -->
<add key="SyncApp.SchedulerEnabled" value="true" />
```

> **WARNING:** Only enable this if `WebApp` IIS is completely unavailable. Running both simultaneously
> will cause duplicate API calls and log pollution.

## Project Retained

The `SyncApp` project is kept in the solution for:
- Historical reference
- Code comparison with the WebApp scheduler implementation
- Emergency fallback (opt-in only)

Do **not** delete this project from the solution.
