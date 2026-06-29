// ============================================================
// PatientService.API / Repositories / EnrollmentRepository.cs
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
    public class EnrollmentRepository : IEnrollmentRepository
    {
        private readonly LifeTrackDbContext _db;
        private readonly IMemoryCache _cache;
        private const string ENROLLMENT_CACHE_KEY = "enrollments_{0}_{1}_{2}";
        private const string ENROLLMENT_ID_CACHE_KEY = "enrollment_{0}";
        private const string ENROLL_GEN_KEY = "enrollments_gen";
        private const int CACHE_DURATION_MINUTES = 10;

        private int GetGen() =>
            _cache.TryGetValue(ENROLL_GEN_KEY, out int g) ? g : 0;

        private string BuildKey(string pid, string spid, string status) =>
            $"enrollments_{pid}_{spid}_{status}__gen{GetGen()}";

        public EnrollmentRepository(LifeTrackDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task<List<EnrollmentDto>> GetAllAsync(EnrollmentFilterDto filter)
        {
            // Auto-complete enrollments whose protocol has completed
            await SyncCompletedProtocolEnrollmentsAsync();

            string cacheKey = BuildKey(
                filter.PatientID?.ToString() ?? "null",
                filter.SiteProtocolID?.ToString() ?? "null",
                filter.Status ?? "null"
            );

            if (_cache.TryGetValue(cacheKey, out List<EnrollmentDto>? cachedEnrollments))
                return cachedEnrollments!;

            var query = _db.Enrollments
                .Include(e => e.Patient)
                .Include(e => e.SiteProtocol)
                    .ThenInclude(sp => sp!.Site)
                .Include(e => e.SiteProtocol)
                    .ThenInclude(sp => sp!.Protocol)
                .Include(e => e.SiteProtocol)
                    .ThenInclude(sp => sp!.Investigator)
                .AsQueryable();

            if (filter.PatientID.HasValue)
                query = query.Where(e => e.PatientID == filter.PatientID.Value);

            if (filter.SiteProtocolID.HasValue)
                query = query.Where(e => e.SiteProtocolID == filter.SiteProtocolID.Value);

            if (!string.IsNullOrEmpty(filter.Status))
                query = query.Where(e => e.Status == filter.Status);

            var result = await query
                .OrderByDescending(e => e.EnrollmentID)
                .Select(e => new EnrollmentDto
                {
                    EnrollmentID = e.EnrollmentID,
                    PatientID = e.PatientID,
                    PatientName = e.Patient != null ? e.Patient.Name : "",
                    SiteProtocolID = e.SiteProtocolID,
                    SiteName = e.SiteProtocol != null && e.SiteProtocol.Site != null
                                           ? e.SiteProtocol.Site.Name : "",
                    SiteEmail = e.SiteProtocol != null && e.SiteProtocol.Site != null
                                           ? e.SiteProtocol.Site.Email : null,
                    SiteContact = e.SiteProtocol != null && e.SiteProtocol.Site != null
                                           ? e.SiteProtocol.Site.Contact : null,
                    ProtocolTitle = e.SiteProtocol != null && e.SiteProtocol.Protocol != null
                                           ? e.SiteProtocol.Protocol.Title : "",
                    InvestigatorName = e.SiteProtocol != null && e.SiteProtocol.Investigator != null
                                           ? e.SiteProtocol.Investigator.Name : null,
                    InvestigatorEmail = e.SiteProtocol != null && e.SiteProtocol.Investigator != null
                                           ? e.SiteProtocol.Investigator.Email : null,
                    InvestigatorContact = e.SiteProtocol != null && e.SiteProtocol.Investigator != null
                                           ? e.SiteProtocol.Investigator.Phone : null,
                    Status = e.Status,
                    EnrollmentDate = e.EnrollmentDate,
                    WithdrawalReason = e.WithdrawalReason
                })
                .ToListAsync();

            // ✅ STORE IN CACHE
            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(CACHE_DURATION_MINUTES));

            return result;
        }

        public async Task<EnrollmentDto?> GetByIdAsync(long id)
        {
            string cacheKey = string.Format(ENROLLMENT_ID_CACHE_KEY, id);

            // ✅ CHECK CACHE FIRST
            if (_cache.TryGetValue(cacheKey, out EnrollmentDto? cachedEnrollment))
                return cachedEnrollment;

            var e = await _db.Enrollments
                .Include(x => x.Patient)
                .Include(x => x.SiteProtocol)
                    .ThenInclude(sp => sp!.Site)
                .Include(x => x.SiteProtocol)
                    .ThenInclude(sp => sp!.Protocol)
                .FirstOrDefaultAsync(x => x.EnrollmentID == id);

            if (e == null) return null;

            var dto = new EnrollmentDto
            {
                EnrollmentID = e.EnrollmentID,
                PatientID = e.PatientID,
                PatientName = e.Patient?.Name ?? "",
                SiteProtocolID = e.SiteProtocolID,
                SiteName = e.SiteProtocol?.Site?.Name ?? "",
                ProtocolTitle = e.SiteProtocol?.Protocol?.Title ?? "",
                Status = e.Status,
                EnrollmentDate = e.EnrollmentDate,
                WithdrawalReason = e.WithdrawalReason
            };

            // ✅ STORE IN CACHE
            _cache.Set(cacheKey, dto, TimeSpan.FromMinutes(CACHE_DURATION_MINUTES));

            return dto;
        }

        public async Task<EnrollmentDto> EnrollAsync(EnrollPatientRequest req)
        {
            var enrollment = new Enrollment
            {
                PatientID = req.PatientID,
                SiteProtocolID = req.SiteProtocolID,
                EnrollmentDate = IstHelper.Now,
                ConsentDate = req.ConsentDate,
                Status = "Pending"
            };

            _db.Enrollments.Add(enrollment);
            await _db.SaveChangesAsync();

            // ✅ INVALIDATE CACHE
            InvalidateEnrollmentCache();

            return (await GetByIdAsync(enrollment.EnrollmentID))!;
        }

        public async Task<bool> RespondAsync(long enrollmentId, bool accept)
        {
            var e = await _db.Enrollments.FindAsync(enrollmentId);
            if (e == null) return false;

            if (e.Status == "Pending")
            {
                e.Status = accept ? "Active" : "Declined";
                e.ConsentDate = accept ? IstHelper.Now : null;
            }
            else if (e.Status == "PendingWithdrawal")
            {
                e.Status = accept ? "Withdrawn" : "Active";
            }
            else return false;

            await _db.SaveChangesAsync();

            // 5B: Notify investigator when patient accepts enrollment
            try
            {
                if (accept && (e.Status == "Active"))
                {
                    var sp = await _db.SiteProtocols
                        .FirstOrDefaultAsync(s => s.SiteProtocolID == e.SiteProtocolID);
                    if (sp != null && sp.InvestigatorID > 0)
                    {
                        _db.Notifications.Add(new Notification
                        {
                            UserID = sp.InvestigatorID,
                            Message = $"Patient ID {e.PatientID} has accepted enrollment in your protocol.",
                            Category = "Enrollment",
                            Status = "Unread",
                            CreatedDate = IstHelper.Now
                        });
                        await _db.SaveChangesAsync();
                    }
                }
            }
            catch { /* non-critical */ }

            // ✅ INVALIDATE CACHE
            InvalidateEnrollmentCache();

            return true;
        }

        public async Task<bool> UpdateStatusAsync(long id, UpdateEnrollmentStatusRequest req)
        {
            var e = await _db.Enrollments.FindAsync(id);
            if (e == null) return false;

            e.Status = req.Status;
            e.WithdrawalReason = req.WithdrawalReason;

            await _db.SaveChangesAsync();

            // ✅ INVALIDATE CACHE
            InvalidateEnrollmentCache();

            return true;
        }

        // When a protocol's status becomes Completed, all Active enrollments
        // under its site-protocols should automatically become Completed too
        // so patients move to the Re-enroll section.
        private async Task SyncCompletedProtocolEnrollmentsAsync()
        {
            try
            {
                // Increase command timeout to prevent LocalDB connection timeout
                _db.Database.SetCommandTimeout(60);

                // Optimized: use a subquery to find completed siteProtocol IDs first,
                // then match enrollments — avoids double ThenInclude join timeout
                var completedSiteProtocolIds = await _db.SiteProtocols
                    .Where(sp => sp.Protocol != null && sp.Protocol.Status == "Completed")
                    .Select(sp => sp.SiteProtocolID)
                    .ToListAsync();

                if (completedSiteProtocolIds.Count == 0) return;

                var staleEnrollments = await _db.Enrollments
                    .Where(e => e.Status == "Active"
                             && completedSiteProtocolIds.Contains(e.SiteProtocolID))
                    .ToListAsync();

                if (staleEnrollments.Count > 0)
                {
                    foreach (var e in staleEnrollments)
                        e.Status = "Completed";

                    await _db.SaveChangesAsync();
                    InvalidateEnrollmentCache();
                }
            }
            catch (Exception)
            {
                // Swallow sync errors — non-critical background operation
                // Main GetAllAsync still returns data even if sync fails
            }
        }

        private void InvalidateEnrollmentCache()
        {
            // Increment generation — all old list cache entries become unreachable
            _cache.Set(ENROLL_GEN_KEY, GetGen() + 1, TimeSpan.FromHours(24));
        }
    }
}