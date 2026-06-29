// ============================================================
// SiteService.API / Repositories / DeviationRepository.cs
// WITH CACHING — Updated
// ============================================================

using LifeTrack.Shared.Helpers;
using LifeTrack.Shared.Data;
using LifeTrack.Shared.Models;
using LifeTrack.SiteService.DTOs;
using LifeTrack.SiteService.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LifeTrack.SiteService.Repositories
{
    public class DeviationRepository : IDeviationRepository
    {
        private readonly LifeTrackDbContext _db;
        private readonly IMemoryCache _cache;
        private const string DEVIATION_CACHE_KEY = "deviations_{0}_{1}_{2}";
        private const string DEVIATION_ID_CACHE_KEY = "deviation_{0}";
        private const int CACHE_DURATION_MINUTES = 1;  // Short TTL

        public DeviationRepository(LifeTrackDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task<List<DeviationDto>> GetAllAsync(DeviationFilterDto filter)
        {
            // ✅ CREATE CACHE KEY FROM FILTER
            string cacheKey = string.Format(
                DEVIATION_CACHE_KEY,
                filter.SiteProtocolID?.ToString() ?? "null",
                filter.Severity ?? "null",
                filter.Status ?? "null"
            );

            // ✅ CHECK CACHE FIRST
            if (_cache.TryGetValue(cacheKey, out List<DeviationDto>? cachedDeviations))
                return cachedDeviations!;

            var query = _db.Deviations.AsQueryable();

            if (filter.SiteProtocolID.HasValue)
                query = query.Where(d => d.SiteProtocolID == filter.SiteProtocolID.Value);

            if (!string.IsNullOrEmpty(filter.Severity))
                query = query.Where(d => d.Severity == filter.Severity);

            if (!string.IsNullOrEmpty(filter.Status))
                query = query.Where(d => d.Status == filter.Status);

            var result = await query
                .OrderByDescending(d => d.DeviationID)
                .Select(d => new DeviationDto
                {
                    DeviationID = d.DeviationID,
                    SiteProtocolID = d.SiteProtocolID,
                    Description = d.Description,
                    Severity = d.Severity,
                    Status = d.Status,
                    DmEdited = d.DmEdited
                })
                .ToListAsync();

            // ✅ STORE IN CACHE
            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(CACHE_DURATION_MINUTES));

            return result;
        }

        public async Task<DeviationDto?> GetByIdAsync(long id)
        {
            string cacheKey = string.Format(DEVIATION_ID_CACHE_KEY, id);

            // ✅ CHECK CACHE FIRST
            if (_cache.TryGetValue(cacheKey, out DeviationDto? cachedDeviation))
                return cachedDeviation;

            var d = await _db.Deviations.FindAsync(id);
            if (d == null) return null;

            var dto = new DeviationDto
            {
                DeviationID = d.DeviationID,
                SiteProtocolID = d.SiteProtocolID,
                Description = d.Description,
                Severity = d.Severity,
                Status = d.Status
            };

            // ✅ STORE IN CACHE
            _cache.Set(cacheKey, dto, TimeSpan.FromMinutes(CACHE_DURATION_MINUTES));

            return dto;
        }

        public async Task<DeviationDto> CreateAsync(CreateDeviationRequest req)
        {
            var d = new Deviation
            {
                SiteProtocolID = req.SiteProtocolID,
                Description = req.Description,
                Severity = req.Severity,
                Status = "Open"
            };

            _db.Deviations.Add(d);
            await _db.SaveChangesAsync();

            // ✅ INVALIDATE CACHE
            InvalidateDeviationCache();

            // Notify all CTMs about the new deviation (fire-and-forget, non-critical)
            try
            {
                var ctmRoleId = await _db.Roles
                    .Where(r => r.RoleName == "ClinicalTrialManager")
                    .Select(r => r.RoleID)
                    .FirstOrDefaultAsync();
                if (ctmRoleId > 0)
                {
                    var ctmUserIds = await _db.Users
                        .Where(u => u.RoleID == ctmRoleId)
                        .Select(u => u.UserID)
                        .ToListAsync();
                    foreach (var uid in ctmUserIds)
                        _db.Notifications.Add(new Notification
                        {
                            UserID = uid,
                            Message = $"A new {d.Severity} deviation has been reported for SiteProtocol #{d.SiteProtocolID}.",
                            Category = "Alert",
                            Status = "Unread",
                            CreatedDate = IstHelper.Now
                        });
                    if (ctmUserIds.Count > 0)
                        await _db.SaveChangesAsync();
                }
            }
            catch { /* non-critical - do not fail deviation creation */ }

            return new DeviationDto
            {
                DeviationID = d.DeviationID,
                SiteProtocolID = d.SiteProtocolID,
                Description = d.Description,
                Severity = d.Severity,
                Status = d.Status,
                DmEdited = d.DmEdited
            };
        }

        // UpdateStatusAsync — matches interface: (long id, string status, string updaterRole)
        public async Task<bool> UpdateStatusAsync(long id, string status, string updaterRole = "")
        {
            var d = await _db.Deviations.FindAsync(id);
            if (d == null) return false;

            d.Status = status;
            await _db.SaveChangesAsync();
            InvalidateDeviationCache();
            return true;
        }

        // UpdateAsync — DM edits description/severity
        public async Task<bool> UpdateAsync(long id, UpdateDeviationRequest req)
        {
            var d = await _db.Deviations.FindAsync(id);
            if (d == null) return false;

            if (!string.IsNullOrWhiteSpace(req.Description))
                d.Description = req.Description;
            if (!string.IsNullOrWhiteSpace(req.Severity))
                d.Severity = req.Severity;

            d.DmEdited = true;  // Mark as DM-edited for badge display
            await _db.SaveChangesAsync();
            InvalidateDeviationCache();
            return true;
        }

        // DeleteAsync
        public async Task<bool> DeleteAsync(long id)
        {
            var d = await _db.Deviations.FindAsync(id);
            if (d == null) return false;

            _db.Deviations.Remove(d);
            await _db.SaveChangesAsync();
            InvalidateDeviationCache();
            return true;
        }

        private void InvalidateDeviationCache()
        {
            // IMemoryCache does not support wildcard removal.
            // Deviation cache key: deviations_{siteProtocolID}_{severity}_{status}
            // Remove all known filter combinations explicitly.
            var nullVal = "null";
            var severities = new[] { nullVal, "Minor", "Major", "Critical" };
            var statuses = new[] { nullVal, "Open", "Reported", "Under Review",
                                     "Resolved", "Accepted", "Rejected" };

            foreach (var sev in severities)
                foreach (var st in statuses)
                {
                    _cache.Remove(string.Format(DEVIATION_CACHE_KEY, nullVal, sev, st));
                }
        }
    }
}