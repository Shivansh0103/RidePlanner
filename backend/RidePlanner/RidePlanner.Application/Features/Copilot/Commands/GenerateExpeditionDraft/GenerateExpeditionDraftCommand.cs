using MediatR;
using RidePlanner.Application.Features.Copilot.DTOs;

namespace RidePlanner.Application.Features.Copilot.Commands.GenerateExpeditionDraft;

public sealed record GenerateExpeditionDraftCommand(
    string Prompt,
    DateOnly? PreferredStartDate = null,
    decimal? TargetBudget = null,
    decimal? VehicleMileageKmPerLitre = null,
    decimal? FuelPricePerLitre = null) : IRequest<ExpeditionDraftDto>;
