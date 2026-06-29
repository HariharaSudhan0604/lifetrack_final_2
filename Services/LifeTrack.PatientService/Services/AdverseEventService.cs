// ============================================================
// PatientService.API / Services / AdverseEventService.cs
// DELETE METHOD REMOVED — Updated
// ============================================================

using LifeTrack.PatientService.DTOs;
using LifeTrack.PatientService.Repositories.Interfaces;
using LifeTrack.PatientService.Services.Interfaces;
using LifeTrack.Shared.Helpers;
using LifeTrack.Shared.Wrappers;

namespace LifeTrack.PatientService.Services
{
    public class AdverseEventService : IAdverseEventService
    {
        private readonly IAdverseEventRepository _repo;
        private readonly AuditHttpClient _audit;

        public AdverseEventService(IAdverseEventRepository repo, AuditHttpClient audit)
        {
            _repo = repo;
            _audit = audit;
        }

        public async Task<ApiResponse<List<AdverseEventDto>>> GetAllAsync(AdverseEventFilterDto filter)
            => ApiResponse<List<AdverseEventDto>>.Ok(await _repo.GetAllAsync(filter));

        public async Task<ApiResponse<AdverseEventDto>> CreateAsync(CreateAdverseEventRequest req)
        {
            var ae = await _repo.CreateAsync(req);

            _audit.Log("CREATE", "AdverseEvent", ae.EventID,
                $"Adverse event reported for Patient ID {ae.PatientID}. " +
                $"Severity: '{ae.Severity}'. Description: '{ae.Description}'.");

            return ApiResponse<AdverseEventDto>.Ok(ae, "Adverse event reported successfully.");
        }

        public async Task<ApiResponse<bool>> UpdateStatusAsync(long id, string status)
        {
            var updated = await _repo.UpdateStatusAsync(id, status);

            if (updated)
                _audit.Log("UPDATE", "AdverseEvent", id,
                    $"Adverse event status updated to '{status}'.");

            return updated
                ? ApiResponse<bool>.Ok(true, "Status updated successfully.")
                : ApiResponse<bool>.Fail("Adverse event not found.");
        }

        // UpdateAsync — DM edits description/severity, sets DmEdited flag in DB
        public async Task<ApiResponse<bool>> UpdateAsync(long id, UpdateAdverseEventRequest req)
        {
            var updated = await _repo.UpdateAsync(id, req);
            if (updated)
                _audit.Log("UPDATE", "AdverseEvent", id,
                    $"DM updated description/severity. DmEdited flag set.");
            return updated
                ? ApiResponse<bool>.Ok(true, "AE updated by DM.")
                : ApiResponse<bool>.Fail("Adverse event not found.");
        }

        // ❌ DELETE REMOVED — Adverse events are immutable safety records
    }
}