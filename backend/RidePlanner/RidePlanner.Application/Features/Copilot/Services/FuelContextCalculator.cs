using RidePlanner.Application.Features.Copilot.DTOs;

namespace RidePlanner.Application.Features.Copilot.Services;

/// <summary>
/// Deterministic RidePlanner-owned fuel context calculator.
/// Never trusts AI- or client-supplied distance or fuel estimates.
/// </summary>
public static class FuelContextCalculator
{
    public static DraftFuelContextDto Build(
        decimal? authoritativeRouteDistanceKm,
        decimal? vehicleMileageKmPerLitre,
        decimal? fuelPricePerLitre,
        string? unavailableRouteReason = null)
    {
        if (!authoritativeRouteDistanceKm.HasValue || authoritativeRouteDistanceKm.Value <= 0)
        {
            return new DraftFuelContextDto(
                Status: FuelContextStatus.PendingRoute,
                AuthoritativeRouteDistanceKm: null,
                VehicleMileageKmPerLitre: vehicleMileageKmPerLitre > 0 ? vehicleMileageKmPerLitre : null,
                FuelPricePerLitre: fuelPricePerLitre > 0 ? fuelPricePerLitre : null,
                EstimatedFuelLitres: null,
                EstimatedFuelCost: null,
                Notes: unavailableRouteReason ?? "Fuel remains pending until an authoritative route distance is available.");
        }

        var distanceKm = Math.Round(authoritativeRouteDistanceKm.Value, 2, MidpointRounding.AwayFromZero);

        if (!vehicleMileageKmPerLitre.HasValue || vehicleMileageKmPerLitre.Value <= 0 ||
            !fuelPricePerLitre.HasValue || fuelPricePerLitre.Value <= 0)
        {
            return new DraftFuelContextDto(
                Status: FuelContextStatus.PendingVehicleProfile,
                AuthoritativeRouteDistanceKm: distanceKm,
                VehicleMileageKmPerLitre: vehicleMileageKmPerLitre > 0 ? vehicleMileageKmPerLitre : null,
                FuelPricePerLitre: fuelPricePerLitre > 0 ? fuelPricePerLitre : null,
                EstimatedFuelLitres: null,
                EstimatedFuelCost: null,
                Notes: "Authoritative route distance is ready. Provide vehicle mileage and fuel price to calculate fuel cost.");
        }

        var mileage = vehicleMileageKmPerLitre.Value;
        var price = fuelPricePerLitre.Value;

        var estimatedLitres = Math.Round(distanceKm / mileage, 2, MidpointRounding.AwayFromZero);
        var estimatedCost = Math.Round((distanceKm / mileage) * price, 2, MidpointRounding.AwayFromZero);

        return new DraftFuelContextDto(
            Status: FuelContextStatus.Computed,
            AuthoritativeRouteDistanceKm: distanceKm,
            VehicleMileageKmPerLitre: mileage,
            FuelPricePerLitre: price,
            EstimatedFuelLitres: estimatedLitres,
            EstimatedFuelCost: estimatedCost,
            Notes: "Computed deterministically by RidePlanner from authoritative route distance and vehicle efficiency.");
    }
}
