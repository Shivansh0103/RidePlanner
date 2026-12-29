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
    int MaxWidthPx = 640) : IRequest<GetPlacePhotoResult>;
