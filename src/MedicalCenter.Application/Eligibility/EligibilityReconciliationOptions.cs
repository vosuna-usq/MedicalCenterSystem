using System.ComponentModel.DataAnnotations;

namespace MedicalCenter.Application.Eligibility;

/// <summary>
/// Settings of the eligibility reconciliation worker (section <c>EligibilityReconciliation</c>, ADR-0004),
/// validated at start-up.
/// </summary>
public sealed class EligibilityReconciliationOptions
{
    public const string SectionName = "EligibilityReconciliation";

    /// <summary>Off only in tests, which call a single pass themselves instead of waiting on the timer.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Time between passes, and the lease on a claimed hold: a pending hold is re-checked at most once per interval,
    /// and never within an interval of its booking (whose own insurer call is still running). A whole batch must be
    /// checked within it: <see cref="BatchSize"/> / <see cref="MaxParallelChecks"/> × the insurer's total timeout.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:10:00")]
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Most holds one pass expires, and most it re-checks with the insurer.</summary>
    [Range(1, 500)]
    public int BatchSize { get; set; } = 50;

    /// <summary>Insurer calls in flight at once during a pass.</summary>
    [Range(1, 50)]
    public int MaxParallelChecks { get; set; } = 10;
}
