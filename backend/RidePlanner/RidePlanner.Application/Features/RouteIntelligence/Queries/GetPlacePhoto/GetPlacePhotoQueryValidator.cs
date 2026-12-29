using FluentValidation;

namespace RidePlanner.Application.Features.RouteIntelligence.Queries.GetPlacePhoto;

public sealed class GetPlacePhotoQueryValidator : AbstractValidator<GetPlacePhotoQuery>
{
    public static readonly int[] AllowedWidths = [400, 640, 1000];

    public GetPlacePhotoQueryValidator()
    {
        RuleFor(x => x.PlaceId)
            .NotEmpty()
            .MaximumLength(256)
            .Matches(@"^[A-Za-z0-9_-]+$")
            .WithMessage("Invalid Place ID format.");

        RuleFor(x => x.MaxWidthPx)
            .Must(w => AllowedWidths.Contains(w))
            .WithMessage($"maxWidth must be one of: {string.Join(", ", AllowedWidths)}.");
    }
}
