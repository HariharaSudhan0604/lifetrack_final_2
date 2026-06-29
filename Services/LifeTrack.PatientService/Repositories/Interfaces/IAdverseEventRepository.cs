// ============================================================
// PatientService.API / Repositories / Interfaces / IAdverseEventRepository.cs
// DELETE METHOD REMOVED — Updated
// ============================================================

using LifeTrack.PatientService.DTOs;

namespace LifeTrack.PatientService.Repositories.Interfaces
{
    public interface IAdverseEventRepository
    {
        Task<List<AdverseEventDto>> GetAllAsync(AdverseEventFilterDto filter);
        Task<AdverseEventDto> CreateAsync(CreateAdverseEventRequest req);
        Task<bool> UpdateStatusAsync(long id, string status, string updaterRole = "");
        Task<bool> UpdateAsync(long id, UpdateAdverseEventRequest req);  // DM edit
        Task<bool> DeleteAsync(long id);
    }
}