namespace MemberPortal.Web.Components.Pages.Account;

/// <summary>
/// The Danish sentences of the account pages <c>/log-ind</c> and <c>/bliv-medlem</c> (Konto, #732). The sentences that more
/// pages share, such as a service's rejection codes, are in <see cref="ErrorSentences"/>.
/// </summary>
public static class AccountTexts
{
    /// <summary>Shown when Identity answers 401 to a log-in.</summary>
    public const string WrongLogIn = "Forkert e-mail eller adgangskode.";

    /// <summary>Shown when Identity answers another error to a log-in, or nothing.</summary>
    public const string LogInTryAgainLater = "Vi kan ikke logge dig ind lige nu. Prøv igen om lidt.";

    /// <summary>The log-in form without an e-mail address.</summary>
    public const string EmailRequired = "Skriv din e-mail.";

    /// <summary>The log-in form without a password ("adgangskode").</summary>
    public const string SecretRequired = "Skriv din adgangskode.";

    /// <summary>The form "Bliv medlem" without a name.</summary>
    public const string NameRequired = "Skriv dit navn.";

    /// <summary>The form "Bliv medlem" with a name over 100 characters.</summary>
    public const string NameTooLong = "Navnet må højst være på 100 tegn.";

    /// <summary>The local stack's choice on "Bliv medlem" (#901): the payment mock declines the first fee.</summary>
    public const string DeclineFirstPayment = "Lokal test: afvis den første betaling";
}
