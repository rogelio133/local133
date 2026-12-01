using Local133.Application.Products;
using Local133.Application.Storage;
using Local133.Infrastructure.Persistence;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Areas.Merchant.Controllers;

/// <summary>
/// Fotos del catálogo (<c>/app/productos/{id}/foto</c> y <c>/foto/miniatura</c>). Están aparte de
/// <see cref="ProductsController"/> (solo el dueño) porque también las pide el carrito del vendedor adicional (8.2).
/// El filtro multi-tenant de EF Core hace que la foto de otro negocio dé 404.
/// </summary>
[Area("Merchant")]
[Authorize(Policy = AuthorizationPolicies.MerchantArea)]
[Route("app/productos")]
[ApiExplorerSettings(IgnoreApi = true)]
public class ProductPhotosController(AppDbContext db, IFileStorage storage) : Controller
{
    /// <summary>Las fotos no cambian: cada foto nueva tiene otra URL (<c>?v=</c>).</summary>
    private const string PhotoCacheControl = "private, max-age=31536000, immutable";

    [HttpGet("{id:int}/foto")]
    public Task<IActionResult> Photo(int id, CancellationToken cancellationToken) =>
        PhotoFileAsync(id, ProductPhotoRules.PhotoFileKey, cancellationToken);

    [HttpGet("{id:int}/foto/miniatura")]
    public Task<IActionResult> Thumbnail(int id, CancellationToken cancellationToken) =>
        PhotoFileAsync(id, ProductPhotoRules.ThumbnailFileKey, cancellationToken);

    private async Task<IActionResult> PhotoFileAsync(int id, Func<string, string> fileKey, CancellationToken cancellationToken)
    {
        var photoKey = await db.Products.AsNoTracking().Where(p => p.Id == id && !p.IsDeleted).Select(p => p.PhotoKey)
            .SingleOrDefaultAsync(cancellationToken);
        if (photoKey is null)
        {
            return NotFound();
        }

        var stream = await storage.OpenReadAsync(fileKey(photoKey), cancellationToken);
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = PhotoCacheControl;
        return File(stream, ProductPhotoRules.StoredContentType);
    }
}
