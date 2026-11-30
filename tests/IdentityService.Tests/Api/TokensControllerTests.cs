using IdentityService.Api;
using IdentityService.Application;
using IdentityService.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace IdentityService.Tests.Api;

/// <summary>
/// The controller only turns <see cref="LogInHandler"/>'s answer into a status code (#235). The behaviour the HTTP tests in
/// <c>TokensApiTests</c> don't pin (#664).
/// </summary>
public sealed class TokensControllerTests
{
    [Test]
    public void PostToken_WithoutARequest_Throws()
    {
        // Arrange
        TokensController controller = Controller();

        // Act & Assert
        // ! The test passes null on purpose, to check the guard.
        Assert.That(() => controller.PostToken(null!, CancellationToken.None), Throws.ArgumentNullException);
    }

    [Test]
    public async Task PostToken_WithAnUnknownEmail_Returns401ProblemDetailsThatSaysEitherCouldBeWrong()
    {
        // Arrange
        TokensController controller = Controller();

        // Act
        ActionResult<TokenResponse> response = await controller.PostToken(new LogInRequest("bo@fitlife.example", "made-up-password-1"), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(response.Result, Is.TypeOf<UnauthorizedObjectResult>());
        var problem = (ProblemDetails?)((UnauthorizedObjectResult?)response.Result)?.Value;
        Assert.That((problem?.Status, problem?.Title), Is.EqualTo(((int?)StatusCodes.Status401Unauthorized, "The e-mail address or the password is wrong.")));
    }

    private static TokensController Controller()
    {
        var repository = new Mock<IAccountRepository>();
        repository.Setup(accounts => accounts.FindByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((Account?)null);
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["Jwt:SigningKey"] = "test-signing-key-for-unit-tests-only-32+" })
            .Build();
        var writer = new TokenWriter(configuration, new FakeTimeProvider());
        return new TokensController(new LogInHandler(repository.Object, new PasswordHasher<Account>(), writer, NullLogger<LogInHandler>.Instance));
    }
}
