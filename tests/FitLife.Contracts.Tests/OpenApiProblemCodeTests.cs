using System.Text.Json.Nodes;

namespace FitLife.Contracts.Tests;

/// <summary>
/// contracts/openapi/*.json name the problem details' <c>code</c> and its values on every error answer that carries one (#785), so a
/// client generated from a contract sees the codes the portal and the tests treat as the stable answer. One case per service,
/// operation and status that returns a <c>code</c>; NotificationService returns none.
/// </summary>
public sealed class OpenApiProblemCodeTests
{
    private const string ProblemJson = "application/problem+json";

    [TestCase("bookingservice", "post", "/class-sessions/{id}/reservations", "403", "MembershipNotActive")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/reservations", "404", "ClassSessionNotFound")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/reservations", "409", "ClassSessionFull", "MemberAlreadyHasReservation", "TooFarAhead", "ClassSessionCancelled", "ClassSessionStarted", "ConcurrentChange")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/reservations", "503", "MembershipUnavailable")]
    [TestCase("bookingservice", "delete", "/class-sessions/{id}/reservations/mine", "404", "NoReservation", "ClassSessionNotFound")]
    [TestCase("bookingservice", "delete", "/class-sessions/{id}/reservations/mine", "409", "ClassSessionStarted", "ConcurrentChange")]
    [TestCase("bookingservice", "delete", "/class-sessions/{id}/reservations/mine", "503", "MembershipUnavailable")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/waitlist", "403", "MembershipNotActive")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/waitlist", "404", "ClassSessionNotFound")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/waitlist", "409", "ClassSessionCancelled", "ClassSessionNotFull", "MemberAlreadyHasReservation", "MemberAlreadyOnWaitlist", "NoWaitlist", "WaitlistClosed", "ConcurrentChange")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/waitlist", "503", "MembershipUnavailable")]
    [TestCase("bookingservice", "delete", "/class-sessions/{id}/waitlist/mine", "404", "NoWaitlistEntry", "ClassSessionNotFound")]
    [TestCase("bookingservice", "delete", "/class-sessions/{id}/waitlist/mine", "409", "ConcurrentChange")]
    [TestCase("bookingservice", "delete", "/class-sessions/{id}/waitlist/mine", "503", "MembershipUnavailable")]
    [TestCase("bookingservice", "post", "/class-sessions", "400", "StartNotInTheFuture", "StartTooFarAhead", "CapacityUnderOne", "CapacityOverLimit", "DurationUnderOneMinute", "DurationOverLimit", "InstructorNameMissing", "InstructorNameTooLong", "PersonalTrainingShape")]
    [TestCase("bookingservice", "post", "/class-sessions", "403", "NotYourClassSession")]
    [TestCase("bookingservice", "post", "/class-sessions", "404", "CenterNotFound", "ClassTypeNotFound")]
    [TestCase("bookingservice", "post", "/class-sessions", "409", "InstructorBusy")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/cancellation", "403", "NotYourClassSession")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/cancellation", "404", "ClassSessionNotFound")]
    [TestCase("bookingservice", "post", "/class-sessions/{id}/cancellation", "409", "ClassSessionAlreadyCancelled", "ClassSessionStarted", "ConcurrentChange")]
    [TestCase("bookingservice", "put", "/class-sessions/{id}/start", "400", "StartTooFarAhead")]
    [TestCase("bookingservice", "put", "/class-sessions/{id}/start", "403", "NotYourClassSession")]
    [TestCase("bookingservice", "put", "/class-sessions/{id}/start", "404", "ClassSessionNotFound")]
    [TestCase("bookingservice", "put", "/class-sessions/{id}/start", "409", "ClassSessionCancelled", "ClassSessionStarted", "StartNotInTheFuture", "InstructorBusy", "ConcurrentChange")]
    [TestCase("bookingservice", "put", "/class-sessions/{id}/capacity", "400", "CapacityOverLimit")]
    [TestCase("bookingservice", "put", "/class-sessions/{id}/capacity", "403", "NotYourClassSession")]
    [TestCase("bookingservice", "put", "/class-sessions/{id}/capacity", "409", "ClassSessionCancelled", "ClassSessionStarted", "CapacityUnderOne", "CapacityUnderReservations", "PersonalTrainingShape", "ConcurrentChange")]
    [TestCase("bookingservice", "get", "/class-sessions/{id}/participants", "404", "ClassSessionNotFound")]
    [TestCase("bookingservice", "get", "/class-sessions/{id}/reservations/others", "403", "NoReservation")]
    [TestCase("bookingservice", "get", "/class-sessions/{id}/reservations/others", "404", "ClassSessionNotFound")]
    [TestCase("bookingservice", "get", "/class-sessions/{id}/reservations/others", "503", "MembershipUnavailable")]
    [TestCase("bookingservice", "get", "/reservations/mine", "503", "MembershipUnavailable")]
    [TestCase("identityservice", "post", "/accounts", "409", "EmailAlreadyTaken")]
    [TestCase("identityservice", "delete", "/accounts/{id}/roles/traener", "409", "LastRoleKept")]
    [TestCase("membershipservice", "post", "/members", "409", "AccountIsAlreadyAMember", "EndedMembershipOwesFee")]
    [TestCase("membershipservice", "post", "/members/me/payment", "409", "NothingIsOwed", "ChargeDeclined", "PaymentInProgress", "ConcurrentChange")]
    [TestCase("membershipservice", "put", "/members/me/pause", "409", "MembershipNotActive", "PauseStartsInThePast", "PauseEndsBeforeItStarts", "PauseStartsThisMonth", "PauseStartsInsideAMonth", "PauseEndsInsideAMonth", "PauseTooLong", "ConcurrentChange")]
    [TestCase("membershipservice", "delete", "/members/me/pause", "409", "NoPauseToEnd", "ConcurrentChange")]
    [TestCase("membershipservice", "post", "/members/me/cancellation", "409", "MembershipAlreadyCancelled", "StaffMembershipKept", "ConcurrentChange")]
    public void Contract_ErrorAnswerWithACode_ListsItsValues(string service, string method, string path, string status, params string[] codes)
    {
        // Arrange
        JsonNode contract = Contract(service);
        JsonNode? schema = contract["paths"]?[path]?[method]?["responses"]?[status]?["content"]?[ProblemJson]?["schema"];

        // Act
        JsonNode? code = CodeProperty(schema);

        // Assert
        Assert.That(code, Is.Not.Null, $"{service} {method.ToUpperInvariant()} {path} {status} has no 'code' property in its {ProblemJson} schema.");
        Assert.Multiple(() =>
        {
            Assert.That(code?["type"]?.GetValue<string>(), Is.EqualTo("string"));
            Assert.That(code?["enum"]?.AsArray().Select(value => value?.GetValue<string>()), Is.EquivalentTo(codes));
        });
    }

    // The code is a property of the schema itself, or of one of the schemas it extends with allOf
    private static JsonNode? CodeProperty(JsonNode? schema)
    {
        if (schema is null)
        {
            return null;
        }

        if (schema["properties"]?["code"] is JsonNode code)
        {
            return code;
        }

        return schema["allOf"]?.AsArray().Select(CodeProperty).FirstOrDefault(found => found is not null);
    }

    private static JsonNode Contract(string service)
    {
        string path = Path.Combine(RepoRoot(), "contracts", "openapi", service + ".json");
        return JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidOperationException(path + " is empty.");
    }

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FitLife.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No FitLife.slnx above " + AppContext.BaseDirectory);
    }
}
