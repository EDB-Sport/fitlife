namespace MemberPortal.Web.Components.Pages.Membership;

/// <summary>
/// The Danish sentences of <c>/mit-medlemskab</c> (Medlemskab, #732). The status words are in
/// <see cref="MembershipStatusText"/>, and Membership's rejection codes in <see cref="ErrorSentences"/>.
/// </summary>
public static class MembershipTexts
{
    /// <summary>Shown when Membership has no membership for the account (404).</summary>
    public const string NotAMember = "Du er ikke medlem endnu.";

    /// <summary>The link to <c>/bliv-medlem</c> of a membership that is Afsluttet: the account joins again (#1041).</summary>
    public const string JoinAgain = "Bliv medlem igen";

    /// <summary>The Medlemstype of a Træner's or Admin's free membership, Membership's <c>Staff</c> (#1140).</summary>
    public const string StaffMembershipType = "Personalemedlemskab (gratis)";

    /// <summary>Shown when "Betal nu" worked.</summary>
    public const string PaymentReceived = "Din betaling er modtaget.";

    /// <summary>Shown when "Sæt på pause" worked.</summary>
    public const string Paused = "Dit medlemskab er sat på pause.";

    /// <summary>Shown when "Afslut pause" worked.</summary>
    public const string PauseEnded = "Din pause er afsluttet.";

    /// <summary>The pause form without its first month (#1108).</summary>
    public const string PauseFromMonthRequired = "Vælg den første måned i pausen.";

    /// <summary>The pause form without its number of months (#1108).</summary>
    public const string PauseMonthsRequired = "Skriv, hvor mange måneder pausen varer.";

    /// <summary>The pause form with fewer than one month (#1108).</summary>
    public const string PauseAtLeastOneMonth = "Pausen skal vare mindst én måned.";

    /// <summary>The pause form with more than 3 months, the longest pause Membership keeps (#1275, decided in #1125).</summary>
    public const string PauseAtMostThreeMonths = "Pausen kan højst vare 3 måneder.";

    /// <summary>The question above "Bekræft opsigelse" (#210).</summary>
    public const string CancellationQuestion = "Vil du opsige dit medlemskab? Der er en måneds opsigelse fra den første i næste måned.";

    /// <summary>The question above "Bekræft" when the member takes the cancellation back (#1292).</summary>
    public const string WithdrawCancellationQuestion = "Vil du trække din opsigelse tilbage? Dit medlemskab fortsætter, og der er ingen sidste træningsdag.";

    /// <summary>The confirmation once the cancellation is taken back (#1292).</summary>
    public const string CancellationWithdrawn = "Din opsigelse er trukket tilbage.";

    /// <summary>The choice when other members see the first name (#1145).</summary>
    public const string FirstNameIsShown = "Medlemmer på samme hold som dig kan se dit fornavn.";

    /// <summary>The choice when they don't, as it is until the member chooses (#1145).</summary>
    public const string FirstNameIsHidden = "Andre medlemmer kan ikke se dit navn.";

    /// <summary>Shown when "Vis mit fornavn" worked.</summary>
    public const string FirstNameShown = "Dit fornavn vises nu.";

    /// <summary>Shown when "Skjul mit fornavn" worked.</summary>
    public const string FirstNameHidden = "Dit fornavn er skjult.";

    /// <summary>Shown with Betaling mangler before the Betalingsfrist (#1023).</summary>
    /// <param name="paymentDeadline">The Betalingsfrist, already formatted as Danes read a date.</param>
    /// <returns>The sentence with the day.</returns>
    public static string PaymentDeadline(string paymentDeadline)
    {
        return $"Betalingen mangler. Betal inden {paymentDeadline}, ellers bliver dine hold og pladser på venteliste frigivet.";
    }

    /// <summary>Shown with Betaling mangler from the Betalingsfrist on, when Booking has freed the member's places (#1023).</summary>
    /// <param name="paymentDeadline">The Betalingsfrist, already formatted as Danes read a date.</param>
    /// <returns>The sentence with the day.</returns>
    public static string PaymentDeadlinePassed(string paymentDeadline)
    {
        return $"Betalingsfristen {paymentDeadline} er overskredet. Dine hold og pladser på venteliste er frigivet.";
    }

    /// <summary>Shown when the cancellation worked (#210).</summary>
    /// <param name="lastTrainingDay">The last training day, already formatted as Danes read a date.</param>
    /// <returns>The sentence with the day.</returns>
    public static string Cancelled(string lastTrainingDay)
    {
        return $"Dit medlemskab er opsagt. Sidste træningsdag er {lastTrainingDay}.";
    }
}
