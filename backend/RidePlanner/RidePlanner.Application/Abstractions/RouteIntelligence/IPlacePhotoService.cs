namespace RidePlanner.Application.Abstractions.RouteIntelligence;

public sealed record PlacePhotoMetadata(
    string PhotoName,
    string? AttributionText,
    string? AttributionUri,
    int? WidthPx,
    int? HeightPx);

public sealed record PlacePhotoContent(
    byte[] Bytes,
    string ContentType,
    string? AttributionText,
    string? AttributionUri);

public interface IPlacePhotoService
{
    Task<PlacePhotoMetadata?> GetPrimaryPhotoMetadataAsync(
        string placeId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PlacePhotoMetadata>> GetPhotosMetadataAsync(
        string placeId,
        int maxPhotos = 6,
        CancellationToken cancellationToken = default);

    Task<PlacePhotoContent?> GetPhotoMediaAsync(
        PlacePhotoMetadata metadata,
        int maxWidthPx,
        CancellationToken cancellationToken = default);
}
