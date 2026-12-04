namespace MemberPortal.Web.Components.Pages.Account;

/// <summary>
/// The Danish sentences of the account pages <c>/log-ind</c>, <c>/bliv-medlem</c> (Konto, #732) and <c>/skift-adgangskode</c> (#1195). The sentences that more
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

    /// <summary>
    /// "Bliv medlem" (#1294): what the first fee costs today, pro rata for the rest of the month, and the monthly fee after it.
    /// Amounts in Danish form, 81,67 kr., whatever the machine's culture.
    /// </summary>
    /// <param name="firstFeeDkk">The first fee for a member who joins today.</param>
    /// <param name="monthlyFeeDkk">The monthly fee.</param>
    /// <returns>The sentence.</returns>
    public static string FirstFee(decimal firstFeeDkk, decimal monthlyFeeDkk)
    {
        return $"Melder du dig ind i dag, betaler du {Kroner(firstFeeDkk)} kr. for resten af måneden. Derefter betaler du {Kroner(monthlyFeeDkk)} kr. den 1. i hver måned.";
    }

    /// <summary>The form "Bliv medlem" without a name.</summary>
    public const string NameRequired = "Skriv dit navn.";

    /// <summary>The form "Bliv medlem" with a name over 100 characters.</summary>
    public const string NameTooLong = "Navnet må højst være på 100 tegn.";

    /// <summary>"Skift adgangskode" (#1195): Identity changed the password.</summary>
    public const string SecretChanged = "Din adgangskode er skiftet. Brug den nye, næste gang du logger ind.";

    /// <summary>"Skift adgangskode": Identity's 409 <c>WrongPassword</c>.</summary>
    public const string WrongCurrentSecret = "Den nuværende adgangskode er forkert. Din adgangskode er ikke skiftet.";

    /// <summary>"Skift adgangskode": Identity's 400, the rule of a new account's password.</summary>
    public const string NewSecretTooShort = "Den nye adgangskode skal være på mindst 8 tegn. Din adgangskode er ikke skiftet.";

    /// <summary>"Skift adgangskode" without the current password.</summary>
    public const string CurrentSecretRequired = "Skriv din nuværende adgangskode.";

    /// <summary>"Skift adgangskode" without a new password.</summary>
    public const string NewSecretRequired = "Skriv en ny adgangskode.";

    /// <summary>"Skift adgangskode" with two different new passwords.</summary>
    public const string NewSecretsDiffer = "De to nye adgangskoder er ikke ens.";

    /// <summary>The local stack's choice on "Bliv medlem" (#901): the payment mock declines the first fee.</summary>
    public const string DeclineFirstPayment = "Lokal test: afvis den første betaling";

    // 1.234,50: the invariant 1,234.50 with the separators swapped, so no culture data is needed
    private static string Kroner(decimal amount)
    {
        return amount.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '_').Replace('.', ',').Replace('_', '.');
    }
}
