using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;

namespace Umbraco.Headless.SiteEditing;

/// <summary>
/// Lets a site Admin grant or remove Writer, Editor, and Admin. Approve, unlock, and delete stay in
/// the backoffice. A role change is visible on the member's next access token.
/// </summary>
[ApiController]
[Route("api/v1/admin/members")]
[Authorize(Policy = SiteRoles.CanManageMembers)]
public sealed class MembersAdminController(IMemberService memberService, ILogger<MembersAdminController> logger) : ControllerBase
{
    public sealed record MemberRow(Guid Key, string Name, string Email, string[] Roles, bool IsApproved, bool IsLockedOut);

    public sealed record SetRolesRequest([Required] string[] Roles);

    [HttpGet]
    public IActionResult List()
    {
        MemberRow[] rows = memberService
            .GetAll(0, 500, out _, "Name", Umbraco.Cms.Core.Direction.Ascending, memberTypeAlias: null, filter: "")
            .Select(ToRow)
            .ToArray();
        return Ok(rows);
    }

    [HttpPut("{key:guid}/roles")]
    public async Task<IActionResult> SetRoles(Guid key, SetRolesRequest request)
    {
        if ((await memberService.GetByKeysAsync([key])).FirstOrDefault() is not { } member)
            return NotFound();

        var wanted = request.Roles.Where(role => SiteRoles.Assignable.Contains(role)).Distinct().ToArray();
        if (User.FindFirst("sub")?.Value == key.ToString() && !wanted.Contains(SiteRoles.Admins))
        {
            ModelState.AddModelError(nameof(request.Roles), "You cannot remove your own Admin role.");
            return ValidationProblem(ModelState);
        }

        var current = memberService.GetAllRoles(member.Id).Intersect(SiteRoles.Assignable).ToArray();
        var toRemove = current.Except(wanted).ToArray();
        var toAdd = wanted.Except(current).ToArray();
        if (toRemove.Length > 0)
            memberService.DissociateRoles([member.Id], toRemove);
        if (toAdd.Length > 0)
            memberService.AssignRoles([member.Id], toAdd);

        logger.LogInformation("Site admin {Admin} set roles of {Member} to {Roles}",
            User.FindFirst("email")?.Value, member.Email, string.Join(", ", wanted));
        return Ok(ToRow(member));
    }

    private MemberRow ToRow(IMember member) => new(
        member.Key,
        member.Name ?? "",
        member.Email,
        memberService.GetAllRoles(member.Id).ToArray(),
        member.IsApproved,
        member.IsLockedOut);
}
