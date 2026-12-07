using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Entities.Budget;

namespace RidePlanner.Application.Tests;

public class CopilotContractAndFuelTests
{
    [Fact]
    public void FuelContextCalculator_Returns_PendingRoute_When_Distance_Is_Missing()
    {
        var result = FuelContextCalculator.Build(
            authoritativeRouteDistanceKm: null,
            vehicleMileageKmPerLitre: 30m,
            fuelPricePerLitre: 100m,
            unavailableRouteReason: "Fewer than two verified stops.");

        Assert.Equal(FuelContextStatus.PendingRoute, result.Status);
        Assert.Null(result.AuthoritativeRouteDistanceKm);
        Assert.Null(result.EstimatedFuelLitres);
        Assert.Null(result.EstimatedFuelCost);
        Assert.Equal("Fewer than two verified stops.", result.Notes);
    }

    [Fact]
    public void FuelContextCalculator_Returns_PendingVehicleProfile_When_Mileage_Or_Price_Missing()
    {
        var result = FuelContextCalculator.Build(
            authoritativeRouteDistanceKm: 450.5m,
            vehicleMileageKmPerLitre: 30m,
            fuelPricePerLitre: null);

        Assert.Equal(FuelContextStatus.PendingVehicleProfile, result.Status);
        Assert.Equal(450.5m, result.AuthoritativeRouteDistanceKm);
        Assert.Equal(30m, result.VehicleMileageKmPerLitre);
        Assert.Null(result.EstimatedFuelLitres);
        Assert.Null(result.EstimatedFuelCost);
    }

    [Fact]
    public void FuelContextCalculator_Computes_Deterministic_Cost_Matching_TripBudget_Domain_Formula()
    {
        const decimal distanceKm = 985.4m;
        const decimal mileage = 30m;
        const decimal fuelPrice = 100m;

        var fuelContext = FuelContextCalculator.Build(distanceKm, mileage, fuelPrice);

        var budget = new TripBudget(Guid.NewGuid(), 25000m);
        var domainEstimate = budget.CalculateFuelEstimate(distanceKm, mileage, fuelPrice);

        Assert.Equal(FuelContextStatus.Computed, fuelContext.Status);
        Assert.Equal(distanceKm, fuelContext.AuthoritativeRouteDistanceKm);
        Assert.Equal(32.85m, fuelContext.EstimatedFuelLitres);
        Assert.Equal(domainEstimate.EstimatedAmount, fuelContext.EstimatedFuelCost);
    }

    [Fact]
    public void CopilotContractConstraints_Match_Current_Schema_Version_And_Domain_Bounds()
    {
        Assert.Equal("1.0", CopilotContractConstraints.CurrentSchemaVersion);
        Assert.Equal(100, CopilotContractConstraints.MaxTripNameLength);
        Assert.Equal(500, CopilotContractConstraints.MaxTripDescriptionLength);
        Assert.Equal(25, CopilotContractConstraints.MaxStops);
        Assert.Equal(30, CopilotContractConstraints.MaxTripDurationDays);
    }
}
