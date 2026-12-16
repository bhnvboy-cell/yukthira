using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Route("api/mm/[controller]")]
[Authorize]
public class VendorController : ModuleCrudControllerBase<VendorEntity>
{
    protected override string AuthorityModule => "MD";
    public VendorController(IRepository<VendorEntity, Guid> repo, ITenantContext tenant) : base(repo, tenant) { }
}
