# Phase 06: Rate Limiting

**Feature Area:** Quotas, Token Bucket, Tenant Tracking
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The rate limiting system provides per-tenant resource quota enforcement and token bucket rate limiting. It tracks usage across topics, storage, message throughput, and consumer groups.

### Key Components
- `QuotaEnforcementService` (per-tenant quota tracking and enforcement)
- `IStreamRateLimiter` / `TokenBucketRateLimiter` (token bucket algorithm)
- `TenantQuota` / `TenantUsage` / `TenantUsageTracker` (quota models)
- Enforcement modes: Soft (warn), Hard (reject), Report (monitor only)
- Sliding window message rate estimation

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review QuotaEnforcementService CRUD and checks | Done | - | - | Well-structured quota management |
| 2 | Wire quota checks into producer interceptor chain | TODO | Critical | Phase 01 | R3-P5-04 G-5: no runtime binding |
| 3 | Wire quota checks into topic creation path | TODO | Critical | Phase 01 | CheckTopicCreation enforcement |
| 4 | Wire quota checks into consumer group creation | TODO | High | Phase 01 | CheckConsumerGroupCreation enforcement |
| 5 | Implement token bucket rate limiter integration | TODO | High | - | IStreamRateLimiter in publish/consume paths |
| 6 | Add per-tenant rate limit configuration | TODO | Medium | - | Tenant-specific rate limits |
| 7 | Implement quota reset periods (daily/monthly) | TODO | Medium | - | Automatic quota reset on interval |
| 8 | Add quota usage alerting | TODO | Medium | Phase 10 | Webhook/email on soft limit breach |
| 9 | Add rate limiting metrics (throttled, rejected, allowed) | TODO | Low | Phase 07 | Instrument rate limiting decisions |
| 10 | Implement distributed rate limiting | TODO | High | Phase 09 | Cross-node rate limit coordination |
| 11 | Add integration tests for quota enforcement | TODO | High | Task 2, Task 3 | Soft/hard/report modes |
| 12 | Add integration tests for token bucket rate limiter | TODO | High | Task 5 | Burst handling, refill rate |
| 13 | Document rate limiting configuration guide | TODO | Low | - | Quota setup, enforcement modes |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| R3-P5-04 G-5 | Critical | No interceptor/pipeline calls CheckPublish or CheckTopicCreation at runtime | QuotaEnforcementService.cs:15 |

---

## Architecture Notes

- QuotaEnforcementService tracks per-tenant usage in ConcurrentDictionary
- TenantUsageTracker estimates messages per second using sliding window
- Enforcement modes: Soft (warn via OnSoftLimitBreached event), Hard (throw QuotaExceededException), Report (monitor only)
- Quota resources: topics, storage bytes, messages per second, consumer groups
- TokenBucketRateLimiter: classic token bucket with refill rate and burst capacity
- No distributed coordination: each node tracks its own usage

---

## Acceptance Criteria

- [ ] Quota checks active in producer publish path
- [ ] Quota checks active in topic creation path
- [ ] Quota checks active in consumer group creation path
- [ ] Token bucket rate limiter integrated in publish/consume paths
- [ ] Rate limiting metrics emitted through OpenTelemetry
- [ ] Integration tests for quota enforcement and rate limiting
- [ ] Rate limiting configuration guide published
