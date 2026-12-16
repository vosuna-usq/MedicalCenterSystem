namespace MedicalCenter.Application.Eligibility;

/// <summary>
/// The insurer's eligibility check (ADR-0004). Called after the booking commits, never inside its transaction.
/// Not wired yet: until the eligibility integration lands, bookings stay <c>PendingEligibility</c> (202 Accepted).
/// </summary>
public interface IEligibilityClient
{
    /// <summary>
    /// Returns the insurer's answer, or <see cref="EligibilityOutcome.Unknown"/> when it couldn't answer within the
    /// resilience budget (timeout, errors, 429, open circuit). Never throws for insurer failures.
    /// </summary>
    Task<EligibilityOutcome> CheckAsync(string medicalId, CancellationToken cancellationToken);
}

public enum EligibilityOutcome
{
    /// <summary>No definitive answer: the booking stays pending and the worker retries until the hold expires.</summary>
    Unknown = 0,
    Eligible = 1,
    NotEligible = 2,
}
