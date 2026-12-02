using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace FitLife.Correlation.Tests;

/// <summary>One line per finished request, with the fields the RED panels and the latency alert read from Loki (#976).</summary>
public sealed class RequestLogMiddlewareTests
{
    private const string Template = "members/by-account/{accountId}";
    private const string MemberId = "3f2b8c1e-9a44-4d0e-8f3a-1c6b2d7e9a10";

    private static DefaultHttpContext RequestTo(string path, string? template = Template)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        if (template is not null)
        {
            context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(template), 0, EndpointMetadataCollection.Empty, template));
        }

        return context;
    }

    private static Task InvokeAsync(HttpContext context, RecordingLogger<RequestLogMiddleware> logger, RequestDelegate next)
    {
        return new RequestLogMiddleware(next, logger, new FakeTimeProvider()).InvokeAsync(context);
    }

    [Test]
    public async Task Invoke_FinishedRequest_WritesOneLineWithMethodRouteStatusAndElapsed()
    {
        // Arrange
        DefaultHttpContext context = RequestTo($"/members/by-account/{MemberId}");
        var logger = new RecordingLogger<RequestLogMiddleware>();
        var time = new FakeTimeProvider();
        var middleware = new RequestLogMiddleware(
            request =>
            {
                time.Advance(TimeSpan.FromMilliseconds(42));
                request.Response.StatusCode = StatusCodes.Status201Created;
                return Task.CompletedTask;
            },
            logger,
            time);

        // Act
        await middleware.InvokeAsync(context).ConfigureAwait(false);

        // Assert
        RecordingLogger<RequestLogMiddleware>.Line line = logger.Lines.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(line.Level, Is.EqualTo(LogLevel.Information));
            Assert.That(line.Message, Does.StartWith("RequestFinished "));
            Assert.That(line.Fields["Method"], Is.EqualTo("GET"));
            Assert.That(line.Fields["Route"], Is.EqualTo(Template));
            Assert.That(line.Fields["StatusCode"], Is.EqualTo(201));
            Assert.That(line.Fields["ElapsedMs"], Is.EqualTo(42));
        }
    }

    [Test]
    public async Task Invoke_MemberIdInThePath_IsNotInTheLine()
    {
        // Arrange
        DefaultHttpContext context = RequestTo($"/members/by-account/{MemberId}");
        var logger = new RecordingLogger<RequestLogMiddleware>();

        // Act
        await InvokeAsync(context, logger, _ => Task.CompletedTask).ConfigureAwait(false);

        // Assert
        RecordingLogger<RequestLogMiddleware>.Line line = logger.Lines.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(line.Message, Does.Not.Contain(MemberId));
            Assert.That(line.Fields.Values.Select(value => value?.ToString()), Has.None.Contains(MemberId));
        }
    }

    [TestCase("/health")]
    [TestCase("/health/live")]
    public async Task Invoke_HealthRequest_WritesNoLine(string path)
    {
        // Arrange
        DefaultHttpContext context = RequestTo(path, path);
        var logger = new RecordingLogger<RequestLogMiddleware>();

        // Act
        await InvokeAsync(context, logger, _ => Task.CompletedTask).ConfigureAwait(false);

        // Assert
        Assert.That(logger.Lines, Is.Empty);
    }

    [Test]
    public async Task Invoke_WithoutAnEndpoint_LogsNoRouteInsteadOfThePath()
    {
        // Arrange
        DefaultHttpContext context = RequestTo($"/unknown/{MemberId}", template: null);
        var logger = new RecordingLogger<RequestLogMiddleware>();

        // Act
        await InvokeAsync(context, logger, _ => Task.CompletedTask).ConfigureAwait(false);

        // Assert
        Assert.That(logger.Lines.Single().Fields["Route"], Is.EqualTo("(no route)"));
    }

    [Test]
    public async Task Invoke_EndpointClearedWhileHandlingTheRequest_StillLogsTheRoute()
    {
        // Arrange: UseExceptionHandler clears the endpoint before it writes the 500
        DefaultHttpContext context = RequestTo($"/members/by-account/{MemberId}");
        var logger = new RecordingLogger<RequestLogMiddleware>();

        // Act
        await InvokeAsync(context, logger, request =>
        {
            request.SetEndpoint(null);
            return Task.CompletedTask;
        }).ConfigureAwait(false);

        // Assert
        Assert.That(logger.Lines.Single().Fields["Route"], Is.EqualTo(Template));
    }

    [Test]
    public void Invoke_UnhandledException_LogsStatus500AndRethrows()
    {
        // Arrange
        DefaultHttpContext context = RequestTo($"/members/by-account/{MemberId}");
        var logger = new RecordingLogger<RequestLogMiddleware>();

        // Act
        Func<Task> act = () => InvokeAsync(context, logger, _ => throw new InvalidOperationException("made up"));

        // Assert
        using (Assert.EnterMultipleScope())
        {
            Assert.That(act, Throws.InvalidOperationException);
            Assert.That(logger.Lines.Single().Fields["StatusCode"], Is.EqualTo(500));
        }
    }

    [Test]
    public void Invoke_BadRequestException_LogsItsStatus()
    {
        // Arrange: a minimal API throws this in Development for a body it can't read, and the answer is its status
        DefaultHttpContext context = RequestTo("/members");
        var logger = new RecordingLogger<RequestLogMiddleware>();

        // Act
        Func<Task> act = () => InvokeAsync(context, logger, _ => throw new BadHttpRequestException("made up", StatusCodes.Status400BadRequest));

        // Assert
        using (Assert.EnterMultipleScope())
        {
            Assert.That(act, Throws.InstanceOf<BadHttpRequestException>());
            Assert.That(logger.Lines.Single().Fields["StatusCode"], Is.EqualTo(400));
        }
    }
}
