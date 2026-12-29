using MediatR;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Abstractions.RouteIntelligence;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.RouteIntelligence.Queries.GetPlacePhoto;

public sealed class GetPlacePhotoQueryHandler : IRequestHandler<GetPlacePhotoQuery, GetPlacePhotoResult>
{
    private readonly ITripStopRepository _tripStopRepository;
    private readonly IPlacePhotoService _placePhotoService;
    private readonly ICurrentUserService _currentUserService;

    public GetPlacePhotoQueryHandler(
        ITripStopRepository tripStopRepository,
        IPlacePhotoService placePhotoService,
        ICurrentUserService currentUserService)
    {
        _tripStopRepository = tripStopRepository;
        _placePhotoService = placePhotoService;
        _currentUserService = currentUserService;
    }

    public async Task<GetPlacePhotoResult> Handle(
        GetPlacePhotoQuery request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        var isOwned = await _tripStopRepository.ExistsForOwnerByPlaceIdAsync(
            request.PlaceId,
            currentUserId,
            cancellationToken);

        if (!isOwned)
        {
            return new GetPlacePhotoResult(PlacePhotoOutcomeStatus.NotOwned);
        }

        var metadata = await _placePhotoService.GetPrimaryPhotoMetadataAsync(
            request.PlaceId,
            cancellationToken);

        if (metadata is null)
        {
            return new GetPlacePhotoResult(PlacePhotoOutcomeStatus.Unavailable);
        }

        var media = await _placePhotoService.GetPhotoMediaAsync(
            metadata,
            request.MaxWidthPx,
            cancellationToken);

        if (media is null)
        {
            return new GetPlacePhotoResult(PlacePhotoOutcomeStatus.Unavailable);
        }

        return new GetPlacePhotoResult(PlacePhotoOutcomeStatus.Found, media);
    }
}
