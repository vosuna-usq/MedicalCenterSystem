using MedicalCenter.Domain.Common;

namespace MedicalCenter.Domain.Patients;

/// <summary>A patient. Not tied to a location: patients may book at any clinic.</summary>
public sealed class Patient : Entity
{
    private Patient() { }

    public Patient(string firstName, string lastName, string email, string phone, string medicalId, Guid? id = null)
    {
        Id = id ?? Guid.CreateVersion7();
        FirstName = firstName;
        LastName = lastName;
        Email = email;
        Phone = phone;
        MedicalId = medicalId;
    }

    public string FirstName { get; private set; } = null!;
    public string LastName { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public string Phone { get; private set; } = null!;

    /// <summary>The patient's medical/insurance member ID; sent to the eligibility service.</summary>
    public string MedicalId { get; private set; } = null!;

    public string FullName => $"{FirstName} {LastName}";
}
