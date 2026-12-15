using MedicalCenter.Application.Authentication;
using MedicalCenter.Domain.Users;

namespace MedicalCenter.UnitTests.Application;

public sealed class LoginServiceTests
{
    private const string Email = "admin.cen@medicalcenter.local";
    private const string Password = "correct-password";
    private const string Hash = "hash-of-correct-password";

    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid LocationId = Guid.NewGuid();

    private readonly FakeVerifier verifier = new();
    private readonly FakeIssuer issuer = new();

    [Fact]
    public async Task Valid_credentials_issue_a_token_with_the_account_claims()
    {
        var token = await Login(Account(), Password);

        Assert.NotNull(token);
        var issued = Assert.Single(issuer.Issued);
        Assert.Equal(new AuthenticatedUser(UserId, UserRole.Administrator, LocationId, null, null), issued);
    }

    [Fact]
    public async Task Unknown_email_fails_but_still_verifies_a_password()
    {
        var token = await Login(account: null, Password);

        Assert.Null(token);
        Assert.Equal(1, verifier.Calls);
        Assert.Empty(issuer.Issued);
    }

    [Fact]
    public async Task Wrong_password_fails()
    {
        Assert.Null(await Login(Account(), "wrong"));
        Assert.Empty(issuer.Issued);
    }

    [Fact]
    public async Task Inactive_account_fails_even_with_the_right_password()
    {
        Assert.Null(await Login(Account(isActive: false), Password));
        Assert.Equal(1, verifier.Calls);
    }

    [Theory]
    [InlineData("3")]
    [InlineData("Patient, Doctor")]
    [InlineData("administrator")]
    [InlineData("")]
    public async Task Malformed_stored_role_fails(string role)
    {
        Assert.Null(await Login(Account(role: role), Password));
        Assert.Empty(issuer.Issued);
    }

    private Task<AccessToken?> Login(LoginAccount? account, string password) =>
        new LoginService(new FakeLookup(account), verifier, issuer).LoginAsync(Email, password, CancellationToken.None);

    private static LoginAccount Account(bool isActive = true, string role = nameof(UserRole.Administrator)) =>
        new(UserId, Hash, role, LocationId, null, null, isActive);

    private sealed class FakeLookup(LoginAccount? account) : ILoginLookup
    {
        public Task<LoginAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
            Task.FromResult(account);
    }

    private sealed class FakeVerifier : IPasswordVerifier
    {
        public int Calls { get; private set; }

        public bool Verify(string? passwordHash, string password)
        {
            Calls++;
            return passwordHash == Hash && password == Password;
        }
    }

    private sealed class FakeIssuer : ITokenIssuer
    {
        public List<AuthenticatedUser> Issued { get; } = [];

        public AccessToken Issue(AuthenticatedUser user)
        {
            Issued.Add(user);
            return new AccessToken("token", DateTimeOffset.UnixEpoch);
        }
    }
}
