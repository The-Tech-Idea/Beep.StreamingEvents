# Phase 6: Production Hardening

**Status:** TODO | **Priority:** LOW | **Estimate:** 24-40 hours | **Duration:** 3-5 days

---

## Goal

Ensure the system is production-ready with proper monitoring, backup, recovery, performance, and security.

---

## 6.1 Backup & Restore

### Ensure File-Based Storage Compatibility
- Verify `StorageBackupService` works with `FileBasedStorageProvider`
- Verify `StorageRestoreService` can restore from file-based backups
- Test backup/restore round-trip with realistic data volumes

### Scheduled Backups
- Add cron-like scheduling for automatic backups
- Configure backup retention (keep last N backups)
- Store backup metadata (timestamp, size, topic count)

### Backup Verification
- After backup, verify integrity by reading back a sample
- Show verification status in backup history
- Alert on failed verification

### Point-in-Time Restore
- Allow selecting a specific backup timestamp
- Preview what will be restored before committing
- Support partial restore (specific topics only)

### UI: Backup/Restore Page
Already exists at `/storage/backup` — enhance with:
- Backup schedule configuration
- Backup history table with verification status
- Restore wizard with topic selection and timestamp
- Delete backup with confirmation

---

## 6.2 Monitoring & Alerting

### System Health Checks
Add health checks for:
- **Disk space** — warn at 80%, critical at 95%
- **Memory usage** — warn at 80%, critical at 95%
- **Connection pool** — warn at 80% capacity
- **File descriptor count** — warn at 80% of limit
- **Segment file count** — warn if exceeding configured max

### Configurable Alert Thresholds
- Add UI for setting alert thresholds per metric
- Store thresholds in configuration
- Support per-topic thresholds

### Alert Notification Channels
- **Webhook** — POST to configurable URL
- **Email** — SMTP-based notifications
- **In-app** — Bell icon in header (already exists, enhance)

### Alert History & Acknowledgment
- Store all alert firings with timestamp
- Allow acknowledging alerts
- Show alert frequency (how often each rule fires)

---

## 6.3 Performance

### Connection Pooling
- Configure `HttpClient` with `SocketsHttpHandler` and `PooledConnectionLifetime`
- Reuse HTTP connections across requests
- Set appropriate max connections per server

### Response Caching
- Cache frequently-read, rarely-changed data (cluster config, node info)
- Use `IMemoryCache` with configurable TTL
- Invalidate cache on write operations

### Table Virtualization
- Use MudBlazor `Virtualize` component for large tables
- Render only visible rows
- Support tables with 10,000+ rows without performance degradation

### Performance Metrics Endpoint
- Add `/api/metrics/performance` endpoint
- Return response times, throughput, error rates
- Expose for external monitoring (Prometheus, Grafana)

---

## 6.4 Security

### Authentication Enforcement
- Verify all API endpoints require authentication
- Add `[Authorize]` attribute to all endpoints
- Exception: health check and capability discovery endpoints

### Role-Based Access Control
- Define roles: Admin, Operator, Viewer
- Enforce RBAC on API endpoints
- Enforce RBAC on UI pages (hide unauthorized nav items)

### Audit Logging
- Log all admin operations (create, delete, config changes)
- Include: who, what, when, from where
- Store in file-based audit log (Phase 2)
- Make audit log immutable (append-only)

### API Key Rotation
- Add "Rotate Key" button in API Keys page
- Generate new key while old key remains valid for grace period
- Revoke old key after grace period expires
- Notify users of key rotation

---

## Deliverables

- [ ] Backup/restore works with file-based storage
- [ ] Scheduled backup configuration UI
- [ ] Backup verification with status display
- [ ] Point-in-time restore wizard
- [ ] System health checks (disk, memory, connections)
- [ ] Configurable alert thresholds UI
- [ ] Webhook and email alert notification channels
- [ ] Alert history with acknowledgment
- [ ] HTTP connection pooling configured
- [ ] Response caching for read-heavy endpoints
- [ ] Table virtualization for large datasets
- [ ] Performance metrics endpoint
- [ ] All API endpoints require authentication
- [ ] Role-based access control enforced
- [ ] Audit logging for all admin operations
- [ ] API key rotation workflow

---

## Dependencies

- Phase 2 (File-Based Storage) — backup/restore depends on it
- Phase 4 (Node Management) — health checks need node detail
- Phase 5 (UX Polish) — security UI needs polished UX patterns

---

## Testing Plan

1. Create backup → verify integrity → restore → verify data matches
2. Set disk threshold to 1% → trigger alert → verify notification
3. Configure webhook URL → trigger alert → verify POST received
4. Access API without auth token → verify 401 response
5. Create API key → rotate → verify old key expires after grace period
6. Load table with 10,000 rows → verify smooth scrolling (virtualization)
7. Run performance test → verify response times under 200ms for typical queries
8. Perform admin action → verify audit log entry created
9. Check audit log file → verify it is append-only (cannot delete entries)
