using Revenusion.Oclavex.Client;
using Revenusion.Oclavex.Client.LicenseConsumer;
using Revenusion.Oclavex.Client.LicenseConsumer.Monitoring;
using Revenusion.Oclavex.Client.LicenseConsumer.Shared;

namespace ConsumerDemo;

// What the demo asks of its licensing. PlanLicensing answers through the SDK and Oclavex; the demo's tests answer in
// its place, so every menu item can be checked without a tenant.
public interface ILicensing : IAsyncDisposable
{
    // Activates with the code, or returns the license this device already holds.
    Task<IResult<IEndUserLicenseAccessor>> ActivateAsync();

    // Asks Oclavex for the license again, so a new plan or the trial's end reaches the running app.
    Task<IResult<IEndUserLicenseAccessor>> RefreshAsync();

    // Refreshes the license when a plan request was applied after the license was issued; null when there is none.
    Task<IResult<IEndUserLicenseAccessor>?> RefreshIfApprovedAsync(CancellationToken cancellationToken = default);

    // The plans the customer can choose from, and the plan the entitlement is on.
    Task<MyPlanContextDto> GetPlansAsync(CancellationToken cancellationToken = default);

    // The plan changes asked for from this license, newest first.
    Task<IReadOnlyList<PlanChangeRequestDto>> GetPlanChangesAsync(CancellationToken cancellationToken = default);

    Task<PlanChangeRequestDto> ChangePlanAsync(string planName, CancellationToken cancellationToken = default);

    // Asks Oclavex to count the exports first: it answers yes or no before anything is exported.
    Task<ConsumptionResult> ExportAsync(int count, CancellationToken cancellationToken = default);

    // Hands Oclavex exports already made. False when the license counts no PDF exports.
    Task<bool> RecordExportsAsync(int count);

    // This month's count of PDF exports.
    Task<IResult<AssetMeteredUsageStatusDto>> GetUsageAsync(CancellationToken cancellationToken = default);

    // The feature Oclavex wants your customer to rate, with the question to ask; null when it has none to ask.
    Task<RatingTargetDto?> GetRatingQuestionAsync();

    // Sends your customer's answer, 1 to 5, and their remark when they wrote one.
    Task RateAsync(RatingTargetDto question, int rating, string? remark, CancellationToken cancellationToken = default);

    // Sends a problem report, a feature request or a comment, and returns the item Oclavex stored.
    Task<FeedbackItemDto> SendFeedbackAsync(FeedbackKind kind, string title, string text, CancellationToken cancellationToken = default);
}
