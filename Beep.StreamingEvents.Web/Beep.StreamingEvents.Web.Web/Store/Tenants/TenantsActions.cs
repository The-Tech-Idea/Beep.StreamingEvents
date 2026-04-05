using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Tenants;

public sealed record LoadTenantsAction(int Page = 1, int PageSize = 25);
public sealed record LoadTenantsSuccessAction(PagedResult<TenantDto> Items);
public sealed record LoadTenantsFailedAction(string Error);

public sealed record CreateTenantAction(TenantCreateViewModel Vm);
public sealed record CreateTenantSuccessAction(TenantDto Tenant);
public sealed record CreateTenantFailedAction(string Error);

public sealed record UpdateTenantAction(string TenantId, TenantCreateViewModel Vm);
public sealed record UpdateTenantSuccessAction(TenantDto Tenant);
public sealed record UpdateTenantFailedAction(string Error);

public sealed record DeleteTenantAction(string TenantId);
public sealed record DeleteTenantSuccessAction(string TenantId);
public sealed record DeleteTenantFailedAction(string Error);

public sealed record SelectTenantAction(TenantDto? Tenant);
