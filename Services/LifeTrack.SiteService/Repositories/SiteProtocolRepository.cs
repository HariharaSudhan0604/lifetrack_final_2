// ============================================================
// SiteService.API / Repositories / SiteProtocolRepository.cs
// WITH CACHING 
// ============================================================

using LifeTrack.Shared.Data;
using LifeTrack.Shared.Models;
using LifeTrack.SiteService.DTOs;
using LifeTrack.SiteService.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LifeTrack.SiteService.Repositories
{
    public class SiteProtocolRepository : ISiteProtocolRepository
    {
        private readonly LifeTrackDbContext _db;
        private readonly IMemoryCache _cache;
        private const string SITE_PROTOCOL_CACHE_KEY = "site_protocols_{0}_{1}_{2}_{3}";
        private const string SITE_PROTOCOL_ID_CACHE_KEY = "site_protocol_{0}";
        private const string CACHE_GEN_KEY = "site_protocols_gen";
        private const int CACHE_DURATION_MINUTES = 15;

        // ── Sync SiteProtocol statuses ───────────────────────────
        // When a Protocol becomes Completed or Archived, all its
        // SiteProtocols should reflect that status too.
        private async Task SyncSiteProtocolStatusesAsync()
        {
            // Map: Protocol status → SiteProtocol status
            // Ongoing/Upcoming → keep Active (no change needed)
            // Completed → Completed
            // Archived  → Archived
            var toSync = await _db.SiteProtocols
                .Include(sp => sp.Protocol)
                .Where(sp => sp.Protocol != null
                    && (
                        (sp.Protocol.Status == "Completed" && sp.Status != "Completed") ||
                        (sp.Protocol.Status == "Archived" && sp.Status != "Archived")
                    ))
                .ToListAsync();

            if (toSync.Count > 0)
            {
                foreach (var sp in toSync)
                    sp.Status = sp.Protocol!.Status; // Completed or Archived

                await _db.SaveChangesAsync();
                InvalidateSiteProtocolCache();
            }
        }

        // Get the current cache generation number — incremented on every write
        private int GetCacheGen()
            => _cache.TryGetValue(CACHE_GEN_KEY, out int gen) ? gen : 0;

        private string ListKey(string site, string proto, string inv, string status)
            => $"{SITE_PROTOCOL_CACHE_KEY.Replace("{0}", site).Replace("{1}", proto).Replace("{2}", inv).Replace("{3}", status)}__gen{GetCacheGen()}";

        public SiteProtocolRepository(LifeTrackDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task<List<SiteProtocolDto>> GetAllAsync(SiteProtocolFilterDto filter)
        {
            // Sync SiteProtocol statuses to match parent protocol status
            await SyncSiteProtocolStatusesAsync();

            // ✅ CREATE CACHE KEY FROM FILTER
            string cacheKey = ListKey(
                filter.SiteID?.ToString() ?? "null",
                filter.ProtocolID?.ToString() ?? "null",
                filter.InvestigatorID?.ToString() ?? "null",
                filter.Status ?? "null"
            );

            if (_cache.TryGetValue(cacheKey, out List<SiteProtocolDto>? cachedSPs))
                return cachedSPs!;

            var query = _db.SiteProtocols
                .Include(sp => sp.Site)
                .Include(sp => sp.Protocol)
                .Include(sp => sp.Investigator)
                .AsQueryable();

            if (filter.SiteID.HasValue)
                query = query.Where(sp => sp.SiteID == filter.SiteID.Value);

            if (filter.ProtocolID.HasValue)
                query = query.Where(sp => sp.ProtocolID == filter.ProtocolID.Value);

            if (filter.InvestigatorID.HasValue)
                query = query.Where(sp => sp.InvestigatorID == filter.InvestigatorID.Value);

            if (!string.IsNullOrEmpty(filter.Status))
                query = query.Where(sp => sp.Status == filter.Status);

            var result = await query
                .OrderByDescending(sp => sp.SiteProtocolID)
                .Select(sp => new SiteProtocolDto
                {
                    SiteProtocolID = sp.SiteProtocolID,
                    SiteID = sp.SiteID,
                    SiteName = sp.Site != null ? sp.Site.Name : "",
                    SiteLocation = sp.Site != null ? sp.Site.Location : "",
                    ProtocolID = sp.ProtocolID,
                    ProtocolTitle = sp.Protocol != null ? sp.Protocol.Title : "",
                    InvestigatorID = sp.InvestigatorID,
                    InvestigatorName = sp.Investigator != null ? sp.Investigator.Name : "",
                    InvestigatorEmail = sp.Investigator != null ? sp.Investigator.Email : "",
                    InvestigatorContact = sp.Investigator != null ? sp.Investigator.Phone : "",
                    Status = sp.Status,
                    ProtocolStatus = sp.Protocol != null ? sp.Protocol.Status : "",
                    StartDate = sp.Protocol != null ? sp.Protocol.StartDate : (DateTime?)null,
                    EndDate = sp.Protocol != null ? sp.Protocol.EndDate : (DateTime?)null,
                    InitiationDate = sp.InitiationDate == DateTime.MinValue ? null : sp.InitiationDate
                })
                .ToListAsync();

            // ✅ STORE IN CACHE
            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(CACHE_DURATION_MINUTES));

            return result;
        }

        public async Task<SiteProtocolDto?> GetByIdAsync(long id)
        {
            string cacheKey = string.Format(SITE_PROTOCOL_ID_CACHE_KEY, id);

            // ✅ CHECK CACHE FIRST
            if (_cache.TryGetValue(cacheKey, out SiteProtocolDto? cachedSP))
                return cachedSP;

            var sp = await _db.SiteProtocols
                .Include(x => x.Site)
                .Include(x => x.Protocol)
                .Include(x => x.Investigator)
                .FirstOrDefaultAsync(x => x.SiteProtocolID == id);

            if (sp == null) return null;

            var dto = new SiteProtocolDto
            {
                SiteProtocolID = sp.SiteProtocolID,
                SiteID = sp.SiteID,
                SiteName = sp.Site?.Name ?? "",
                SiteLocation = sp.Site?.Location ?? "",
                ProtocolID = sp.ProtocolID,
                ProtocolTitle = sp.Protocol?.Title ?? "",
                InvestigatorID = sp.InvestigatorID,
                InvestigatorName = sp.Investigator?.Name ?? "",
                InvestigatorEmail = sp.Investigator?.Email ?? "",
                InvestigatorContact = sp.Investigator?.Phone ?? "",
                Status = sp.Status,
                ProtocolStatus = sp.Protocol?.Status ?? "",
                StartDate = sp.Protocol?.StartDate,
                EndDate = sp.Protocol?.EndDate,
                InitiationDate = sp.InitiationDate
            };

            // ✅ STORE IN CACHE
            _cache.Set(cacheKey, dto, TimeSpan.FromMinutes(CACHE_DURATION_MINUTES));

            return dto;
        }

        public async Task<SiteProtocolDto> CreateAsync(CreateSiteProtocolRequest req)
        {
            var site = await _db.Sites.FindAsync(req.SiteID);
            if (site == null)
                throw new InvalidOperationException("Site not found.");
            if (site.Status == "Inactive")
                throw new InvalidOperationException(
                    $"Cannot assign a protocol to '{site.Name}' because it is Inactive. Activate the site first.");

            var protocol = await _db.Protocols.FindAsync(req.ProtocolID);
            if (protocol == null)
                throw new InvalidOperationException("Protocol not found.");
            if (protocol.Status == "Archived")
                throw new InvalidOperationException(
                    $"Cannot assign a site to '{protocol.Title}' because it is Archived.");

            var sp = new SiteProtocol
            {
                SiteID = req.SiteID,
                ProtocolID = req.ProtocolID,
                InvestigatorID = req.InvestigatorID,
                // If no initiation date provided, default to today
                InitiationDate = req.InitiationDate ?? DateTime.UtcNow,
                Status = req.Status
            };

            _db.SiteProtocols.Add(sp);
            await _db.SaveChangesAsync();

            await SetInvestigatorActiveAsync(req.InvestigatorID, true);

            // ✅ INVALIDATE CACHE
            InvalidateSiteProtocolCache();

            return (await GetByIdAsync(sp.SiteProtocolID))!;
        }

        public async Task<bool> UpdateStatusAsync(long id, string status)
        {
            var sp = await _db.SiteProtocols.FindAsync(id);
            if (sp == null) return false;

            sp.Status = status;
            await _db.SaveChangesAsync();

            // ✅ INVALIDATE CACHE
            InvalidateSiteProtocolCache();

            return true;
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var sp = await _db.SiteProtocols
                .FirstOrDefaultAsync(x => x.SiteProtocolID == id);
            if (sp == null) return false;

            long investigatorId = sp.InvestigatorID;

            _db.SiteProtocols.Remove(sp);
            await _db.SaveChangesAsync();

            bool hasOtherAssignments = await _db.SiteProtocols
                .AnyAsync(x => x.InvestigatorID == investigatorId);

            if (!hasOtherAssignments)
                await SetInvestigatorActiveAsync(investigatorId, false);

            // ✅ INVALIDATE CACHE
            InvalidateSiteProtocolCache();

            return true;
        }

        private async Task SetInvestigatorActiveAsync(long userId, bool active)
        {
            var user = await _db.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.UserID == userId
&& u.Role != null
&& u.Role.RoleName == "Investigator");
            if (user == null) return;

            user.IsActive = active;
            await _db.SaveChangesAsync();
        }

        private void InvalidateSiteProtocolCache()
        {
            // Increment the cache generation — all existing list cache entries
            // become unreachable because their keys include the old gen number.
            // This is O(1) and 100% reliable regardless of what filter combos exist.
            var gen = GetCacheGen();
            _cache.Set(CACHE_GEN_KEY, gen + 1, TimeSpan.FromHours(24));
        }
    }
}