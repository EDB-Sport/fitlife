using System.Security.Claims;
using FitLife.Authentication;
using IdentityService.Api;
using IdentityService.Application;
using IdentityService.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;

namespace IdentityService.Tests.Api;

/// <summary>
/// The controller only turns <see cref="ChangeRoleHandler"/>'s answer into a status code (#365). The behaviour the HTTP tests in
/// <c>AccountRolesApiTests</c> don't pin (#664).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks and log lines for every test
public sealed class AccountRolesControllerTests
{
    private const string Hash = "AQAAAAIAAYagAAAAEhash";
    private const string AdminAccountId = "the-admins-account-id";

    private readonly Mock<IAccountRepository> _repository = new();
    private readonly CapturingLogger _logger = new();

    [SetUp]
    public void EverySaveFindsTheAccount()
    {
        _repository.Setup(accounts => accounts.SaveRolesAsync(It.IsAny<Account>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    [Test]
    public async Task PutTraener_ForAnUnknownAccount_NamesTheIdInTheProblem()
    {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        Results<NoContent, ProblemHttpResult> response = await Controller().PutTraener(id, CancellationToken.None).ConfigureAwait(false);

        // Assert
        var problem = (ProblemHttpResult)response.Result;
        Assert.That((problem.StatusCode, problem.ProblemDetails.Title, problem.ProblemDetails.Detail), Is.EqualTo((StatusCodes.Status404NotFound, "No such account.", $"There is no account {id}.")));
    }

    [Test]
    public async Task DeleteTraener_ForAnUnknownAccount_NamesTheIdInTheProblem()
    {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        Results<NoContent, ProblemHttpResult> response = await Controller().DeleteTraener(id, CancellationToken.None).ConfigureAwait(false);

        // Assert
        var problem = (ProblemHttpResult)response.Result;
        Assert.That((problem.StatusCode, problem.ProblemDetails.Title, problem.ProblemDetails.Detail), Is.EqualTo((StatusCodes.Status404NotFound, "No such account.", $"There is no account {id}.")));
    }

    [Test]
    public async Task DeleteTraener_TheLastRole_SaysAnAccountAlwaysKeepsOne()
    {
        // Arrange
        Account account = Stored(Account.Create("anna@fitlife.example", Hash, Role.Traener));

        // Act
        Results<NoContent, ProblemHttpResult> response = await Controller().DeleteTraener(account.Id, CancellationToken.None).ConfigureAwait(false);

        // Assert
        var problem = (ProblemHttpResult)response.Result;
        Assert.That((problem.StatusCode, problem.ProblemDetails.Title), Is.EqualTo((StatusCodes.Status409Conflict, "Træner is the account's only role. An account always keeps one.")));
    }

    // The 409 names the outcome as its code, as Booking and Membership name theirs (#860)
    [Test]
    public async Task DeleteTraener_TheLastRole_AnswersTheCodeLastRoleKept()
    {
        // Arrange
        Account account = Stored(Account.Create("anna@fitlife.example", Hash, Role.Traener));

        // Act
        Results<NoContent, ProblemHttpResult> response = await Controller().DeleteTraener(account.Id, CancellationToken.None).ConfigureAwait(false);

        // Assert
        var problem = (ProblemHttpResult)response.Result;
        problem.ProblemDetails.Extensions.TryGetValue("code", out object? code);
        Assert.That((problem.StatusCode, code), Is.EqualTo((StatusCodes.Status409Conflict, (object)"LastRoleKept")));
    }

    [Test]
    public async Task DeleteTraener_TakesTheRoleInTheNameOfTheAdminInTheToken()
    {
        // Arrange
        var account = Account.Create("anna@fitlife.example", Hash);
        account.GiveRole(Role.Traener);
        Stored(account);

        // Act
        await Controller().DeleteTraener(account.Id, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_logger.Messages, Has.Exactly(1).Contains(AdminAccountId).And.Contains(account.Id.ToString()));
    }

    private Account Stored(Account account)
    {
        _repository.Setup(accounts => accounts.FindByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);
        return account;
    }

    private AccountRolesController Controller()
    {
        var admin = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FitLifeJwt.AccountIdClaim, AdminAccountId)], "test"));
        return new AccountRolesController(new ChangeRoleHandler(_repository.Object, _logger))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = admin } },
        };
    }

    private sealed class CapturingLogger : ILogger<ChangeRoleHandler>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
