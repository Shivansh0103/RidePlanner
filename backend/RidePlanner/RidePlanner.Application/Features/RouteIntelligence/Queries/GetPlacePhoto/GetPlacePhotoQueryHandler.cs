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

        var photos = await _placePhotoService.GetPhotosMetadataAsync(
            request.PlaceId,
            GetPlacePhotoQueryValidator.MaxPhotosPerPlace,
            cancellationToken);

        if (photos.Count == 0 || request.PhotoIndex < 0 || request.PhotoIndex >= photos.Count)
        {
            return new GetPlacePhotoResult(PlacePhotoOutcomeStatus.Unavailable);
        }

        var media = await _placePhotoService.GetPhotoMediaAsync(
            photos[request.PhotoIndex],
            request.MaxWidthPx,
            cancellationToken);

        if (media is null)
        {
            return new GetPlacePhotoResult(PlacePhotoOutcomeStatus.Unavailable);
        }

        return new GetPlacePhotoResult(PlacePhotoOutcomeStatus.Found, media);
    }
}

public sealed class GetPlacePhotosListQueryHandler : IRequestHandler<GetPlacePhotosListQuery, GetPlacePhotosListResult>
{
    private readonly ITripStopRepository _tripStopRepository;
    private readonly IPlacePhotoService _placePhotoService;
    private readonly ICurrentUserService _currentUserService;

    public GetPlacePhotosListQueryHandler(
        ITripStopRepository tripStopRepository,
        IPlacePhotoService placePhotoService,
        ICurrentUserService currentUserService)
    {
        _tripStopRepository = tripStopRepository;
        _placePhotoService = placePhotoService;
        _currentUserService = currentUserService;
    }

    public async Task<GetPlacePhotosListResult> Handle(
        GetPlacePhotosListQuery request,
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
            return new GetPlacePhotosListResult(PlacePhotoOutcomeStatus.NotOwned, []);
        }

        var photos = await _placePhotoService.GetPhotosMetadataAsync(
            request.PlaceId,
            request.MaxPhotos,
            cancellationToken);

        var items = photos
            .Select((p, idx) => new PlacePhotoInfoDto(
                idx,
                p.WidthPx,
                p.HeightPx,
                p.AttributionText,
                p.AttributionUri))
            .ToList();

        return new GetPlacePhotosListResult(PlacePhotoOutcomeStatus.Found, items);
    }
}
