namespace MemberPortal.Web.Components.Pages.Account;

/// <summary>
/// The Danish sentences of the account pages <c>/log-ind</c>, <c>/bliv-medlem</c> (Konto, #732), <c>/skift-adgangskode</c> (#1195),
/// <c>/glemt-adgangskode</c> and <c>/nulstil-adgangskode</c> (#1098). The sentences that more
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

    /// <summary>The link on Log ind to <c>/glemt-adgangskode</c> (#1098).</summary>
    public const string ForgotSecretLink = "Glemt adgangskode?";

    /// <summary>On Log ind after <c>/nulstil-adgangskode</c> set a new password (#1098).</summary>
    public const string SecretReset = "Din adgangskode er nulstillet. Log ind med den nye.";

    /// <summary>What <c>/glemt-adgangskode</c> asks for (#1098).</summary>
    public const string ForgotSecretIntro = "Skriv den e-mail, du logger ind med. Så sender vi dig et link, hvor du kan vælge en ny adgangskode.";

    /// <summary>
    /// Shown when Identity took the request for a Nulstillingslink. The same whether or not a Konto has the address, so the page
    /// shows nobody who is a member (#1097).
    /// </summary>
    public const string ResetLinkSent = "Hvis der findes en konto med den e-mail, har vi sendt et link til den. Linket virker i 60 minutter.";

    /// <summary>Shown when Identity didn't take the request for a Nulstillingslink, e.g. the gateway's limit (429) or no answer.</summary>
    public const string ResetLinkUnavailable = "Vi kan ikke sende linket lige nu. Prøv igen om lidt.";

    /// <summary>The way back from <c>/glemt-adgangskode</c>.</summary>
    public const string BackToLogIn = "Tilbage til Log ind";

    /// <summary>Identity's <c>LinkExpired</c>: the Nulstillingslink's hour is over.</summary>
    public const string ResetLinkExpired = "Linket er udløbet. Et link virker kun i 60 minutter.";

    /// <summary>Identity's <c>LinkAlreadyUsed</c>: the Nulstillingslink set a password before.</summary>
    public const string ResetLinkUsed = "Linket er allerede brugt. Et link virker kun én gang.";

    /// <summary>Identity's <c>UnknownLink</c>, or a page opened without a token: the link was cut or changed.</summary>
    public const string ResetLinkUnknown = "Linket virker ikke. Tjek, at du har kopieret hele linket fra e-mailen.";

    /// <summary>The link from a Nulstillingslink that can't be used to <c>/glemt-adgangskode</c>.</summary>
    public const string AskForNewResetLink = "Bed om et nyt link";

    /// <summary>Shown when Identity didn't answer the new password from a Nulstillingslink; the link can still be used.</summary>
    public const string ResetUnavailable = "Vi kan ikke gemme din nye adgangskode lige nu. Prøv igen om lidt.";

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
