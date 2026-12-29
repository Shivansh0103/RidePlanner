using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RidePlanner.Api.Common;
using RidePlanner.Application.Features.RouteIntelligence.Queries.GetPlacePhoto;

namespace RidePlanner.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/places")]
public sealed class PlacePhotosController : ControllerBase
{
    public const string AttributionHeaderName = "X-Photo-Attribution";
    public const string AttributionUriHeaderName = "X-Photo-Attribution-Uri";

    private readonly ISender _sender;

    public PlacePhotosController(ISender sender)
    {
        _sender = sender;
    }

    [HttpGet("{placeId}/photos")]
    [EnableRateLimiting(RateLimitPolicies.PlacePhoto)]
    public async Task<IActionResult> GetPhotosList(
        string placeId,
        [FromQuery] int maxPhotos = 6,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetPlacePhotosListQuery(placeId, maxPhotos), cancellationToken);

        return result.Status switch
        {
            PlacePhotoOutcomeStatus.NotOwned => NotFound(),
            _ => Ok(new { placeId, count = result.Photos.Count, photos = result.Photos })
        };
    }

    [HttpGet("{placeId}/photo")]
    [EnableRateLimiting(RateLimitPolicies.PlacePhoto)]
    public async Task<IActionResult> GetPhoto(
        string placeId,
        [FromQuery] int maxWidth = 640,
        [FromQuery] int index = 0,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(new GetPlacePhotoQuery(placeId, maxWidth, index), cancellationToken);

        return result.Status switch
        {
            PlacePhotoOutcomeStatus.NotOwned => NotFound(),
            PlacePhotoOutcomeStatus.Unavailable => NoContent(),
            PlacePhotoOutcomeStatus.Found when result.Content is not null => WritePhotoResponse(result.Content),
            _ => NoContent()
        };
    }

    private FileContentResult WritePhotoResponse(
        RidePlanner.Application.Abstractions.RouteIntelligence.PlacePhotoContent content)
    {
        Response.Headers.CacheControl = "private, max-age=3600";

        if (!string.IsNullOrWhiteSpace(content.AttributionText))
        {
            // URI-encode so non-ASCII contributor names stay valid HTTP header values.
            Response.Headers[AttributionHeaderName] = Uri.EscapeDataString(content.AttributionText);
        }

        if (!string.IsNullOrWhiteSpace(content.AttributionUri))
        {
            Response.Headers[AttributionUriHeaderName] = Uri.EscapeDataString(content.AttributionUri);
        }

        return File(content.Bytes, content.ContentType);
    }
}
