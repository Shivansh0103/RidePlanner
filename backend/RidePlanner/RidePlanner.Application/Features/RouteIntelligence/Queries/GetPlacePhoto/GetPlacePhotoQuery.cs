using MediatR;
using RidePlanner.Application.Abstractions.RouteIntelligence;

namespace RidePlanner.Application.Features.RouteIntelligence.Queries.GetPlacePhoto;

public enum PlacePhotoOutcomeStatus
{
    Found,
    NotOwned,
    Unavailable
}

public sealed record GetPlacePhotoResult(
    PlacePhotoOutcomeStatus Status,
    PlacePhotoContent? Content = null);

public sealed record GetPlacePhotoQuery(
    string PlaceId,
    int MaxWidthPx = 640,
    int PhotoIndex = 0) : IRequest<GetPlacePhotoResult>;

public sealed record PlacePhotoInfoDto(
    int Index,
    int? WidthPx,
    int? HeightPx,
    string? AttributionText,
    string? AttributionUri);

public sealed record GetPlacePhotosListResult(
    PlacePhotoOutcomeStatus Status,
    IReadOnlyList<PlacePhotoInfoDto> Photos);

public sealed record GetPlacePhotosListQuery(
    string PlaceId,
    int MaxPhotos = 6) : IRequest<GetPlacePhotosListResult>;
