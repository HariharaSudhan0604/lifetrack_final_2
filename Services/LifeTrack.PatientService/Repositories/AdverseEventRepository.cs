// ============================================================
// PatientService.API / Repositories / AdverseEventRepository.cs
// WITH CACHING — Updated
// ============================================================

using LifeTrack.Shared.Helpers;
using LifeTrack.PatientService.DTOs;
using LifeTrack.PatientService.Repositories.Interfaces;
using LifeTrack.Shared.Data;
using LifeTrack.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LifeTrack.PatientService.Repositories
{
    public class AdverseEventRepository : IAdverseEventRepository
    {
        private readonly LifeTrackDbContext _db;
        private readonly IMemoryCache _cache;
        private const string ADVERSE_EVENT_CACHE_KEY = "adverse_events_{0}_{1}_{2}_{3}";
        private const int CACHE_DURATION_MINUTES = 1;  // Short TTL

        public AdverseEventRepository(LifeTrackDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task<List<AdverseEventDto>> GetAllAsync(AdverseEventFilterDto filter)
        {
            // ✅ CREATE CACHE KEY FROM FILTER
            string cacheKey = string.Format(
                ADVERSE_EVENT_CACHE_KEY,
                filter.PatientID?.ToString() ?? "null",
                filter.ProtocolID?.ToString() ?? "null",
                filter.Severity ?? "null",
                filter.Status ?? "null"
            );

            // ✅ CHECK CACHE FIRST
            if (_cache.TryGetValue(cacheKey, out List<AdverseEventDto>? cachedAEs))
                return cachedAEs!;

            var query = _db.AdverseEvents
                           .Include(ae => ae.Patient)
                           .AsQueryable();

            if (filter.PatientID.HasValue)
                query = query.Where(ae => ae.PatientID == filter.PatientID.Value);

            if (filter.ProtocolID.HasValue)
                query = query.Where(ae => ae.ProtocolID == filter.ProtocolID.Value);

            if (!string.IsNullOrEmpty(filter.Severity))
                query = query.Where(ae => ae.Severity == filter.Severity);

            if (!string.IsNullOrEmpty(filter.Status))
                query = query.Where(ae => ae.Status == filter.Status);

            var result = await query
                .OrderByDescending(ae => ae.ReportedDate)
                .Select(ae => new AdverseEventDto
                {
                    EventID = ae.EventID,
                    PatientID = ae.PatientID,
                    PatientName = ae.Patient != null ? ae.Patient.Name : "",
                    ProtocolID = ae.ProtocolID,
                    Description = ae.Description,
                    Severity = ae.Severity,
                    Status = ae.Status,
                    ReportedDate = ae.ReportedDate,
                    DmEdited = ae.DmEdited
                })
                .ToListAsync();

            // ✅ STORE IN CACHE
            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(CACHE_DURATION_MINUTES));

            return result;
        }

        public async Task<AdverseEventDto> CreateAsync(CreateAdverseEventRequest req)
        {
            var ae = new AdverseEvent
            {
                PatientID = req.PatientID,
                ProtocolID = req.ProtocolID,
                Description = req.Description,
                Severity = req.Severity,
                Status = "Open",
                ReportedDate = IstHelper.Now
            };

            _db.AdverseEvents.Add(ae);
            await _db.SaveChangesAsync();

            // ✅ INVALIDATE CACHE
            InvalidateAdverseEventCache();

            return new AdverseEventDto
            {
                EventID = ae.EventID,
                PatientID = ae.PatientID,
                ProtocolID = ae.ProtocolID,
                Description = ae.Description,
                Severity = ae.Severity,
                Status = ae.Status,
                ReportedDate = ae.ReportedDate,
                DmEdited = ae.DmEdited
            };
        }

        public async Task<bool> UpdateStatusAsync(long id, string status, string updaterRole = "")
        {
            var ae = await _db.AdverseEvents.FindAsync(id);
            if (ae == null) return false;

            ae.Status = status;
            await _db.SaveChangesAsync();
            InvalidateAdverseEventCache();
            return true;
        }

        // UpdateAsync — DM edits description/severity and sets DmEdited flag
        public async Task<bool> UpdateAsync(long id, UpdateAdverseEventRequest req)
        {
            var ae = await _db.AdverseEvents.FindAsync(id);
            if (ae == null) return false;

            if (!string.IsNullOrWhiteSpace(req.Description))
                ae.Description = req.Description;
            if (!string.IsNullOrWhiteSpace(req.Severity))
                ae.Severity = req.Severity;

            ae.DmEdited = true;  // Mark as DM-edited for badge display
            await _db.SaveChangesAsync();
            InvalidateAdverseEventCache();
            return true;
        }

        // DeleteAsync — kept to satisfy interface
        public async Task<bool> DeleteAsync(long id)
        {
            var ae = await _db.AdverseEvents.FindAsync(id);
            if (ae == null) return false;
            _db.AdverseEvents.Remove(ae);
            await _db.SaveChangesAsync();
            InvalidateAdverseEventCache();
            return true;
        }

        private void InvalidateAdverseEventCache()
        {
            // IMemoryCache does not support wildcard removal.
            // AE cache key: adverse_events_{patientID}_{protocolID}_{severity}_{status}
            // Remove all known filter combinations explicitly.
            var nullVal = "null";
            var severities = new[] { nullVal, "Mild", "Moderate", "Severe", "Critical" };
            var statuses = new[] { nullVal, "Open", "Reported", "Under Review",
                                     "Escalated", "Resolved", "Accepted", "Rejected" };

            // Remove keys with no patient/protocol filter (most common — frontend loads all)
            foreach (var sev in severities)
                foreach (var st in statuses)
                {
                    _cache.Remove(string.Format(ADVERSE_EVENT_CACHE_KEY, nullVal, nullVal, sev, st));
                }

            // Also remove single-patient and single-protocol keys if any were cached
            // by iterating recently-seen IDs is not practical; instead use a short TTL
            // so stale cache expires quickly (see CACHE_DURATION_MINUTES = 1 below)
        }
    }
}