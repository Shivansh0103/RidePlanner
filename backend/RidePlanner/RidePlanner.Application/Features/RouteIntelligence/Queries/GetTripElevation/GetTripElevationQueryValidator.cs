using FluentValidation;

namespace RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripElevation;

public sealed class GetTripElevationQueryValidator : AbstractValidator<GetTripElevationQuery>
{
    public const int MaxPathPoints = 100;

    public GetTripElevationQueryValidator()
    {
        RuleFor(x => x.TripId)
            .NotEmpty();

        When(x => x.PathPoints is not null, () =>
        {
            RuleFor(x => x.PathPoints!)
                .Must(points => points.Count <= MaxPathPoints)
                .WithMessage($"A maximum of {MaxPathPoints} path sample points is allowed.");

            RuleForEach(x => x.PathPoints!).ChildRules(point =>
            {
                point.RuleFor(p => p.Latitude)
                    .InclusiveBetween(-90, 90);

                point.RuleFor(p => p.Longitude)
                    .InclusiveBetween(-180, 180);

                point.RuleFor(p => p.DistanceFromStartKm)
                    .GreaterThanOrEqualTo(0)
                    .When(p => p.DistanceFromStartKm.HasValue);
            });
        });
    }
}
