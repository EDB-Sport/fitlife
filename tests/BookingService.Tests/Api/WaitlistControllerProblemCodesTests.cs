using System.Reflection;
using BookingService.Api;
using FitLife.OpenApi;
using Microsoft.AspNetCore.Http;

namespace BookingService.Tests.Api;

/// <summary>Leaving the waitlist says which codes it answers its 409 with (#862), so the OpenAPI contract names them.</summary>
public sealed class WaitlistControllerProblemCodesTests
{
    private static readonly string[] ExpectedCodes = ["ConcurrentChange"];

    [Test]
    public void DeleteMyWaitlistEntry_409_ListsConcurrentChange()
    {
        // Arrange
        MethodInfo action = typeof(WaitlistController).GetMethod(nameof(WaitlistController.DeleteMyWaitlistEntry))
            ?? throw new MissingMethodException(nameof(WaitlistController), nameof(WaitlistController.DeleteMyWaitlistEntry));

        // Act
        IEnumerable<string> codes = action.GetCustomAttributes<ProblemCodesAttribute>()
            .Where(problemCodes => problemCodes.StatusCode == StatusCodes.Status409Conflict)
            .SelectMany(problemCodes => problemCodes.Codes);

        // Assert
        Assert.That(codes, Is.EqualTo(ExpectedCodes));
    }
}
