using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PhysioFlow.Application.Common.Interfaces;

namespace PhysioClinic.Controllers;

[Authorize]
public sealed class FilesController : Controller
{
    private readonly IFileStorage _fileStorage;

    public FilesController(IFileStorage fileStorage)
    {
        _fileStorage = fileStorage;
    }

    [HttpGet("/Files/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, bool download = false, CancellationToken cancellationToken = default)
    {
        var file = await _fileStorage.OpenAuthorizedReadAsync(id, cancellationToken);
        if (file is null)
        {
            return NotFound();
        }

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (download)
        {
            return File(file.Content, file.ContentType, file.DownloadFileName);
        }

        return File(file.Content, file.ContentType);
    }
}
