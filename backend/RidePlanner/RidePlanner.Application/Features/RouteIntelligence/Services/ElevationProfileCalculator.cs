using RidePlanner.Application.Abstractions.RouteIntelligence;
using RidePlanner.Application.Features.RouteIntelligence.DTOs;

namespace RidePlanner.Application.Features.RouteIntelligence.Services;

public static class ElevationProfileCalculator
{
    public const double ModerateAltitudeMeters = 3000.0;
    public const double ExtremeAltitudeMeters = 4000.0;
    private const double EarthRadiusKm = 6371.0;

    public static TripElevationResponse BuildProfile(
        Guid tripId,
        IReadOnlyList<ElevationSamplePoint> samplePoints,
        IReadOnlyList<double?> elevationsMeters)
    {
        if (samplePoints.Count == 0 || elevationsMeters.Count != samplePoints.Count)
        {
            return new TripElevationResponse(
                tripId,
                false,
                null,
                null,
                0,
                0,
                0,
                null,
                [],
                [],
                "Elevation profile is unavailable for the supplied points.");
        }

        var points = new List<ElevationPointDto>(samplePoints.Count);
        double cumulativeDistanceKm = 0;

        for (var i = 0; i < samplePoints.Count; i++)
        {
            var elevation = elevationsMeters[i];
            if (!elevation.HasValue || double.IsNaN(elevation.Value) || double.IsInfinity(elevation.Value))
            {
                continue;
            }

            var current = samplePoints[i];
            if (current.DistanceFromStartKm.HasValue && current.DistanceFromStartKm.Value >= 0)
            {
                cumulativeDistanceKm = current.DistanceFromStartKm.Value;
            }
            else if (points.Count > 0)
            {
                var prev = points[^1];
                cumulativeDistanceKm += HaversineDistanceKm(
                    prev.Latitude,
                    prev.Longitude,
                    current.Latitude,
                    current.Longitude);
            }

            double? gradePercent = null;
            if (points.Count > 0)
            {
                var prev = points[^1];
                var segmentMeters = (cumulativeDistanceKm - prev.DistanceFromStartKm) * 1000.0;
                if (segmentMeters > 10.0)
                {
                    gradePercent = Math.Round(
                        ((elevation.Value - prev.ElevationMeters) / segmentMeters) * 100.0,
                        1,
                        MidpointRounding.AwayFromZero);
                }
            }

            points.Add(new ElevationPointDto(
                current.Latitude,
                current.Longitude,
                Math.Round(cumulativeDistanceKm, 2, MidpointRounding.AwayFromZero),
                Math.Round(elevation.Value, 1, MidpointRounding.AwayFromZero),
                gradePercent,
                current.StopId,
                current.Label));
        }

        if (points.Count == 0)
        {
            return new TripElevationResponse(
                tripId,
                false,
                null,
                null,
                0,
                0,
                0,
                null,
                [],
                [],
                "No valid elevation samples were returned.");
        }

        double minElevation = points[0].ElevationMeters;
        double maxElevation = points[0].ElevationMeters;
        ElevationPointDto peakPoint = points[0];
        double totalAscent = 0;
        double totalDescent = 0;
        double maxGrade = 0;

        for (var i = 0; i < points.Count; i++)
        {
            var pt = points[i];
            if (pt.ElevationMeters < minElevation) minElevation = pt.ElevationMeters;
            if (pt.ElevationMeters > maxElevation)
            {
                maxElevation = pt.ElevationMeters;
                peakPoint = pt;
            }

            if (pt.GradePercent.HasValue && Math.Abs(pt.GradePercent.Value) > Math.Abs(maxGrade))
            {
                maxGrade = pt.GradePercent.Value;
            }

            if (i > 0)
            {
                var delta = pt.ElevationMeters - points[i - 1].ElevationMeters;
                if (delta > 0) totalAscent += delta;
                else totalDescent += Math.Abs(delta);
            }
        }

        var zones = BuildHighAltitudeZones(points);

        return new TripElevationResponse(
            tripId,
            true,
            Math.Round(minElevation, 1, MidpointRounding.AwayFromZero),
            Math.Round(maxElevation, 1, MidpointRounding.AwayFromZero),
            Math.Round(totalAscent, 1, MidpointRounding.AwayFromZero),
            Math.Round(totalDescent, 1, MidpointRounding.AwayFromZero),
            Math.Round(maxGrade, 1, MidpointRounding.AwayFromZero),
            peakPoint,
            points,
            zones,
            null);
    }

    private static IReadOnlyList<AltitudeZoneDto> BuildHighAltitudeZones(IReadOnlyList<ElevationPointDto> points)
    {
        var zones = new List<AltitudeZoneDto>();

        AltitudeSeverity? currentSeverity = null;
        double startKm = 0;
        double endKm = 0;
        double zoneMax = 0;

        foreach (var pt in points)
        {
            AltitudeSeverity? pointSeverity = pt.ElevationMeters >= ExtremeAltitudeMeters
                ? AltitudeSeverity.Extreme
                : pt.ElevationMeters >= ModerateAltitudeMeters
                    ? AltitudeSeverity.Moderate
                    : null;

            if (pointSeverity != currentSeverity)
            {
                if (currentSeverity.HasValue)
                {
                    zones.Add(new AltitudeZoneDto(startKm, endKm, zoneMax, currentSeverity.Value));
                }

                currentSeverity = pointSeverity;
                startKm = pt.DistanceFromStartKm;
                endKm = pt.DistanceFromStartKm;
                zoneMax = pt.ElevationMeters;
            }
            else if (currentSeverity.HasValue)
            {
                endKm = pt.DistanceFromStartKm;
                if (pt.ElevationMeters > zoneMax)
                {
                    zoneMax = pt.ElevationMeters;
                }
            }
        }

        if (currentSeverity.HasValue)
        {
            zones.Add(new AltitudeZoneDto(startKm, endKm, zoneMax, currentSeverity.Value));
        }

        return zones;
    }

    private static double HaversineDistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = DegreesToRadians(lat2 - lat1);
        var dLon = DegreesToRadians(lon2 - lon1);
        var rLat1 = DegreesToRadians(lat1);
        var rLat2 = DegreesToRadians(lat2);

        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(rLat1) * Math.Cos(rLat2) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusKm * c;
    }

    private static double DegreesToRadians(double degrees) => degrees * (Math.PI / 180.0);
}
