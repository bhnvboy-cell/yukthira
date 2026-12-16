using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace YuktiraERP.Web.Pages.Enterprise;

[Authorize]
public class IndexModel : PageModel
{
    public void OnGet()
    {
    }
}
