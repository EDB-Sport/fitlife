using Microsoft.AspNetCore.Mvc.Testing;

namespace TrainingService.IntegrationTests;

/// <summary>
/// TrainingService in memory (#1109). It has no feature yet, so nothing at start-up needs MongoDB or RabbitMQ; the first
/// feature that stores or publishes something adds its containers here, as the other services' factories have.
/// </summary>
public sealed class TrainingServiceFactory : WebApplicationFactory<Program>
{
}
