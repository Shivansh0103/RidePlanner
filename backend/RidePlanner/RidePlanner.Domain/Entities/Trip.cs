using RidePlanner.Domain.Common;
using RidePlanner.Domain.Entities.Budget;
using RidePlanner.Domain.Entities.Checklist;
using RidePlanner.Domain.Enums;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Domain.Entities;

public class Trip : Entity, IAuditableEntity
{
    private readonly List<ChecklistCategory> _checklistCategories = [];

    public Guid OwnerUserId { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public TripStatus Status { get; private set; } = TripStatus.Planning;

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public Guid? ApprovalIdempotencyKey { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public ICollection<TripStop> Stops { get; private set; } = [];

    public ICollection<Accommodation> Accommodations { get; private set; } = [];

    public ICollection<TripDocument> Documents { get; private set; } = [];

    public ICollection<EmergencyContact> EmergencyContacts { get; private set; } = [];

    public ICollection<TripMemory> Memories { get; private set; } = [];

    public TripBudget Budget { get; private set; } = null!;

    public IReadOnlyCollection<ChecklistCategory> ChecklistCategories =>
        _checklistCategories.AsReadOnly();

    private Trip(
        Guid id,
        Guid ownerUserId,
        string name,
        string? description,
        DateOnly startDate,
        DateOnly endDate,
        Guid? approvalIdempotencyKey = null)
    {
        Id = id;
        OwnerUserId = ownerUserId;
        Name = name;
        Description = description;
        StartDate = startDate;
        EndDate = endDate;
        ApprovalIdempotencyKey = approvalIdempotencyKey;
        Status = TripStatus.Planning;
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static Trip Create(
        Guid ownerUserId,
        string name,
        string? description,
        DateOnly startDate,
        DateOnly endDate,
        Guid? approvalIdempotencyKey = null)
    {
        Validate(ownerUserId, name, startDate, endDate, approvalIdempotencyKey);

        return new Trip(
            Guid.NewGuid(),
            ownerUserId,
            name,
            description,
            startDate,
            endDate,
            approvalIdempotencyKey);
    }

    public void Update(
        string name,
        string? description,
        DateOnly startDate,
        DateOnly endDate)
    {
        Validate(name, startDate, endDate);

        Name = name;
        Description = description;
        StartDate = startDate;
        EndDate = endDate;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Start(DateTimeOffset? actualStart = null)
    {
        if (Status == TripStatus.Completed)
            throw new DomainException("Completed trips cannot be started.");

        Status = TripStatus.Active;
        StartedAt = actualStart ?? DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void AutoActivate()
    {
        if (Status == TripStatus.Planning)
        {
            Status = TripStatus.Active;
            UpdatedAt = DateTimeOffset.UtcNow;
        }
    }

    public void SynchronizeLifecycle(DateOnly currentDate)
    {
        if (Status == TripStatus.Planning && StartDate <= currentDate)
        {
            AutoActivate();
        }
    }

    public void Complete(DateTimeOffset? actualCompletion = null)
    {
        if (Status == TripStatus.Completed)
            throw new DomainException("Trip is already completed.");

        Status = TripStatus.Completed;
        CompletedAt = actualCompletion ?? DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static void Validate(
        Guid ownerUserId,
        string name,
        DateOnly startDate,
        DateOnly endDate,
        Guid? approvalIdempotencyKey = null)
    {
        if (ownerUserId == Guid.Empty)
            throw new DomainException("Owner user ID cannot be empty.");

        if (approvalIdempotencyKey.HasValue && approvalIdempotencyKey.Value == Guid.Empty)
            throw new DomainException("Approval idempotency key cannot be empty.");

        Validate(name, startDate, endDate);
    }

    private static void Validate(
        string name,
        DateOnly startDate,
        DateOnly endDate)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Trip name cannot be empty.");

        if (endDate < startDate)
            throw new DomainException("End date cannot be before start date.");
    }

    public void InitializeBudget()
    {
        Budget ??= new TripBudget(Id);
    }

    public void InitializeDefaultChecklist()
    {
        if (_checklistCategories.Count == 0)
        {
            _checklistCategories.AddRange(ChecklistDefaults.CreateDefaultCategories(Id));
        }
    }

    public void MergeChecklistCategory(
        string categoryName,
        IEnumerable<(string Title, bool IsRequired)> items)
    {
        if (string.IsNullOrWhiteSpace(categoryName))
            throw new DomainException("Checklist category name cannot be empty.");

        var trimmedName = categoryName.Trim();
        var existingCategory = _checklistCategories.FirstOrDefault(
            c => string.Equals(c.Name, trimmedName, StringComparison.OrdinalIgnoreCase));

        if (existingCategory is null)
        {
            var nextOrder = _checklistCategories.Count > 0
                ? _checklistCategories.Max(c => c.DisplayOrder) + 1
                : 1;
            existingCategory = new ChecklistCategory(Id, trimmedName, nextOrder);
            _checklistCategories.Add(existingCategory);
        }

        var existingTitles = existingCategory.Items
            .Select(i => i.Title.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var nextItemOrder = existingCategory.Items.Count > 0
            ? existingCategory.Items.Max(i => i.DisplayOrder) + 1
            : 1;

        foreach (var (title, isRequired) in items)
        {
            if (string.IsNullOrWhiteSpace(title))
                continue;

            var trimmedTitle = title.Trim();
            if (existingTitles.Add(trimmedTitle))
            {
                existingCategory.AddItem(trimmedTitle, nextItemOrder++, isCompleted: false, isRequired: isRequired);
            }
        }
    }

    private Trip()
    {
        Name = null!;
        Stops = [];
        Status = TripStatus.Planning;
    }
}