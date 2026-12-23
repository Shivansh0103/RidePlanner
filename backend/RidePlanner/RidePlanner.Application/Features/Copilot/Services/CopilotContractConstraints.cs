namespace RidePlanner.Application.Features.Copilot.Services;

public static class CopilotContractConstraints
{
    public const string CurrentSchemaVersion = "1.0";
    public const int MinPromptLength = 10;
    public const int MaxPromptLength = 1500;
    public const int MinInstructionLength = 3;
    public const int MaxInstructionLength = 600;
    public const int MinChatMessageLength = 2;
    public const int MaxChatMessageLength = 800;
    public const int MaxChatHistoryMessages = 16;
    public const int MaxChatHistoryContentLength = 1500;
    public const int MaxTripDurationDays = 30;
    public const int MinStops = 1;
    public const int MaxStops = 25;
    public const int MaxTripNameLength = 100;
    public const int MinTripNameLength = 3;
    public const int MaxTripDescriptionLength = 500;
    public const int MaxStopNameLength = 100;
    public const int MaxStopNotesLength = 500;
    public const int MaxFormattedAddressLength = 500;
    public const int MaxPlaceIdLength = 255;
    public const int MaxEstimateNameLength = 200;
    public const int MaxChecklistCategories = 10;
    public const int MaxChecklistItemsPerCategory = 25;
    public const int MaxChecklistCategoryNameLength = 100;
    public const int MaxChecklistItemTitleLength = 200;
}
